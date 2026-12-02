using System.Diagnostics;
using MDMS.API.RequestHandling;
using MDMS.Application.UsageAnalyticsContracts;
using MDMS.Application.MeterManagementContracts;
using MDMS.Infrastructure.UsageAnalyticsQueries;
using MDMS.Infrastructure.MeterManagementQueries;
using MDMS.Infrastructure.PostgreSql.DemoData;
using MDMS.Infrastructure.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection for the MDMS API. See README.md.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options
    .UseNpgsql(connection)
    .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

builder.Services.AddControllers(options => options.Filters.Add<QueryParameterFilter>());
builder.Services.AddScoped<IAnalyticsQueries, AnalyticsQueries>();
builder.Services.AddScoped<IMeterManagementQueries, MeterManagementQueries>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options => options.SwaggerDoc("v1", new OpenApiInfo
{
    Title = "MDMS Phase 1 read API",
    Version = "v1",
    Description = "Read-only access to the seeded development dataset. Scope selects the preview shown by MVC."
}));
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
    app.Logger.LogInformation(seeded ? "Development snapshot installed." : "Existing data found. Seed skipped.");
    return;
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseHttpsRedirection();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapControllers();
await app.RunAsync();
