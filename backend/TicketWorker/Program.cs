using MassTransit;
using Microsoft.EntityFrameworkCore;
using TicketWorker.Consumers;
using TicketWorker.Data;
using TicketWorker.Services;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("TicketDb")
                       ?? "Data Source=tickets.db";

builder.Services.AddDbContext<TicketDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddHttpClient();
builder.Services.AddSingleton<ITicketEmailService, TicketEmailService>();

// Register MassTransit with RabbitMQ
builder.Services.AddMassTransit(x =>
{
    // Register the consumer
    x.AddConsumer<TicketBookingConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        // Read host from configuration or default to localhost
        var host = builder.Configuration["RabbitMQ:Host"] ?? "localhost";
        var user = builder.Configuration["RabbitMQ:Username"] ?? "guest";
        var pass = builder.Configuration["RabbitMQ:Password"] ?? "guest";

        cfg.Host(host, "/", h =>
        {
            h.Username(user);
            h.Password(pass);
        });

        // Set up the queue endpoint and retry policy
        cfg.ReceiveEndpoint("ticket-processing-queue", endpoint =>
        {
            // If processing fails, retry up to 3 times before moving to an error queue
            endpoint.UseMessageRetry(r => r.Interval(3, TimeSpan.FromSeconds(2)));
            endpoint.ConfigureConsumer<TicketBookingConsumer>(context);
        });
    });
});

var host = builder.Build();

// Ensure the SQLite database file and tables exist on startup
using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TicketDbContext>();
    db.Database.EnsureCreated();

    var connection = db.Database.GetDbConnection();
    await connection.OpenAsync();

    await using var checkColumn = connection.CreateCommand();
    checkColumn.CommandText = "PRAGMA table_info('Tickets');";
    var hasEmailSentAt = false;
    await using (var reader = await checkColumn.ExecuteReaderAsync())
    {
        while (await reader.ReadAsync())
        {
            if (reader.GetString(1) == "EmailSentAtUtc")
            {
                hasEmailSentAt = true;
                break;
            }
        }
    }

    if (!hasEmailSentAt)
    {
        await using var addColumn = connection.CreateCommand();
        addColumn.CommandText = "ALTER TABLE \"Tickets\" ADD COLUMN \"EmailSentAtUtc\" TEXT NULL;";
        await addColumn.ExecuteNonQueryAsync();
    }

    await connection.CloseAsync();
}

host.Run();