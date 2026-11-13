namespace Gateway.Data
{
    public class User
    {
        public Guid Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string Role { get; set; } = "Attendee"; // "Attendee" or "Admin"
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
