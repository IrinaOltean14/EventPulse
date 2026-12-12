using AnalyticsWorker.Data;
using AnalyticsWorker.Workers;
using MassTransit;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

// Read Connection String
var connectionString = builder.Configuration.GetConnectionString("AnalyticsDb")
                       ?? "Data Source=analytics.db";

builder.Services.AddDbContext<AnalyticsDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddMassTransit(x =>
{
    x.UsingRabbitMq((_, cfg) =>
    {
        var rabbitSection = builder.Configuration.GetSection("RabbitMQ");
        cfg.Host(rabbitSection["Host"] ?? "localhost", "/", host =>
        {
            host.Username(rabbitSection["Username"] ?? "guest");
            host.Password(rabbitSection["Password"] ?? "guest");
        });
    });
});

// Register the Kafka Background Consumer
builder.Services.AddHostedService<KafkaConsumerWorker>();

var host = builder.Build();

// Ensure SQLite database & tables are created on launch
using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
    db.Database.EnsureCreated();
}

host.Run();
