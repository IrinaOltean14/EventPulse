namespace Contracts
{
    public class SessionNearingCapacityAlertEvent
    {
        public int SessionId { get; set; }
        public string SessionTitle { get; set; } = string.Empty;
        public int ReservedSeats { get; set; }
        public int MaxCapacity { get; set; }
        public double OccupancyPercentage { get; set; }
        public string Severity { get; set; } = "Warning"; // "Warning" (>=80%) or "Critical" (>=95%)
        public DateTime AlertTriggeredAtUtc { get; set; }

        public SessionNearingCapacityAlertEvent() { }

        public SessionNearingCapacityAlertEvent(
            int sessionId,
            string sessionTitle,
            int reservedSeats,
            int maxCapacity,
            double occupancyPercentage,
            string severity,
            DateTime alertTriggeredAtUtc)
        {
            SessionId = sessionId;
            SessionTitle = sessionTitle;
            ReservedSeats = reservedSeats;
            MaxCapacity = maxCapacity;
            OccupancyPercentage = occupancyPercentage;
            Severity = severity;
            AlertTriggeredAtUtc = alertTriggeredAtUtc;
        }
    }
}
