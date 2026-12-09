using System.Diagnostics;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using MDMS.API.Controllers;
using MDMS.API.RequestHandling;
using MDMS.Application.MeterManagementContracts;
using MDMS.Application.Phase2Contracts;
using MDMS.Application.Phase3Contracts;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Infrastructure.MeterManagementQueries;
using MDMS.Infrastructure.Phase2Operations;
using MDMS.Infrastructure.Phase3Operations;
using MDMS.Infrastructure.PostgreSql;
using MDMS.Infrastructure.PostgreSql.DemoData;
using MDMS.Infrastructure.UsageAnalyticsQueries;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

var connection = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection))
    connection = Environment.GetEnvironmentVariable("NEON_DATABASE_CONNECTION_STRING");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection (or NEON_DATABASE_CONNECTION_STRING) for the MDMS API. See README.md.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options
    .UseNpgsql(connection, npgsql => npgsql.CommandTimeout(60))
    .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

builder.Services.AddIdentity<IdentityUser<int>, IdentityRole<int>>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtIssuer = string.IsNullOrWhiteSpace(jwtSection["Issuer"]) ? "MDMS.API" : jwtSection["Issuer"]!;
var jwtAudience = string.IsNullOrWhiteSpace(jwtSection["Audience"]) ? "MDMS.Web" : jwtSection["Audience"]!;
var signingKey = builder.Configuration["Jwt:SigningKey"];
var isEfDesignTime = string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "ef", StringComparison.OrdinalIgnoreCase);

if (!args.Contains("--seed") && !isEfDesignTime && (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32))
{
    throw new InvalidOperationException("Configure Jwt:SigningKey (minimum 32 characters) in User Secrets or environment variables.");
}

var effectiveKey = string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32
    ? "design-time-placeholder-signing-key-not-for-runtime-use"
    : signingKey;

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(effectiveKey)),
        NameClaimType = ClaimTypes.NameIdentifier,
        RoleClaimType = ClaimTypes.Role
    };

    options.Events = new JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            if (!int.TryParse(context.Principal?.FindFirstValue("profile_id"), out var profileId) || profileId <= 0)
            {
                context.Fail("Invalid token claims.");
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var profile = await db.Profiles.AsNoTracking()
                .Where(p => p.Id == profileId)
                .Select(p => new { p.IsActive, p.Role, p.ZoneId })
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);

            if (profile is null || !profile.IsActive)
            {
                context.Fail("Account is inactive.");
                return;
            }

            var roleClaim = context.Principal?.FindFirstValue(ClaimTypes.Role);
            if (!string.Equals(roleClaim, profile.Role, StringComparison.Ordinal))
            {
                context.Fail("Role claim mismatch.");
            }
        }
    };
});

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("EnterpriseOnly", policy => policy.RequireRole(MdmsRoles.EnterpriseAdmin));
    options.AddPolicy("ZoneOrEnterprise", policy => policy.RequireRole(MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin));
    options.AddPolicy("CustomerOnly", policy => policy.RequireRole(MdmsRoles.Customer));
});

var frontendOrigin = (builder.Configuration["Frontend:BaseUrl"] ?? "http://localhost:5080").TrimEnd('/');
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(frontendOrigin, "http://localhost:5080", "https://localhost:7080")
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddControllers(options => options.Filters.Add<QueryParameterFilter>());
builder.Services.AddScoped<IAnalyticsQueries, AnalyticsQueries>();
builder.Services.AddScoped<IMeterManagementQueries, MeterManagementQueries>();
builder.Services.AddScoped<IEmailDeliveryService, SmtpEmailService>();
builder.Services.AddScoped<IPhase2ManagementService, Phase2ManagementService>();

builder.Services.Configure<BillingSettings>(builder.Configuration.GetSection(BillingSettings.SectionName));
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddScoped<IPhase3BillingService, Phase3BillingService>();
builder.Services.AddScoped<IMockPaymentService, MockPaymentService>();
builder.Services.AddScoped<IPhase3AlertService, Phase3AlertService>();
builder.Services.AddScoped<IBulkCommandService, BulkCommandService>();
builder.Services.AddSingleton<IRabbitMqCommandPublisher, RabbitMqCommandPublisher>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "MDMS Phase 2 API",
        Version = "v1",
        Description = "Authenticated, role- and zone-scoped Meter Data Management System API."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT Bearer token."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var app = builder.Build();

if (args.Contains("--seed"))
{
    if (!app.Environment.IsDevelopment())
        throw new InvalidOperationException("Demo data requires the Development environment.");
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    bool seeded = await DevelopmentDataSeeder.SeedAsync(db);
    await IdentityDevelopmentSeeder.SeedAsync(app.Services, app.Configuration);
    app.Logger.LogInformation(seeded
        ? "Development snapshot and Identity accounts installed."
        : "Existing business data found; Identity accounts and Phase 2 seed data verified.");
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
await app.RunAsync();

public partial class Program;
