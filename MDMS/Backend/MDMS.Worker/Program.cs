using MDMS.Infrastructure.Phase3Operations;
using MDMS.Infrastructure.PostgreSql;
using MDMS.Worker;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

var connection = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connection))
    connection = Environment.GetEnvironmentVariable("NEON_DATABASE_CONNECTION_STRING");
if (string.IsNullOrWhiteSpace(connection))
    throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection for MDMS.Worker.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options
    .UseNpgsql(connection, npgsql => npgsql.CommandTimeout(60))
    .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddScoped<MeterCommandProcessor>();
builder.Services.AddHostedService<RabbitMqCommandWorker>();

var host = builder.Build();
host.Run();
