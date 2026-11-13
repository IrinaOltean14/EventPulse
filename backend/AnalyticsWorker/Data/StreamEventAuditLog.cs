namespace AnalyticsWorker.Data
{
    public class StreamEventAuditLog
    {
        public Guid Id { get; set; }
        public Guid BookingId { get; set; }
        public int SessionId { get; set; }
        public string SessionName { get; set; } = string.Empty;
        public string AttendeeEmail { get; set; } = string.Empty;
        public DateTime OccurredAtUtc { get; set; }
        public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
