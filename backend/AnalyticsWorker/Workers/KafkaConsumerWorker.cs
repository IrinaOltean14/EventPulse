using AnalyticsWorker.Data;
using Confluent.Kafka;
using System.Text.Json;
using Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MassTransit;

namespace AnalyticsWorker.Workers
{
    public class KafkaConsumerWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _configuration;
        private readonly ILogger<KafkaConsumerWorker> _logger;
        private readonly string _topic;
        private readonly ConsumerConfig _consumerConfig;

        public KafkaConsumerWorker(
            IServiceScopeFactory scopeFactory,
            IConfiguration configuration,
            ILogger<KafkaConsumerWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _configuration = configuration;
            _logger = logger;

            _topic = _configuration["Kafka:Topic"] ?? "ticket-reserved-events";

            _consumerConfig = new ConsumerConfig
            {
                BootstrapServers = _configuration["Kafka:BootstrapServers"] ?? "localhost:9092",
                GroupId = _configuration["Kafka:GroupId"] ?? "conference-analytics-group",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false // Manual commit ensures at-least-once reliability
            };
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Yield();

            _logger.LogInformation(">>> [AnalyticsWorker] Kafka consumer starting on topic '{Topic}'...", _topic);

            using var consumer = new ConsumerBuilder<string, string>(_consumerConfig)
                .SetErrorHandler((_, e) => _logger.LogError("Kafka error: {Reason}", e.Reason))
                .Build();

            consumer.Subscribe(_topic);

            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        var consumeResult = consumer.Consume(TimeSpan.FromMilliseconds(500));
                        if (consumeResult == null)
                        {
                            continue;
                        }

                        _logger.LogInformation("Consumed event from Kafka at Partition: {Partition}, Offset: {Offset}",
                            consumeResult.Partition.Value, consumeResult.Offset.Value);

                        await ProcessMessageAsync(consumeResult.Message.Value, stoppingToken);

                        // Commit offset only after DB persistence and alert emission succeed
                        consumer.Commit(consumeResult);
                    }
                    catch (ConsumeException ex)
                    {
                        _logger.LogError(ex, "Error while consuming from Kafka topic '{Topic}'.", _topic);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Unexpected error processing Kafka message.");
                        await Task.Delay(1000, stoppingToken);
                    }
                }
            }
            finally
            {
                try
                {
                    consumer.Close();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error closing Kafka consumer cleanly.");
                }
            }

            _logger.LogInformation(">>> [AnalyticsWorker] Kafka consumer stopped.");
        }

        private async Task ProcessMessageAsync(string jsonPayload, CancellationToken cancellationToken)
        {
            SeatReservedEvent? seatEvent;
            try
            {
                seatEvent = JsonSerializer.Deserialize<SeatReservedEvent>(jsonPayload, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Failed to deserialize Kafka payload: {Payload}", jsonPayload);
                return;
            }

            if (seatEvent == null)
            {
                _logger.LogWarning("Deserialized SeatReservedEvent was null. Payload: {Payload}", jsonPayload);
                return;
            }

            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AnalyticsDbContext>();
            var publishEndpoint = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();

            // 1. Update or create the running session statistics (SessionStat)
            var stat = await dbContext.SessionStats
                .FirstOrDefaultAsync(s => s.SessionId == seatEvent.SessionId, cancellationToken);

            if (stat == null)
            {
                stat = new SessionStat
                {
                    SessionId = seatEvent.SessionId,
                    SessionTitle = seatEvent.SessionName,
                    TotalSeatsReserved = 1,
                    MaxCapacity = 100,
                    AlertDispatched = false
                };
                dbContext.SessionStats.Add(stat);
            }
            else
            {
                stat.TotalSeatsReserved++;
                if (string.IsNullOrEmpty(stat.SessionTitle) && !string.IsNullOrEmpty(seatEvent.SessionName))
                {
                    stat.SessionTitle = seatEvent.SessionName;
                }
            }

            // 2. Append event to immutable audit log (StreamEventAuditLog)
            dbContext.AuditLogs.Add(new StreamEventAuditLog
            {
                Id = Guid.NewGuid(),
                BookingId = seatEvent.BookingId,
                SessionId = seatEvent.SessionId,
                SessionName = seatEvent.SessionName,
                AttendeeEmail = seatEvent.AttendeeEmail,
                OccurredAtUtc = seatEvent.OccurredAtUtc != default ? seatEvent.OccurredAtUtc : DateTime.UtcNow,
                ProcessedAtUtc = DateTime.UtcNow
            });

            await dbContext.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Updated analytics for Session '{Title}' ({Id}): {Reserved}/{Max} seats booked.",
                stat.SessionTitle, stat.SessionId, stat.TotalSeatsReserved, stat.MaxCapacity);

            // 3. Evaluate capacity threshold (Alert at >= 80% occupancy)
            if (stat.MaxCapacity > 0)
            {
                double occupancy = ((double)stat.TotalSeatsReserved / stat.MaxCapacity) * 100.0;

                if (occupancy >= 80.0 && !stat.AlertDispatched)
                {
                    var severity = occupancy >= 95.0 ? "Critical" : "Warning";

                    _logger.LogWarning(">>> [THRESHOLD HIT] Session '{Title}' has reached {Occupancy:F1}% capacity! Emitting alert to RabbitMQ...",
                        stat.SessionTitle, occupancy);

                    await publishEndpoint.Publish(new SessionNearingCapacityAlertEvent(
                        stat.SessionId,
                        stat.SessionTitle,
                        stat.TotalSeatsReserved,
                        stat.MaxCapacity,
                        Math.Round(occupancy, 1),
                        severity,
                        DateTime.UtcNow
                    ), cancellationToken);

                    // Mark alerted to avoid spamming the admin on every subsequent booking
                    stat.AlertDispatched = true;
                    await dbContext.SaveChangesAsync(cancellationToken);
                }
            }
        }
    }
}
