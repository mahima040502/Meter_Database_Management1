using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<JwtForwardingHandler>();

void ConfigureApiClient(HttpClient client)
{
    var baseUrl = builder.Configuration["ApiSettings:BaseUrl"];
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiBase))
        throw new InvalidOperationException("Set ApiSettings:BaseUrl to the running MDMS API URL.");
    client.BaseAddress = apiBase;
    client.Timeout = TimeSpan.FromSeconds(30);
}

builder.Services.AddHttpClient<AuthApiClient>(ConfigureApiClient)
    .AddHttpMessageHandler<JwtForwardingHandler>();
builder.Services.AddHttpClient<DashboardApiClient>(ConfigureApiClient)
    .AddHttpMessageHandler<JwtForwardingHandler>();
builder.Services.AddHttpClient<PortalApiClient>(ConfigureApiClient)
    .AddHttpMessageHandler<JwtForwardingHandler>();
builder.Services.AddHttpClient<ManagementApiClient>(ConfigureApiClient)
    .AddHttpMessageHandler<JwtForwardingHandler>();
builder.Services.AddHttpClient<Phase3ApiClient>(ConfigureApiClient)
    .AddHttpMessageHandler<JwtForwardingHandler>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.AccessDeniedPath = "/access-denied";
        options.Cookie.Name = "mdms.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Analytics/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseStatusCodePagesWithReExecute("/utility/not-found");
app.MapControllerRoute(name: "default", pattern: "{controller=Account}/{action=Login}/{id?}");
app.MapControllers();
app.Run();
