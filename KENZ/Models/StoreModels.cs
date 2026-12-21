using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace KENZ.Models;

public sealed class StoreProduct
{
    [Key, StringLength(80)]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [StringLength(2000)] public string Description { get; set; } = "";
    [Required, StringLength(80)] public string Category { get; set; } = "women";
    [JsonIgnore] public StoreCategory? CategoryInfo { get; set; }
    [Range(0, 10000000)] public decimal Price { get; set; }
    [Range(0, 10000000)] public decimal? DiscountPrice { get; set; }
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+)?$"), StringLength(500)] public string ImageUrl { get; set; } = "";
    public List<string> Colors { get; set; } = [];
    public List<string> Sizes { get; set; } = [];
    public List<StoreVariant> Variants { get; set; } = [];
    public List<ProductImage> Images { get; set; } = [];
    [Range(0, 100000)] public int Stock { get; set; }
    public bool Active { get; set; } = true;
public bool Featured { get; set; }
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+)?$"), StringLength(500)] public string? Model3dUrl { get; set; }
    [StringLength(50)] public string? TryOnType { get; set; }
    public float ArScale { get; set; } = 1.0f;
    public float ArOffsetX { get; set; } = 0f;
    public float ArOffsetY { get; set; } = 0f;
    public float ArOffsetZ { get; set; } = 0f;
    public float ArRotationX { get; set; } = 0f;
    public float ArRotationY { get; set; } = 0f;
    public float ArRotationZ { get; set; } = 0f;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    [NotMapped] public int Popularity { get; set; }
}

public sealed class ProductImage
{
    public int Id { get; set; }
    [Required, StringLength(80)] public string ProductId { get; set; } = "";
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+)$"), StringLength(500)] public string Url { get; set; } = "";
    public int DisplayOrder { get; set; }
}

public sealed class ProductDetailsViewModel
{
    public StoreProduct Product { get; set; } = new();
    public IReadOnlyList<StoreProduct> RelatedProducts { get; set; } = [];
    public StoreSettingsRequest StoreSettings { get; set; } = new();
}

public sealed class StoreOrder
{
    [Key, StringLength(80)]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, StringLength(40)]
    public string Reference { get; set; } = "";
    [StringLength(80)] public string? CustomerId { get; set; }
    [JsonIgnore] public StoreCustomer? Customer { get; set; }
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string Notes { get; set; } = "";
    public List<StoreOrderItem> Items { get; set; } = [];
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "Pending";
    public bool StockDeducted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<StatusUpdate> History { get; set; } = [];
}

