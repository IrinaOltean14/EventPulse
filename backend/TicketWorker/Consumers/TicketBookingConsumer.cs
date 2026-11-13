using Contracts;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using TicketWorker.Data;
using TicketWorker.Services;

namespace TicketWorker.Consumers
{
    internal class TicketBookingConsumer : IConsumer<ProcessTicketBookingCommand>
    {
        private readonly TicketDbContext _dbContext;
        private readonly ITicketEmailService _emailService;
        private readonly ILogger<TicketBookingConsumer> _logger;
        private readonly IPublishEndpoint _publishEndpoint;

        public TicketBookingConsumer(
        TicketDbContext dbContext,
        ITicketEmailService emailService,
        ILogger<TicketBookingConsumer> logger,
        IPublishEndpoint publishEndpoint)
        {
            _dbContext = dbContext;
            _emailService = emailService;
            _logger = logger;
            _publishEndpoint = publishEndpoint;
        }

        public async Task Consume(ConsumeContext<ProcessTicketBookingCommand> context)
        {
            var msg = context.Message;
            _logger.LogInformation("Processing Ticket Command: BookingId={Id}", msg.BookingId);

            // 1. Validation rule (prevents processing invalid data)
            if (msg.Amount < 0)
            {
                _logger.LogError("Negative booking amount ({Amount}) rejected for {Id}", msg.Amount, msg.BookingId);
                throw new ArgumentException("Booking amount cannot be negative.");
            }

            // 2. Reuse an existing ticket so a failed email can be retried without duplicating it
            var existingTicket = await _dbContext.Tickets
                .FirstOrDefaultAsync(t => t.BookingId == msg.BookingId);

            var ticket = existingTicket;
            if (ticket == null)
            {
                ticket = new TicketRecord
                {
                    Id = Guid.NewGuid(),
                    BookingId = msg.BookingId,
                    AttendeeName = msg.AttendeeName,
                    AttendeeEmail = msg.AttendeeEmail,
                    SessionId = msg.SessionId,
                    SessionName = msg.SessionName,
                    AmountPaid = msg.Amount,
                    TicketStatus = "Confirmed",
                    ProcessedAtUtc = DateTime.UtcNow
                };

                _dbContext.Tickets.Add(ticket);
                await _dbContext.SaveChangesAsync(context.CancellationToken);

                _logger.LogInformation("Ticket persisted to database with Record ID: {RecordId}", ticket.Id);
            }

            // 3. Send confirmation email; an unrecorded send is retried with the ticket command
            if (_emailService.IsConfigured && ticket.EmailSentAtUtc == null)
            {
                await _emailService.SendConfirmationEmailAsync(
                    ticket.AttendeeEmail,
                    ticket.AttendeeName,
                    ticket.SessionName,
                    ticket.AmountPaid,
                    ticket.BookingId,
                    context.CancellationToken);

                ticket.EmailSentAtUtc = DateTime.UtcNow;
                await _dbContext.SaveChangesAsync(context.CancellationToken);
            }
            else if (!_emailService.IsConfigured)
            {
                _logger.LogWarning(
                    "Confirmation email for booking {BookingId} was not sent because Mailjet SMTP is not configured.",
                    msg.BookingId);
            }

            _logger.LogInformation("Successfully completed booking pipeline for {BookingId}", msg.BookingId);

            await _publishEndpoint.Publish(new TicketProcessedEvent(
                msg.BookingId,
                msg.AttendeeEmail,
                msg.AttendeeName,
                msg.SessionName,
                "Confirmed",
                DateTime.UtcNow
            ), context.CancellationToken);
        }
    }
}
