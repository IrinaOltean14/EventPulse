namespace Contracts
{
    public class ProcessTicketBookingCommand
    {
        public ProcessTicketBookingCommand(
        Guid bookingId,
        string attendeeEmail,
        string attendeeName,
        int sessionId,
        string sessionName,
        decimal amount,
        DateTime createdAtUtc)
        {
            BookingId = bookingId;
            AttendeeEmail = attendeeEmail;
            AttendeeName = attendeeName;
            SessionId = sessionId;
            SessionName = sessionName;
            Amount = amount;
            CreatedAtUtc = createdAtUtc;
        }

        public Guid BookingId { get; set; }
        public string AttendeeEmail { get; set; } = string.Empty;
        public string AttendeeName { get; set; } = string.Empty;
        public int SessionId { get; set; }
        public string SessionName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public DateTime CreatedAtUtc { get; set; }
    }
}
