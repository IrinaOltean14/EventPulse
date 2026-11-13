using System.Text;
using Confluent.Kafka;
using Gateway.Consumers;
using Gateway.Data;
using Gateway.Hubs;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();

// 1. Add SignalR & user ID mapping for targeted notifications
builder.Services.AddSignalR();
builder.Services.AddSingleton<IUserIdProvider, EmailBasedUserIdProvider>();

// 2. Add Auth DbContext with SQLite
var connectionString = builder.Configuration.GetConnectionString("AuthDb") ?? "Data Source=users.db";
builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseSqlite(connectionString));

// 3. CORS Configuration
// Note: SignalR WebSockets require SetIsOriginAllowed / AllowCredentials when called from a browser
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// 4. Secured REST: Configure JWT Bearer Authentication
var jwtConfig = builder.Configuration.GetSection("Jwt");
var secretKey = Encoding.UTF8.GetBytes(jwtConfig["Key"]!);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtConfig["Issuer"],
        ValidAudience = jwtConfig["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(secretKey)
    };

    // Allows SignalR client to send JWT via query string access_token (browser WebSocket standard)
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

// 5. RabbitMQ via MassTransit: Producers AND Consumers
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<TicketProcessedConsumer>();
    x.AddConsumer<SessionAlertConsumer>(); // <-- Add this

    x.UsingRabbitMq((context, cfg) =>
    {
        var rabbitSection = builder.Configuration.GetSection("RabbitMQ");
        cfg.Host(rabbitSection["Host"] ?? "localhost", "/", h =>
        {
            h.Username(rabbitSection["Username"] ?? "guest");
            h.Password(rabbitSection["Password"] ?? "guest");
        });

        cfg.ReceiveEndpoint("gateway-ticket-notifications-queue", endpoint =>
        {
            endpoint.ConfigureConsumer<TicketProcessedConsumer>(context);
        });

        cfg.ReceiveEndpoint("gateway-session-alerts-queue", endpoint =>
        {
            endpoint.ConfigureConsumer<SessionAlertConsumer>(context); // Dedicated queue
        });
    });
});

// 6. Kafka Producer Setup (Events to AnalyticsWorker)
var kafkaConfig = new ProducerConfig
{
    BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] ?? "localhost:9092"
};
builder.Services.AddSingleton<IProducer<string, string>>(
    new ProducerBuilder<string, string>(kafkaConfig).Build());

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// 7. Map SignalR Hub
app.MapHub<NotificationHub>("/hubs/notifications");

// Database Initialization & Seeding
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
    db.Database.EnsureCreated();

    if (!db.Users.Any())
    {
        db.Users.AddRange(
            new User
            {
                Id = Guid.NewGuid(),
                FullName = "Attendee",
                Email = "attendee@conference.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("123"),
                Role = "Attendee"
            },
            new User
            {
                Id = Guid.NewGuid(),
                FullName = "Admin",
                Email = "admin@conference.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("123"),
                Role = "Admin"
            }
        );
        db.SaveChanges();
    }

    if (!db.Sessions.Any())
    {
        db.Sessions.AddRange(
            new ConferenceSession
            {
                Id = 1,
                Title = "Designing Event-Driven Microservices with .NET",
                Speaker = "Dr. E",
                Description = "Deep dive into MassTransit, RabbitMQ, and real-time streaming architectures.",
                Room = "Auditorium A",
                StartTimeUtc = DateTime.UtcNow.AddDays(2).Date.AddHours(10),
                Price = 49.99m,
                Capacity = 100
            },
            new ConferenceSession
            {
                Id = 2,
                Title = "High-Throughput Streaming with Apache Kafka",
                Speaker = "Dr. C",
                Description = "Handling millions of records, partition strategies, and offset management.",
                Room = "Hall B",
                StartTimeUtc = DateTime.UtcNow.AddDays(2).Date.AddHours(13),
                Price = 59.99m,
                Capacity = 80
            },
            new ConferenceSession
            {
                Id = 3,
                Title = "Serverless Architectures & FaaS Patterns",
                Speaker = "Dr. K",
                Description = "Cost optimization, cold starts, and building scalable on-demand compute.",
                Room = "Workshop Room 1",
                StartTimeUtc = DateTime.UtcNow.AddDays(3).Date.AddHours(9),
                Price = 29.99m,
                Capacity = 50
            }
        );
        db.SaveChanges();
    }
}

app.Run();