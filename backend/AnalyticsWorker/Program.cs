using AnalyticsWorker.Data;
using AnalyticsWorker.Workers;
using Microsoft.EntityFrameworkCore;
var builder = Host.CreateApplicationBuilder(args);

// Read Connection String
var connectionString = builder.Configuration.GetConnectionString("AnalyticsDb")
                       ?? "Data Source=analytics.db";

builder.Services.AddDbContext<AnalyticsDbContext>(options =>
    options.UseSqlite(connectionString));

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
