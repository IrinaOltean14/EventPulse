using Microsoft.EntityFrameworkCore;

namespace Gateway.Data;

public static class AuthDbInitializer
{
    public static async Task InitializeAsync(AuthDbContext db)
    {
        await db.Database.MigrateAsync();

        if (!await db.Users.AnyAsync())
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
            await db.SaveChangesAsync();
        }

        if (!await db.Sessions.AnyAsync())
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
                },
                new ConferenceSession
                {
                    Id = 4,
                    Title = "Serverless Architectures",
                    Speaker = "Dr. M",
                    Description = "Cost optimization, cold starts, and building scalable on-demand compute.",
                    Room = "Workshop Room 7",
                    StartTimeUtc = DateTime.UtcNow.AddDays(8).Date.AddHours(9),
                    Price = 19.99m,
                    Capacity = 6
                }
            );
            await db.SaveChangesAsync();
        }
    }
}
