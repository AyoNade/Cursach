using database.Models;
using Microsoft.EntityFrameworkCore;

namespace database
{
    public class Appdatabase : DbContext
    {
        public Appdatabase(DbContextOptions<Appdatabase> options) : base(options) { }

        public DbSet<User> Users { get; set; }
        public DbSet<Food> Foods { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
        }
    }
}
