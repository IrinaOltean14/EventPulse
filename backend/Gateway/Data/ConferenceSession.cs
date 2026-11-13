namespace Gateway.Data
{
    public class ConferenceSession
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Speaker { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Room { get; set; } = string.Empty;
        public DateTime StartTimeUtc { get; set; }
        public decimal Price { get; set; }
        public int Capacity { get; set; } = 100;
    }
}
