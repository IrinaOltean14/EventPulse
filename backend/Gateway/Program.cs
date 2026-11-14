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

var redisConnectionString = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379";

// 1. Add SignalR with a shared backplane for notifications across Gateway replicas.
builder.Services.AddSignalR()
    .AddStackExchangeRedis(redisConnectionString);
builder.Services.AddSingleton<IUserIdProvider, EmailBasedUserIdProvider>();

// 2. Add Auth DbContext with PostgreSQL
var connectionString = builder.Configuration.GetConnectionString("AuthDb")
    ?? "Host=localhost;Port=5432;Database=eventpulse;Username=eventpulse;Password=eventpulse_dev_password";

if (args.Contains("--initialize-database", StringComparer.OrdinalIgnoreCase))
{
    var dbOptions = new DbContextOptionsBuilder<AuthDbContext>()
        .UseNpgsql(connectionString)
        .Options;
    await using var db = new AuthDbContext(dbOptions);
    await AuthDbInitializer.InitializeAsync(db);
    return;
}

builder.Services.AddDbContext<AuthDbContext>(options =>
    options.UseNpgsql(connectionString));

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

app.Run();