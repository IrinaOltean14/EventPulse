using Microsoft.EntityFrameworkCore;

namespace TicketWorker.Data
{
    public class TicketDbContext : DbContext
    {
        public DbSet<TicketRecord> Tickets => Set<TicketRecord>();

        public TicketDbContext(DbContextOptions<TicketDbContext> options)
            : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TicketRecord>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.BookingId).IsUnique();
                entity.Property(e => e.AmountPaid).HasPrecision(18, 2);
            });
        }
    }
}
