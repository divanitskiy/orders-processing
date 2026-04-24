using Microsoft.EntityFrameworkCore;
using OrderProcessing.Api.Domain;

namespace OrderProcessing.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders { get; set; }

    public DbSet<InventoryItem> Inventory { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InventoryItem>(item =>
        {
            item.ToTable("inventory");
            item.HasKey(i => i.Id);

            item.Property(i => i.ProductId)
                .HasMaxLength(200);

            item.Property(i => i.Name)
                .IsRequired()
                .HasMaxLength(200);

            item.Property(i => i.StockAvailable)
                .IsRequired();

            item.Property(i => i.Price)
                .HasPrecision(18, 4);
        });

        modelBuilder.Entity<Order>(order =>
        {
            order.HasKey(o => o.Id);

            order.Property(o => o.CustomerId)
                 .IsRequired()
                 .HasMaxLength(200);

            order.Property(o => o.TotalAmount)
                 .HasPrecision(18, 4);

            order.Property(o => o.Status)
                 .HasConversion<string>()
                 .IsRequired();

            order.Property(o => o.CreatedAt).IsRequired();

            order.OwnsMany(o => o.Items, item =>
            {
                item.ToTable("order_items");
                item.WithOwner()
                    .HasForeignKey("OrderId");
                item.HasKey("Id");

                item.Property(i => i.ProductId)
                    .IsRequired()
                    .HasMaxLength(200);

                item.Property(i => i.UnitPrice)
                    .HasPrecision(18, 4);

                item.Property(i => i.Quantity)
                    .IsRequired();
            });

            order.ToTable("orders");
        });
    }
}