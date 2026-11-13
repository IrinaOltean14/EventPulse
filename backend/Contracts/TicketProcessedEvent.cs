namespace Contracts
{
    public class TicketProcessedEvent
    {
        public Guid BookingId { get; set; }
        public string AttendeeEmail { get; set; } = string.Empty;
        public string AttendeeName { get; set; } = string.Empty;
        public string SessionName { get; set; } = string.Empty;
        public string Status { get; set; } = "Confirmed";
        public DateTime ProcessedAtUtc { get; set; }

        public TicketProcessedEvent() { }

        public TicketProcessedEvent(
            Guid bookingId,
            string attendeeEmail,
            string attendeeName,
            string sessionName,
            string status,
            DateTime processedAtUtc)
        {
            BookingId = bookingId;
            AttendeeEmail = attendeeEmail;
            AttendeeName = attendeeName;
            SessionName = sessionName;
            Status = status;
            ProcessedAtUtc = processedAtUtc;
        }
    }
}
