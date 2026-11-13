namespace AnalyticsWorker.Data
{
    public class SessionStat
    {
        public int SessionId { get; set; }
        public string SessionTitle { get; set; } = string.Empty;
        public int TotalSeatsReserved { get; set; }
        public int MaxCapacity { get; set; } = 100; // or configured per session
        public bool AlertDispatched { get; set; } = false; // prevents spamming the admin on every single ticket
    }
}
