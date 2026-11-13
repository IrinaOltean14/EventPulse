using Contracts;
using Gateway.Hubs;
using MassTransit;
using Microsoft.AspNetCore.SignalR;

namespace Gateway.Consumers
{
    public class SessionAlertConsumer : IConsumer<SessionNearingCapacityAlertEvent>
    {
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ILogger<SessionAlertConsumer> _logger;

        public SessionAlertConsumer(
            IHubContext<NotificationHub> hubContext,
            ILogger<SessionAlertConsumer> logger)
        {
            _hubContext = hubContext;
            _logger = logger;
        }

        public async Task Consume(ConsumeContext<SessionNearingCapacityAlertEvent> context)
        {
            var alert = context.Message;
            _logger.LogWarning(">>> [Gateway] Received Capacity Alert from AnalyticsWorker: {Session} at {Percent}%",
                alert.SessionTitle, alert.OccupancyPercentage);

            // Broadcast specifically to Admin clients (or to a dedicated group/all)
            await _hubContext.Clients.All.SendAsync("OnSessionNearingCapacityAlert", new
            {
                SessionId = alert.SessionId,
                SessionTitle = alert.SessionTitle,
                ReservedSeats = alert.ReservedSeats,
                MaxCapacity = alert.MaxCapacity,
                OccupancyPercentage = alert.OccupancyPercentage,
                Severity = alert.Severity,
                Timestamp = alert.AlertTriggeredAtUtc
            });
        }
    }
}
