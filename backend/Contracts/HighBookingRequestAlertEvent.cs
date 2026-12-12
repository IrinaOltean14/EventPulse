namespace Contracts
{
    public class HighBookingRequestAlertEvent
    {
        public int SessionId { get; set; }
        public string SessionTitle { get; set; } = string.Empty;
        public int BookingRequestCount { get; set; }
        public DateTime AlertTriggeredAtUtc { get; set; }

        public HighBookingRequestAlertEvent() { }

        public HighBookingRequestAlertEvent(
            int sessionId,
            string sessionTitle,
            int bookingRequestCount,
            DateTime alertTriggeredAtUtc)
        {
            SessionId = sessionId;
            SessionTitle = sessionTitle;
            BookingRequestCount = bookingRequestCount;
            AlertTriggeredAtUtc = alertTriggeredAtUtc;
        }
    }
}
