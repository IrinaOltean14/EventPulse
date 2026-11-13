namespace TicketWorker.Data
{
    public class TicketRecord
    {
        public Guid Id { get; set; }
        public Guid BookingId { get; set; }
        public string AttendeeName { get; set; } = string.Empty;
        public string AttendeeEmail { get; set; } = string.Empty;
        public int SessionId { get; set; }
        public string SessionName { get; set; } = string.Empty;
        public decimal AmountPaid { get; set; }
        public string TicketStatus { get; set; } = "Confirmed";
        public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? EmailSentAtUtc { get; set; }
    }
}
