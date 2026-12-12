using Contracts;
using Gateway.Hubs;
using MassTransit;
using Microsoft.AspNetCore.SignalR;

namespace Gateway.Consumers
{
    public class SessionAlertConsumer : IConsumer<HighBookingRequestAlertEvent>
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

        public async Task Consume(ConsumeContext<HighBookingRequestAlertEvent> context)
        {
            var alert = context.Message;
            _logger.LogWarning(">>> [Gateway] Received high booking-request alert from AnalyticsWorker: {Session} has {Count} requests.",
                alert.SessionTitle, alert.BookingRequestCount);

            await _hubContext.Clients.All.SendAsync("OnHighBookingRequestAlert", new
            {
                SessionId = alert.SessionId,
                SessionTitle = alert.SessionTitle,
                BookingRequestCount = alert.BookingRequestCount,
                Timestamp = alert.AlertTriggeredAtUtc
            });
        }
    }
}
