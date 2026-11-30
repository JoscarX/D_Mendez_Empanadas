using D_Mendez_Empanadas.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace D_Mendez_Empanadas.Data.Context;

public class DMendezEmpanadasContext(DbContextOptions<DMendezEmpanadasContext> options) : DbContext(options)
{
    public virtual DbSet<TestEntity> TestEntity => Set<TestEntity>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TestEntity>(entity =>
        {
            entity.HasKey(item => item.IdTest);
            entity.Property(item => item.nameTest).HasMaxLength(50);
        });

        modelBuilder.Entity<Product>().HasOne<Category>().WithMany()
            .HasForeignKey(item => item.CategoryId);
        modelBuilder.Entity<Promotion>().HasMany(item => item.Products).WithMany();
        modelBuilder.Entity<Promotion>().HasMany(item => item.Categories).WithMany();
        modelBuilder.Entity<Order>().HasIndex(item => new { item.CustomerId, item.RequestId }).IsUnique();
        modelBuilder.Entity<Order>().HasIndex(item => item.PaymentReference).IsUnique();
        modelBuilder.Entity<Order>().Property(item => item.Status).IsConcurrencyToken();
        modelBuilder.Entity<OrderEvent>().HasIndex(item => new { item.OrderId, item.Current }).IsUnique();
        modelBuilder.Entity<OrderNotification>().HasIndex(item => new { item.OrderId, item.Status }).IsUnique();
    }
}