public sealed class StoreOrderItem
{
    public int Id { get; set; }
    [StringLength(80)] public string OrderId { get; set; } = "";
    [JsonIgnore] public StoreOrder? Order { get; set; }
    [StringLength(80)]
    public string ProductId { get; set; } = "";
    [StringLength(80)] public string? VariantId { get; set; }
    public string ProductName { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal Total { get; set; }
    public string Color { get; set; } = "";
    public string Size { get; set; } = "";
}

public sealed class StoreVariant
{
    [Key, StringLength(80)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, StringLength(80)] public string ProductId { get; set; } = "";
    [StringLength(80)] public string Color { get; set; } = "";
    [StringLength(80)] public string Size { get; set; } = "";
    [Required, StringLength(80)] public string SKU { get; set; } = "";
    [Range(0, 100000)] public int Stock { get; set; }
    [Range(0, 10000000)] public decimal? Price { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class StoreCategory
{
    [Key, StringLength(80)] public string Id { get; set; } = "";
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [StringLength(2000)] public string Description { get; set; } = "";
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+)?$"), StringLength(500)] public string ImageUrl { get; set; } = "";
    [StringLength(80)] public string? ParentCategoryId { get; set; }
    public StoreCategory? ParentCategory { get; set; }
    public List<StoreCategory> Children { get; set; } = [];
    public List<StoreProduct> Products { get; set; } = [];
    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed class StoreCustomer
{
    [Key, StringLength(80)]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, StringLength(120)]
    public string Name { get; set; } = "";
    [Required, StringLength(30)]
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<StoreOrder> Orders { get; set; } = [];
}

public sealed class StoreCoupon
{
    [Key, StringLength(40)]
    public string Code { get; set; } = "";
    public string Type { get; set; } = "percent";
    public decimal Value { get; set; }
    public decimal MinimumOrder { get; set; }
    public decimal? MaximumDiscount { get; set; }
    public DateTime? StartsAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public int? UsageLimit { get; set; }
    public int UsedCount { get; set; }
    public bool Active { get; set; } = true;
}

public sealed class StatusUpdate
{
    public int Id { get; set; }
    [StringLength(80)] public string OrderId { get; set; } = "";
    [JsonIgnore] public StoreOrder? Order { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTime At { get; set; } = DateTime.UtcNow;
}

public sealed class StoreSetting
{
    [Key, StringLength(80)] public string Key { get; set; } = "";
    [StringLength(2000)] public string Value { get; set; } = "";
}

public sealed class AdminUser
{
    [Key, StringLength(80)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [Required, StringLength(120)] public string UserName { get; set; } = "";
    [Required, StringLength(512)] public string PasswordHash { get; set; } = "";
    [Required, StringLength(30)] public string Role { get; set; } = "Admin";
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class AdminAccountRequest
{
    [Required, StringLength(120, MinimumLength = 3)] public string UserName { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 12)] public string Password { get; set; } = "";
    [Required, RegularExpression("^Admin$")] public string Role { get; set; } = "Admin";
}

public sealed class AccountActiveRequest { public bool Active { get; set; } }

public sealed class ChangePasswordRequest
{
    [Required, StringLength(128, MinimumLength = 1)] public string CurrentPassword { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 12)] public string NewPassword { get; set; } = "";
}

public sealed class StoreData
{
    public List<StoreProduct> Products { get; set; } = [];
    public List<StoreCategory> Categories { get; set; } = [];
    [JsonIgnore] public List<StoreOrder> Orders { get; set; } = [];
    public List<StoreCustomer> Customers { get; set; } = [];
    public List<StoreCoupon> Coupons { get; set; } = [];
    public List<InventoryMovement> InventoryMovements { get; set; } = [];
    public Dictionary<string, string> Settings { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InventoryMovement
{
    [Key, StringLength(80)]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProductId { get; set; } = "";
    [StringLength(80)] public string? VariantId { get; set; }
    public string ProductName { get; set; } = "";
    public string Type { get; set; } = "Adjustment";
    public int QuantityChange { get; set; }
    public string Reason { get; set; } = "";
    public string AdminName { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class CreateOrderRequest
{
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [Required, Phone, StringLength(30)] public string Phone { get; set; } = "";
    [Required, StringLength(500)] public string Address { get; set; } = "";
    [StringLength(1000)] public string? Notes { get; set; }
    [StringLength(40)] public string? CouponCode { get; set; }
    [Required, MinLength(1), MaxLength(50)] public List<CreateOrderLine> Items { get; set; } = [];
}

public sealed class CreateOrderLine
{
    [Required] public string ProductId { get; set; } = "";
    [Range(1, 100)] public int Quantity { get; set; }
    [StringLength(60)] public string? Color { get; set; }
    [StringLength(60)] public string? Size { get; set; }
    [StringLength(80)] public string? VariantId { get; set; }
}

public sealed class StatusRequest { [Required] public string Status { get; set; } = ""; }

public sealed class StoreSettingsRequest
{
    [Required, StringLength(120)] public string StoreName { get; set; } = "KENZ";
    [Required, RegularExpression(@"^\d{8,15}$")] public string WhatsAppNumber { get; set; } = "201000000000";
    [Url, StringLength(300)] public string? InstagramUrl { get; set; }
    [EmailAddress, StringLength(200)] public string ContactEmail { get; set; } = "hello@kenz.eg";
    [Url, StringLength(300)] public string? FacebookUrl { get; set; }
    [Range(0, 10000)] public int LowStockThreshold { get; set; } = 5;
    [StringLength(1000)] public string DeliveryInfo { get; set; } = "";
    [StringLength(160)] public string HeroHeadline { get; set; } = "Little things.";
    [StringLength(160)] public string HeroAccent { get; set; } = "Lasting impressions.";
    [StringLength(500)] public string HeroDescription { get; set; } = "Considered accessories for the moments that make you, you.";
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+)?$"), StringLength(500)] public string HeroImageUrl { get; set; } = "";
    public bool ShowFeaturedSection { get; set; } = true;
    public bool ShowBestSellersSection { get; set; } = true;
    public bool ShowNewArrivalsSection { get; set; } = true;
    public bool ShowOffersSection { get; set; } = true;
    [StringLength(2000)] public string PrivacyPolicy { get; set; } = "";
    [StringLength(2000)] public string TermsAndConditions { get; set; } = "";
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+|/images/kenz-logo-(dark|light)\.png|/images/kenz-logo\.jpg)?$"), StringLength(500)] public string StoreLogoUrl { get; set; } = "";
    [RegularExpression(@"^(https://\S+|/uploads/[\w.\-]+|/images/kenz-logo-(dark|light)\.png|/images/kenz-logo\.jpg)?$"), StringLength(500)] public string FaviconUrl { get; set; } = "";
    [StringLength(500)] public string StoreDescription { get; set; } = "Objects of desire. Made for the everyday.";
}

public sealed class NewsletterRequest { [Required, EmailAddress, StringLength(200)] public string Email { get; set; } = ""; }

public sealed class NewsletterSubscriber
{
    [Key, EmailAddress, StringLength(200)] public string Email { get; set; } = "";
    public DateTime SubscribedAt { get; set; } = DateTime.UtcNow;
    public bool Active { get; set; } = true;
}
