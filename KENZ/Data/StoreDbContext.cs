using KENZ.Models;
using Microsoft.EntityFrameworkCore;

namespace KENZ.Data;

public sealed class StoreDbContext(DbContextOptions<StoreDbContext> options) : DbContext(options)
{
    public DbSet<StoreProduct> Products => Set<StoreProduct>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<StoreCategory> Categories => Set<StoreCategory>();
    public DbSet<StoreVariant> ProductVariants => Set<StoreVariant>();
    public DbSet<StoreOrder> Orders => Set<StoreOrder>();
    public DbSet<StoreOrderItem> OrderItems => Set<StoreOrderItem>();
    public DbSet<StoreCustomer> Customers => Set<StoreCustomer>();
    public DbSet<StoreCoupon> Coupons => Set<StoreCoupon>();
    public DbSet<StatusUpdate> OrderStatusHistory => Set<StatusUpdate>();
    public DbSet<InventoryMovement> InventoryMovements => Set<InventoryMovement>();
    public DbSet<StoreSetting> Settings => Set<StoreSetting>();
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<NewsletterSubscriber> NewsletterSubscribers => Set<NewsletterSubscriber>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoreProduct>().Property(p => p.Price).HasPrecision(18, 2);
        modelBuilder.Entity<StoreProduct>().Property(p => p.DiscountPrice).HasPrecision(18, 2);
        modelBuilder.Entity<StoreProduct>().HasOne(p=>p.CategoryInfo).WithMany(c=>c.Products).HasForeignKey(p=>p.Category).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StoreCategory>().HasOne(c=>c.ParentCategory).WithMany(c=>c.Children).HasForeignKey(c=>c.ParentCategoryId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StoreCategory>().HasData(
            new StoreCategory { Id="women", Name="Women's Accessories", Active=true, SortOrder=1 },
            new StoreCategory { Id="men", Name="Men's Accessories", Active=true, SortOrder=2 });
        modelBuilder.Entity<StoreProduct>().HasMany(p => p.Variants).WithOne().HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StoreProduct>().HasMany(p=>p.Images).WithOne().HasForeignKey(i=>i.ProductId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StoreVariant>().Property(v => v.Price).HasPrecision(18, 2);
        modelBuilder.Entity<StoreVariant>().HasIndex(v => v.SKU).IsUnique();
        modelBuilder.Entity<StoreOrder>().HasIndex(o => o.Reference).IsUnique();
        modelBuilder.Entity<StoreOrder>().Property(o => o.Subtotal).HasPrecision(18, 2);
        modelBuilder.Entity<StoreOrder>().Property(o => o.Discount).HasPrecision(18, 2);
        modelBuilder.Entity<StoreOrder>().Property(o => o.Total).HasPrecision(18, 2);
        modelBuilder.Entity<StoreOrder>().HasMany(o => o.Items).WithOne(i => i.Order).HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StoreOrder>().HasMany(o => o.History).WithOne(h => h.Order).HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StoreCustomer>().HasIndex(c => c.Phone).IsUnique();
        modelBuilder.Entity<StoreCoupon>().Property(c => c.Value).HasPrecision(18, 2);
        modelBuilder.Entity<StoreCoupon>().Property(c => c.MinimumOrder).HasPrecision(18, 2);
        modelBuilder.Entity<StoreCoupon>().Property(c => c.MaximumDiscount).HasPrecision(18, 2);
        modelBuilder.Entity<StoreOrderItem>().Property(i => i.UnitPrice).HasPrecision(18, 2);
        modelBuilder.Entity<StoreOrderItem>().Property(i => i.Total).HasPrecision(18, 2);
        modelBuilder.Entity<InventoryMovement>().HasIndex(m => m.CreatedAt);
        modelBuilder.Entity<StoreSetting>().ToTable("StoreSettings");
        modelBuilder.Entity<AdminUser>().HasIndex(a => a.UserName).IsUnique();
        modelBuilder.Entity<NewsletterSubscriber>().HasIndex(s => s.SubscribedAt);
    }
}
