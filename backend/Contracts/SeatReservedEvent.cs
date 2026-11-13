namespace Contracts
{
    public class SeatReservedEvent
    {
        public SeatReservedEvent(
        Guid bookingId,
        int sessionId,
        string sessionName,
        string attendeeEmail,
        DateTime occurredAtUtc)
        {
            BookingId = bookingId;
            SessionId = sessionId;
            SessionName = sessionName;
            AttendeeEmail = attendeeEmail;
            OccurredAtUtc = occurredAtUtc;
        }

        public Guid BookingId { get; set; }
        public int SessionId { get; set; }
        public string SessionName { get; set; } = string.Empty;
        public string AttendeeEmail { get; set; } = string.Empty;
        public DateTime OccurredAtUtc { get; set; } 
    }
}