namespace TicketWorker.Services
{
    public interface ITicketEmailService
    {
        bool IsConfigured { get; }

        Task SendConfirmationEmailAsync(
            string recipientEmail,
            string recipientName,
            string sessionTitle,
            decimal amountPaid,
            Guid bookingId,
            CancellationToken cancellationToken);
    }
}
