using Contracts;
using MassTransit;
using Gateway.Hubs;
using Microsoft.AspNetCore.SignalR;
using Gateway.Data;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Consumers
{
    public class TicketProcessedConsumer : IConsumer<TicketProcessedEvent>
    {
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly AuthDbContext _authDbContext;
        private readonly ILogger<TicketProcessedConsumer> _logger;

        public TicketProcessedConsumer(
            IHubContext<NotificationHub> hubContext,
            AuthDbContext authDbContext,
            ILogger<TicketProcessedConsumer> logger)
        {
            _hubContext = hubContext;
            _authDbContext = authDbContext;
            _logger = logger;
        }

        public async Task Consume(ConsumeContext<TicketProcessedEvent> context)
        {
            var msg = context.Message;
            _logger.LogInformation(">>> [Gateway] Ticket finalized for {Email}. Updating capacity now.", msg.AttendeeEmail);

            // 1. Decrement capacity in the DB now that the ticket actually exists
            int remainingCapacity = 0;
            var session = await _authDbContext.Sessions.FirstOrDefaultAsync(s => s.Title == msg.SessionName);
            if (session != null && session.Capacity > 0)
            {
                session.Capacity--;
                await _authDbContext.SaveChangesAsync();
                remainingCapacity = session.Capacity;
            }

            // 2. Broadcast the NEW accurate capacity to everyone browsing the catalog
            if (session != null)
            {
                await _hubContext.Clients.All.SendAsync("OnCapacityUpdated", new
                {
                    SessionId = session.Id,
                    RemainingSeats = remainingCapacity
                });
            }

            await _hubContext.Clients.All.SendAsync("OnAdminLiveFeedUpdate", new
            {
                Type = "Booking",
                Session = msg.SessionName,
                Attendee = msg.AttendeeName,
                Timestamp = msg.ProcessedAtUtc
            });

            // 3. Notify the specific attendee that their ticket is ready
            await _hubContext.Clients.Group(msg.AttendeeEmail).SendAsync("OnTicketConfirmed", new
            {
                BookingId = msg.BookingId,
                AttendeeName = msg.AttendeeName,
                SessionName = msg.SessionName,
                Status = msg.Status,
                BadgeUrl = $"/api/bookings/{msg.BookingId}/badge?name={Uri.EscapeDataString(msg.AttendeeName)}&session={Uri.EscapeDataString(msg.SessionName)}"
            });
        }
    }
}
