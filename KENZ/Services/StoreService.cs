using System.Data;
using Microsoft.Extensions.Caching.Memory;
using System.Text.Json;
using KENZ.Data;
using KENZ.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KENZ.Services;

public sealed class StoreService(StoreDbContext db, IWebHostEnvironment environment, IConfiguration configuration, IMemoryCache cache, ILogger<StoreService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string[] OrderStatuses = ["Pending", "Confirmed", "Preparing", "Shipped", "Delivered", "Cancelled"];
    private readonly string _defaultWhatsApp = configuration["Store:WhatsAppNumber"] ?? "201000000000";
    private readonly string _legacyFile = Path.Combine(environment.ContentRootPath, "App_Data", "store-data.json");
    private const string SettingsCacheKey = "store-settings";

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (await db.Database.CanConnectAsync(cancellationToken))
        {
            await db.Database.ExecuteSqlRawAsync("""
                IF OBJECT_ID(N'[Products]', N'U') IS NOT NULL
                   AND OBJECT_ID(N'[Orders]', N'U') IS NOT NULL
                   AND OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [__EFMigrationsHistory] (
                        [MigrationId] nvarchar(150) NOT NULL,
                        [ProductVersion] nvarchar(32) NOT NULL,
                        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId]));
                    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
                    VALUES (N'20261104200935_Baseline', N'10.0.14');
                END

                IF OBJECT_ID(N'[Products]', N'U') IS NOT NULL
                   AND COL_LENGTH(N'[Products]', N'ArOffsetX') IS NOT NULL
                   AND OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NOT NULL
                   AND NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261124221001_AddVirtualTryOn')
                BEGIN
                    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
                    VALUES (N'20261124221001_AddVirtualTryOn', N'10.0.14');
                END
                """, cancellationToken);
        }
        await db.Database.MigrateAsync(cancellationToken);
        if (!await db.AdminUsers.AnyAsync(cancellationToken))
        {
            var userName = configuration["Admin:Username"]?.Trim();
            var password = configuration["Admin:Password"];
            if (!string.IsNullOrWhiteSpace(userName) && !string.IsNullOrWhiteSpace(password))
            {
                if (password.Length < 12) throw new InvalidOperationException("Admin:Password must contain at least 12 characters when provisioning the initial admin account.");
                var admin = new AdminUser { UserName = userName, Role = "Admin", Active = true };
                admin.PasswordHash = new PasswordHasher<AdminUser>().HashPassword(admin, password);
                db.AdminUsers.Add(admin);
            }
        }
        if (!await db.Products.AnyAsync(cancellationToken))
        {
            var legacy = await ImportLegacyFile(cancellationToken);
            if (legacy is not null)
            {
                db.Products.AddRange(legacy.Products);
                if (!await db.Categories.AnyAsync(cancellationToken)) db.Categories.AddRange(legacy.Categories);
                db.Coupons.AddRange(legacy.Coupons);
                db.InventoryMovements.AddRange(legacy.InventoryMovements);
                await ImportLegacyCustomersAndOrders(legacy, cancellationToken);
                await UpsertSettings(legacy.Settings, cancellationToken);
            }
            if (!await db.Products.AnyAsync(cancellationToken)) db.Products.AddRange(SeedProducts());
        }
        if (!db.Categories.Local.Any() && !await db.Categories.AnyAsync(cancellationToken)) db.Categories.AddRange(SeedCategories());
        if (!await db.Coupons.AnyAsync(cancellationToken)) db.Coupons.Add(new StoreCoupon { Code = "WELCOME10", Value = 10, Type = "percent", MinimumOrder = 500, Active = true });
        var defaults = new Dictionary<string, string>
        {
            ["StoreName"] = "KENZ", ["WhatsAppNumber"] = _defaultWhatsApp,
            ["LowStockThreshold"] = "5", ["Currency"] = "EGP", ["DeliveryInfo"] = "",
            ["ContactEmail"] = "hello@kenz.eg", ["FacebookUrl"] = "",
            ["HeroHeadline"] = "Little things.", ["HeroAccent"] = "Lasting impressions.",
            ["HeroDescription"] = "Considered accessories for the moments that make you, you.", ["HeroImageUrl"] = ""
            , ["ShowFeaturedSection"] = "true", ["ShowBestSellersSection"] = "true", ["ShowNewArrivalsSection"] = "true", ["ShowOffersSection"] = "true",
            ["PrivacyPolicy"] = "", ["TermsAndConditions"] = "", ["StoreLogoUrl"] = "", ["FaviconUrl"] = "", ["StoreDescription"] = "Objects of desire. Made for the everyday."
        };
        foreach (var setting in defaults) if (!await db.Settings.AnyAsync(x => x.Key == setting.Key, cancellationToken)) db.Settings.Add(new StoreSetting { Key = setting.Key, Value = setting.Value });
        var existingVto = await db.Products.ToListAsync(cancellationToken);
        foreach (var p in existingVto)
        {
            if (string.IsNullOrWhiteSpace(p.TryOnType) || (p.Id == "pearl-drop" && p.TryOnType == "ring"))
            {
                var id = p.Id.ToLowerInvariant();
                var name = p.Name.ToLowerInvariant();
                if (id.Contains("watch") || name.Contains("watch")) p.TryOnType = "watch";
                else if (id.Contains("earring") || name.Contains("earring") || id.Contains("hoop") || name.Contains("hoop") || name.Contains("drop")) p.TryOnType = "earrings";
                else if (id.Contains("sunglass") || name.Contains("sunglass") || name.Contains("glasses")) p.TryOnType = "sunglasses";
                else if (id.Contains("necklace") || name.Contains("necklace") || name.Contains("chain") || name.Contains("pendant")) p.TryOnType = "necklace";
                else if (id.Contains("cuff") || id.Contains("bracelet") || name.Contains("cuff") || name.Contains("bracelet")) p.TryOnType = "bracelet";
                else if (id.Contains("ring") || name.Contains("ring") || name.Contains("signet")) p.TryOnType = "ring";
                if (p.ArScale <= 0) p.ArScale = 1.0f;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StoreProduct>> GetProducts(bool activeOnly = true)
    {
        IQueryable<StoreProduct> query = db.Products.AsNoTracking().Include(p => p.Variants).Include(p=>p.Images);
        if (activeOnly) query = query.Where(p => p.Active);
        var products = await query.OrderByDescending(p => p.Featured).ThenByDescending(p => p.CreatedAt).ToListAsync();
        var ids=products.Select(p=>p.Id).ToArray();
        var popularity=await db.OrderItems.AsNoTracking().Where(i=>ids.Contains(i.ProductId)&&db.Orders.Any(o=>o.Id==i.OrderId&&o.Status!="Cancelled"))
            .GroupBy(i=>i.ProductId).Select(g=>new { ProductId=g.Key, Quantity=g.Sum(i=>i.Quantity) }).ToDictionaryAsync(x=>x.ProductId,x=>x.Quantity);
        foreach(var product in products) product.Popularity=popularity.GetValueOrDefault(product.Id);
        return products;
    }

    public async Task<StoreData> GetAdminData()
    {
        var settings = await db.Settings.AsNoTracking().ToListAsync();
        return new StoreData
        {
            Products = await db.Products.AsNoTracking().Include(p => p.Variants).Include(p=>p.Images).OrderBy(p => p.Name).ToListAsync(),
            Categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(),
            // Load only the most recent 200 orders for the initial dashboard render; use /admin/orders for paginated search
            Orders = await db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.History).OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync(),
            Customers = await db.Customers.AsNoTracking().OrderBy(c => c.Name).ToListAsync(),
            Coupons = await db.Coupons.AsNoTracking().OrderBy(c => c.Code).ToListAsync(),
            InventoryMovements = await db.InventoryMovements.AsNoTracking().OrderByDescending(m => m.CreatedAt).Take(500).ToListAsync(),
            Settings = settings.ToDictionary(s => s.Key, s => s.Value, StringComparer.OrdinalIgnoreCase)
        };
    }

    public async Task<(List<StoreOrder> Orders, int Total)> SearchOrders(string? query, string? status, string? dateFrom, string? dateTo, int page, int pageSize = 50)
    {
        var q = db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.History).AsQueryable();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLowerInvariant();
            q = q.Where(o => o.Reference.ToLower().Contains(term) || o.CustomerName.ToLower().Contains(term) || o.Phone.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(o => o.Status == status);
        if (DateTime.TryParse(dateFrom, out var from)) q = q.Where(o => o.CreatedAt >= from);
        if (DateTime.TryParse(dateTo, out var to)) q = q.Where(o => o.CreatedAt < to.AddDays(1));
        var total = await q.CountAsync();
        var orders = await q.OrderByDescending(o => o.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return (orders, total);
    }

    public async Task<StoreProduct> SaveProduct(StoreProduct product, string adminName)
    {
        if (string.IsNullOrWhiteSpace(product.Id) || product.Id.Length > 80) product.Id = Guid.NewGuid().ToString("N");
        if(product.Images.Count>12) throw new InvalidOperationException("A product can have up to 12 additional images.");
        if(string.IsNullOrWhiteSpace(product.ImageUrl)&&product.Images.Count>0)product.ImageUrl=product.Images.OrderBy(i=>i.DisplayOrder).First().Url;
        var current = await db.Products.Include(p => p.Variants).Include(p=>p.Images).FirstOrDefaultAsync(p => p.Id == product.Id);
        if (current is null)
        {
            product.CreatedAt = DateTime.UtcNow;
            product.CategoryInfo = null;
            foreach(var image in product.Images){image.Id=0;image.ProductId=product.Id;}
            if (product.Variants.Count > 0)
            {
                foreach (var variant in product.Variants) { variant.Id = Guid.NewGuid().ToString("N"); variant.ProductId = product.Id; if (variant.Stock > 0) db.InventoryMovements.Add(Movement(product, "Initial variant stock", variant.Stock, $"SKU {variant.SKU}", adminName, variant.Id)); }
                product.Stock = product.Variants.Where(v => v.Active).Sum(v => v.Stock);
            }
            else if (product.Stock > 0) db.InventoryMovements.Add(Movement(product, "Initial stock", product.Stock, "Product created", adminName));
            db.Products.Add(product);
        }
        else
        {
            var incomingVariants = product.Variants ?? [];
            foreach(var old in current.Variants.Where(v=>!incomingVariants.Any(n=>n.SKU.Equals(v.SKU,StringComparison.OrdinalIgnoreCase))))
                if(await db.OrderItems.AnyAsync(i=>i.VariantId==old.Id&&db.Orders.Any(o=>o.Id==i.OrderId&&o.Status!="Cancelled"&&o.Status!="Delivered"))) throw new InvalidOperationException($"SKU {old.SKU} is attached to an active order; keep it and deactivate it instead.");
            var difference = product.Stock - current.Stock;
            if (incomingVariants.Count == 0 && current.Variants.Count == 0 && difference != 0) db.InventoryMovements.Add(Movement(product, "Adjustment", difference, "Manual inventory adjustment", adminName));
            current.Name = product.Name; current.Description = product.Description; current.Category = product.Category;
            current.Price = product.Price; current.DiscountPrice = product.DiscountPrice >= product.Price ? null : product.DiscountPrice;
            current.ImageUrl = product.ImageUrl; current.Colors = product.Colors; current.Sizes = product.Sizes;
            current.Active = product.Active; current.Featured = product.Featured; current.UpdatedAt = DateTime.UtcNow;
            current.Model3dUrl = product.Model3dUrl;
            current.TryOnType = product.TryOnType;
            current.ArScale = product.ArScale > 0 ? product.ArScale : 1.0f;
            current.ArOffsetX = product.ArOffsetX;
            current.ArOffsetY = product.ArOffsetY;
            current.ArOffsetZ = product.ArOffsetZ;
            current.ArRotationX = product.ArRotationX;
            current.ArRotationY = product.ArRotationY;
            current.ArRotationZ = product.ArRotationZ;
            var incomingImages=product.Images??[];
            foreach(var oldImage in current.Images.ToList())
            {
                var updated=incomingImages.FirstOrDefault(image=>image.Url.Equals(oldImage.Url,StringComparison.OrdinalIgnoreCase));
                if(updated is null)db.ProductImages.Remove(oldImage);
                else{oldImage.DisplayOrder=updated.DisplayOrder;incomingImages.Remove(updated);}
            }
            foreach(var image in incomingImages){image.Id=0;image.ProductId=current.Id;current.Images.Add(image);}
            if (incomingVariants.Count == 0 && current.Variants.Count > 0)
            {
                foreach (var old in current.Variants.ToList())
                {
                    if (old.Stock > 0) db.InventoryMovements.Add(Movement(current, "Variant removed", -old.Stock, $"SKU {old.SKU}", adminName, old.Id));
                    db.ProductVariants.Remove(old);
                }
                current.Stock=product.Stock;
            }
            else if (incomingVariants.Count > 0)
            {
                foreach (var old in current.Variants.ToList())
                {
                    var updated = incomingVariants.FirstOrDefault(v => v.SKU.Equals(old.SKU, StringComparison.OrdinalIgnoreCase));
                    if (updated is null) db.ProductVariants.Remove(old);
                    else
                    {
                        var delta = updated.Stock - old.Stock;
                        if (delta != 0) db.InventoryMovements.Add(Movement(current, "Variant adjustment", delta, $"SKU {old.SKU}", adminName, old.Id));
                        old.Color=updated.Color; old.Size=updated.Size; old.Stock=updated.Stock; old.Price=updated.Price; old.Active=updated.Active;
                        incomingVariants.Remove(updated);
                    }
                }
                foreach (var variant in incomingVariants)
                {
                    variant.Id=Guid.NewGuid().ToString("N"); variant.ProductId=current.Id;
                    if (variant.Stock>0) db.InventoryMovements.Add(Movement(current, "Variant added", variant.Stock, $"SKU {variant.SKU}", adminName, variant.Id));
                    current.Variants.Add(variant);
                }
                current.Stock = current.Variants.Where(v=>v.Active).Sum(v=>v.Stock);
            }
            else current.Stock = product.Stock;
            product = current;
        }
        if (product.DiscountPrice >= product.Price) product.DiscountPrice = null;
        await db.SaveChangesAsync();
        return product;
    }

    public async Task<ProductDetailsViewModel?> GetProductDetails(string id)
    {
        var product=await db.Products.AsNoTracking().Include(p=>p.Variants).Include(p=>p.Images).Include(p=>p.CategoryInfo).FirstOrDefaultAsync(p=>p.Id==id&&p.Active);
        if(product is null)return null;
        var related=await db.Products.AsNoTracking().Include(p=>p.Variants).Include(p=>p.Images).Where(p=>p.Active&&p.Category==product.Category&&p.Id!=id).OrderByDescending(p=>p.Featured).Take(4).ToListAsync();
        foreach(var item in related)item.Popularity=0;
        return new ProductDetailsViewModel{Product=product,RelatedProducts=related,StoreSettings=await GetSettings()};
    }

    public async Task<IReadOnlyList<StoreCategory>> GetCategories(bool activeOnly=true) => await db.Categories.AsNoTracking().Where(c=>!activeOnly||c.Active).OrderBy(c=>c.SortOrder).ThenBy(c=>c.Name).ToListAsync();

    public async Task<StoreCategory> SaveCategory(StoreCategory category)
    {
        category.Id=Slug(string.IsNullOrWhiteSpace(category.Id)?category.Name:category.Id);
        if(category.ParentCategoryId==category.Id) throw new InvalidOperationException("A category cannot be its own parent.");
        if(category.ParentCategoryId is not null && !await db.Categories.AnyAsync(c=>c.Id==category.ParentCategoryId)) throw new InvalidOperationException("Choose a valid parent category.");
        var current=await db.Categories.FirstOrDefaultAsync(c=>c.Id==category.Id);
        if(current is null) { category = new StoreCategory { Id=category.Id, Name=category.Name.Trim(), Description=category.Description, ImageUrl=category.ImageUrl, ParentCategoryId=category.ParentCategoryId, Active=category.Active, SortOrder=category.SortOrder }; db.Categories.Add(category); }
        else { current.Name=category.Name.Trim(); current.Description=category.Description; current.ImageUrl=category.ImageUrl; current.ParentCategoryId=category.ParentCategoryId; current.Active=category.Active; current.SortOrder=category.SortOrder; category=current; }
        await db.SaveChangesAsync(); return category;
    }

    public async Task<string?> DeleteCategory(string id)
    {
        var category=await db.Categories.FirstOrDefaultAsync(c=>c.Id==id); if(category is null)return "Category not found.";
        if(await db.Products.AnyAsync(p=>p.Category==id))return "Move this category's products first.";
        if(await db.Categories.AnyAsync(c=>c.ParentCategoryId==id))return "Delete or move child categories first.";
        if(id is "women" or "men")return "The main storefront categories cannot be deleted.";
        db.Categories.Remove(category);await db.SaveChangesAsync();return null;
    }

    public async Task<bool> DeleteProduct(string id)
    {
        var product = await db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return false;
        if(await db.OrderItems.AnyAsync(i=>i.ProductId==id&&db.Orders.Any(o=>o.Id==i.OrderId&&o.Status!="Cancelled"&&o.Status!="Delivered")))
        {
            product.Active=false;product.UpdatedAt=DateTime.UtcNow;await db.SaveChangesAsync();
            logger.LogInformation("Product {Id} deactivated (has active orders).", id);
            return true;
        }
        // Delete orphan local upload files
        var localImages = new[] { product.ImageUrl, product.Model3dUrl }.Concat(product.Images.Select(i => i.Url))
            .Where(u => !string.IsNullOrEmpty(u) && u.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)).ToList();
        db.Products.Remove(product);
        await db.SaveChangesAsync();
        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        foreach (var url in localImages)
        {
            try
            {
                var filePath = Path.Combine(webRoot, url.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(filePath)) File.Delete(filePath);
            }
            catch (Exception ex) { logger.LogWarning(ex, "Could not delete orphan image {Url}.", url); }
        }
        logger.LogInformation("Product {Id} deleted.", id);
        return true;
    }

    public async Task<(StoreOrder? Order, string? Error)> CreateOrder(CreateOrderRequest request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var order = new StoreOrder
        {
            Reference = $"KZ-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            CustomerName = request.Name.Trim(), Phone = NormalizePhone(request.Phone), Address = request.Address.Trim(),
            Notes = request.Notes?.Trim() ?? "", CreatedAt = DateTime.UtcNow, Status = "Pending"
        };
        foreach (var line in request.Items.GroupBy(x => new { x.ProductId, x.VariantId, Color = x.Color?.Trim() ?? "", Size = x.Size?.Trim() ?? "" }).Select(g => new CreateOrderLine { ProductId = g.Key.ProductId, VariantId = g.Key.VariantId, Color = g.Key.Color, Size = g.Key.Size, Quantity = g.Sum(x => x.Quantity) }))
        {
            var product = await db.Products.Include(p => p.Variants).FirstOrDefaultAsync(p => p.Id == line.ProductId && p.Active);
            if (product is null) return (null, "One of the selected products is no longer available.");
            StoreVariant? variant = null;
            if (product.Variants.Any(v=>v.Active))
            {
                variant = product.Variants.FirstOrDefault(v => v.Id == line.VariantId && v.Active);
                if (variant is null) return (null, $"Choose an available color/size for {product.Name}.");
                if (variant.Stock < line.Quantity) return (null, $"Only {variant.Stock} unit(s) of {product.Name} ({variant.Color} {variant.Size}) are currently available.");
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(line.VariantId)) return (null, $"The selected option for {product.Name} is unavailable.");
                if (product.Stock < line.Quantity) return (null, $"Only {product.Stock} unit(s) of {product.Name} are currently available.");
                if (!VariantAllowed(product.Colors, line.Color) || !VariantAllowed(product.Sizes, line.Size)) return (null, $"The selected option for {product.Name} is unavailable.");
            }
            var basePrice = variant?.Price ?? product.Price;
            var unitPrice = product.DiscountPrice is > 0 && product.DiscountPrice < basePrice ? product.DiscountPrice.Value : basePrice;
            order.Items.Add(new StoreOrderItem { OrderId = order.Id, ProductId = product.Id, VariantId=variant?.Id, ProductName = product.Name, UnitPrice = unitPrice, Quantity = line.Quantity, Total = unitPrice * line.Quantity, Color = variant?.Color ?? line.Color ?? "", Size = variant?.Size ?? line.Size ?? "" });
        }
        order.Subtotal = order.Items.Sum(i => i.Total);
        StoreCoupon? coupon = null;
        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Code == request.CouponCode.Trim().ToUpperInvariant() && c.Active);
            if (coupon is null || (coupon.StartsAt.HasValue && coupon.StartsAt > DateTime.UtcNow) || (coupon.ExpiresAt.HasValue && coupon.ExpiresAt < DateTime.UtcNow) || (coupon.UsageLimit.HasValue && coupon.UsedCount >= coupon.UsageLimit) || order.Subtotal < coupon.MinimumOrder)
                return (null, "This coupon is invalid or cannot be applied to this order.");
            order.Discount = coupon.Type.Equals("fixed", StringComparison.OrdinalIgnoreCase) ? coupon.Value : order.Subtotal * coupon.Value / 100m;
            if (coupon.MaximumDiscount.HasValue) order.Discount = Math.Min(order.Discount, coupon.MaximumDiscount.Value);
            order.Discount = Math.Clamp(order.Discount, 0, order.Subtotal);
            coupon.UsedCount++;
        }
        order.Total = order.Subtotal - order.Discount;
        var phone = order.Phone;
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Phone == phone);
        if (customer is null)
        {
            customer = new StoreCustomer { Name = order.CustomerName, Phone = phone, Address = order.Address };
            db.Customers.Add(customer);
        }
        else { customer.Name = order.CustomerName; customer.Address = order.Address; }
        order.CustomerId = customer.Id;
        order.History.Add(new StatusUpdate { OrderId = order.Id, Status = "Pending", At = order.CreatedAt });
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return (order, null);
    }

    public async Task<(bool Success, string? Error)> UpdateOrderStatus(string id, string status)
    {
        if (!OrderStatuses.Contains(status, StringComparer.OrdinalIgnoreCase)) return (false, "Unsupported order status.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var order = await db.Orders.Include(o => o.Items).Include(o => o.History).FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return (false, "Order not found.");
        status = OrderStatuses.First(s => s.Equals(status, StringComparison.OrdinalIgnoreCase));
        if (order.Status == status) return (true, null);
        var allowedNext = order.Status switch
        {
            "Pending" => new[] { "Confirmed", "Cancelled" },
            "Confirmed" => new[] { "Preparing", "Cancelled" },
            "Preparing" => new[] { "Shipped", "Cancelled" },
            "Shipped" => new[] { "Delivered", "Cancelled" },
            _ => Array.Empty<string>()
        };
        if (!allowedNext.Contains(status, StringComparer.OrdinalIgnoreCase)) return (false, $"An order cannot move from {order.Status} to {status}.");
        if (status == "Confirmed" && !order.StockDeducted)
        {
            var productQuantities = order.Items.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            var variantQuantities = order.Items.Where(i => i.VariantId is not null).GroupBy(i => i.VariantId!).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            var products = await db.Products.Include(p=>p.Variants).Where(p => productQuantities.Keys.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            var variants = variantQuantities.Count == 0 ? new Dictionary<string, StoreVariant>() : await db.ProductVariants.Where(v => variantQuantities.Keys.Contains(v.Id)).ToDictionaryAsync(v => v.Id);
            foreach (var (productId, quantity) in productQuantities)
            {
                if (!products.TryGetValue(productId, out var product) || product.Stock < quantity) return (false, $"Not enough stock for {order.Items.First(i => i.ProductId == productId).ProductName}; restock before confirming.");
                if (product.Variants.Any(v=>v.Active) && order.Items.Any(i=>i.ProductId==productId && i.VariantId is null)) return (false, $"This order needs a color/size selection for {product.Name} before it can be confirmed.");
            }
            foreach (var (variantId, quantity) in variantQuantities)
            {
                if (!variants.TryGetValue(variantId, out var variant) || !variant.Active || variant.Stock < quantity) return (false, "One of the selected variants no longer has enough stock.");
            }
            foreach (var group in order.Items.GroupBy(i => new { i.ProductId, i.VariantId }))
            {
                var product = products[group.Key.ProductId]; var quantity=group.Sum(i=>i.Quantity); product.Stock -= quantity;
                if (group.Key.VariantId is not null) variants[group.Key.VariantId].Stock -= quantity;
                db.InventoryMovements.Add(Movement(product, "Order confirmed", -quantity, order.Reference, variantId:group.Key.VariantId));
            }
            order.StockDeducted = true;
        }
        if (status == "Cancelled" && order.StockDeducted)
        {
            foreach (var item in order.Items.GroupBy(i => new { i.ProductId, i.VariantId }).Select(g => new { g.Key.ProductId, g.Key.VariantId, Quantity = g.Sum(i => i.Quantity) }))
            {
                var product = await db.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId);
                if (product is not null)
                {
                    if (item.VariantId is not null)
                    {
                        var variant=await db.ProductVariants.FirstOrDefaultAsync(v=>v.Id==item.VariantId);
                        if(variant is not null){variant.Stock+=item.Quantity;if(variant.Active)product.Stock+=item.Quantity;}
                    }
                    else product.Stock += item.Quantity;
                    db.InventoryMovements.Add(Movement(product, "Order cancelled", item.Quantity, order.Reference, variantId:item.VariantId));
                }
            }
            order.StockDeducted = false;
        }
        order.Status = status; order.History.Add(new StatusUpdate { OrderId = order.Id, Status = status, At = DateTime.UtcNow });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return (true, null);
    }

    public async Task<bool> SaveSettings(StoreSettingsRequest request)
    {
        await UpsertSettings(new Dictionary<string, string>
        {
            ["StoreName"] = request.StoreName.Trim(), ["WhatsAppNumber"] = request.WhatsAppNumber,
            ["InstagramUrl"] = request.InstagramUrl ?? "", ["LowStockThreshold"] = request.LowStockThreshold.ToString(), ["DeliveryInfo"] = request.DeliveryInfo ?? "",
            ["ContactEmail"] = request.ContactEmail, ["FacebookUrl"] = request.FacebookUrl ?? "",
            ["HeroHeadline"] = request.HeroHeadline, ["HeroAccent"] = request.HeroAccent, ["HeroDescription"] = request.HeroDescription, ["HeroImageUrl"] = request.HeroImageUrl,
            ["ShowFeaturedSection"] = request.ShowFeaturedSection.ToString(), ["ShowBestSellersSection"] = request.ShowBestSellersSection.ToString(), ["ShowNewArrivalsSection"] = request.ShowNewArrivalsSection.ToString(), ["ShowOffersSection"] = request.ShowOffersSection.ToString(),
            ["PrivacyPolicy"] = request.PrivacyPolicy ?? "", ["TermsAndConditions"] = request.TermsAndConditions ?? "",
            ["StoreLogoUrl"] = request.StoreLogoUrl ?? "", ["FaviconUrl"] = request.FaviconUrl ?? "", ["StoreDescription"] = request.StoreDescription ?? ""
        });
        await db.SaveChangesAsync();
        cache.Remove(SettingsCacheKey);
        return true;
    }

    public async Task<StoreCoupon> SaveCoupon(StoreCoupon coupon)
    {
        coupon.Code = coupon.Code.Trim().ToUpperInvariant();
        var current = await db.Coupons.FirstOrDefaultAsync(c => c.Code == coupon.Code);
        if (current is null) db.Coupons.Add(coupon);
        else { coupon.UsedCount = current.UsedCount; db.Entry(current).CurrentValues.SetValues(coupon); }
        await db.SaveChangesAsync();
        return coupon;
    }

    public async Task<bool> DeleteCoupon(string code)
    {
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Code == code.ToUpperInvariant());
        if (coupon is null) return false;
        db.Coupons.Remove(coupon); await db.SaveChangesAsync(); return true;
    }

    public async Task<StoreSettingsRequest> GetSettings()
    {
        if (cache.TryGetValue(SettingsCacheKey, out StoreSettingsRequest? cached) && cached is not null)
            return cached;
        var settings = await db.Settings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value);
        var result = BuildSettingsRequest(settings);
        cache.Set(SettingsCacheKey, result, TimeSpan.FromMinutes(10));
        return result;
    }

    private StoreSettingsRequest BuildSettingsRequest(Dictionary<string, string> settings)
    {
        return new StoreSettingsRequest
        {
            StoreName = settings.GetValueOrDefault("StoreName", "KENZ"), WhatsAppNumber = settings.GetValueOrDefault("WhatsAppNumber", _defaultWhatsApp),
            InstagramUrl = settings.GetValueOrDefault("InstagramUrl"), LowStockThreshold = int.TryParse(settings.GetValueOrDefault("LowStockThreshold"), out var n) ? n : 5,
            ContactEmail=settings.GetValueOrDefault("ContactEmail","hello@kenz.eg"),FacebookUrl=settings.GetValueOrDefault("FacebookUrl"),
            DeliveryInfo = settings.GetValueOrDefault("DeliveryInfo", ""), HeroHeadline=settings.GetValueOrDefault("HeroHeadline","Little things."),
            HeroAccent=settings.GetValueOrDefault("HeroAccent","Lasting impressions."), HeroDescription=settings.GetValueOrDefault("HeroDescription","Considered accessories for the moments that make you, you."), HeroImageUrl=settings.GetValueOrDefault("HeroImageUrl",""),
            ShowFeaturedSection = bool.TryParse(settings.GetValueOrDefault("ShowFeaturedSection"), out var featured) ? featured : true,
            ShowBestSellersSection = bool.TryParse(settings.GetValueOrDefault("ShowBestSellersSection"), out var best) ? best : true,
            ShowNewArrivalsSection = bool.TryParse(settings.GetValueOrDefault("ShowNewArrivalsSection"), out var arrivals) ? arrivals : true,
            ShowOffersSection = bool.TryParse(settings.GetValueOrDefault("ShowOffersSection"), out var offers) ? offers : true,
            PrivacyPolicy = settings.GetValueOrDefault("PrivacyPolicy", ""), TermsAndConditions = settings.GetValueOrDefault("TermsAndConditions", ""),
            StoreLogoUrl = settings.GetValueOrDefault("StoreLogoUrl", ""), FaviconUrl = settings.GetValueOrDefault("FaviconUrl", ""), StoreDescription = settings.GetValueOrDefault("StoreDescription", "Objects of desire. Made for the everyday.")
        };
    }

    public async Task<object> SubscribeNewsletter(string email)
    {
        email = email.Trim().ToLowerInvariant();
        var existing = await db.NewsletterSubscribers.FirstOrDefaultAsync(s => s.Email == email);
        if (existing is not null)
        {
            if (!existing.Active) { existing.Active = true; await db.SaveChangesAsync(); }
            return new { message = "You are already subscribed. Thank you!" };
        }
        db.NewsletterSubscribers.Add(new NewsletterSubscriber { Email = email });
        await db.SaveChangesAsync();
        logger.LogInformation("Newsletter subscription: {Email}", email);
        return new { message = "You're in! Expect good things." };
    }

    private async Task UpsertSettings(Dictionary<string, string> values, CancellationToken cancellationToken = default)
    {
        foreach (var (key, value) in values)
        {
            var current = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
            if (current is null) db.Settings.Add(new StoreSetting { Key = key, Value = value }); else current.Value = value;
        }
    }

    private async Task<StoreData?> ImportLegacyFile(CancellationToken cancellationToken)
    {
        if (!File.Exists(_legacyFile)) return null;
        await using var stream = File.OpenRead(_legacyFile);
        var data = await JsonSerializer.DeserializeAsync<StoreData>(stream, JsonOptions, cancellationToken);
        return data;
    }

    private async Task ImportLegacyCustomersAndOrders(StoreData data, CancellationToken cancellationToken)
    {
        var customers = data.Customers.GroupBy(c => NormalizePhone(c.Phone), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var order in data.Orders)
        {
            var phone = NormalizePhone(order.Phone);
            if (!customers.TryGetValue(phone, out var customer))
            {
                customer = new StoreCustomer { Name = order.CustomerName, Phone = phone, Address = order.Address };
                customers[phone] = customer;
            }
            order.Phone = phone; order.Customer = customer; order.CustomerId = customer.Id;
            foreach (var item in order.Items) { item.Id = 0; item.OrderId = order.Id; }
            foreach (var history in order.History) { history.Id = 0; history.OrderId = order.Id; }
        }
        db.Customers.AddRange(customers.Values);
        db.Orders.AddRange(data.Orders);
        await db.SaveChangesAsync(cancellationToken);
        if (File.Exists(_legacyFile)) File.Move(_legacyFile, _legacyFile + ".migrated", true);
    }

    private static InventoryMovement Movement(StoreProduct p, string type, int quantity, string reason, string admin = "", string? variantId = null) => new() { ProductId = p.Id, VariantId=variantId, ProductName = p.Name, Type = type, QuantityChange = quantity, Reason = reason, AdminName = admin, CreatedAt = DateTime.UtcNow };
    private static bool VariantAllowed(List<string>? options, string? value) => string.IsNullOrWhiteSpace(value) || options is null || options.Count == 0 || options.Contains(value, StringComparer.OrdinalIgnoreCase);
    private static string NormalizePhone(string phone) => new(phone.Where(char.IsDigit).ToArray());
    private static string Slug(string value) => string.Join('-',value.Trim().ToLowerInvariant().Split([' ','_','/'],StringSplitOptions.RemoveEmptyEntries));

    private static List<StoreCategory> SeedCategories() =>
    [
        new() { Id = "women", Name = "Women", Active = true, SortOrder = 0 },
        new() { Id = "men", Name = "Men", Active = true, SortOrder = 1 }
    ];

    private static List<StoreProduct> SeedProducts() =>
    [
        new(){Id="sol-necklace",Name="Sol Chain Necklace",Description="A golden layer for every day.",Category="women",Price=1550,DiscountPrice=1250,Stock=12,Featured=true,TryOnType="necklace",ImageUrl="https://images.unsplash.com/photo-1611652022419-a9419f74343d?auto=format&fit=crop&w=800&q=82"},
        new(){Id="forma-cuff",Name="Forma Cuff",Description="Sculptural brushed steel, made to wear on repeat.",Category="men",Price=980,Stock=9,TryOnType="bracelet",ImageUrl="https://images.unsplash.com/photo-1611591437281-460bfbe1220a?auto=format&fit=crop&w=800&q=82"},
        new(){Id="luna-hoops",Name="Luna Mini Hoops",Description="A polished little classic.",Category="women",Price=950,DiscountPrice=790,Stock=15,TryOnType="earrings",ImageUrl="https://images.unsplash.com/photo-1630019852942-f89202989a59?auto=format&fit=crop&w=800&q=82"},
        new(){Id="atlas-watch",Name="Atlas Watch",Description="A considered timepiece for every day.",Category="men",Price=2450,Stock=5,TryOnType="watch",ImageUrl="https://images.unsplash.com/photo-1523170335258-f5ed11844a49?auto=format&fit=crop&w=800&q=82"},
        new(){Id="pearl-drop",Name="Pearl Drop Earrings",Description="Freshwater pearls with an easy, modern shape.",Category="women",Price=1350,Stock=7,TryOnType="earrings",ImageUrl="https://images.unsplash.com/photo-1535632066927-ab7c9ab60908?auto=format&fit=crop&w=800&q=82"},
        new(){Id="everyday-ring",Name="Everyday Signet",Description="A clean sterling silver signet.",Category="men",Price=1100,Stock=8,TryOnType="ring",ImageUrl="https://images.unsplash.com/photo-1605100804763-247f67b3557e?auto=format&fit=crop&w=800&q=82"},
        new(){Id="mira-bracelet",Name="Mira Bracelet",Description="A delicate gold plated bracelet.",Category="women",Price=890,Stock=10,TryOnType="bracelet",ImageUrl="https://images.unsplash.com/photo-1617038220319-276d3cfab638?auto=format&fit=crop&w=800&q=82"},
        new(){Id="coast-sunglasses",Name="Coast Sunglasses",Description="Polarized acetate for the weekender.",Category="men",Price=2100,DiscountPrice=1750,Stock=6,TryOnType="sunglasses",ImageUrl="https://images.unsplash.com/photo-1511499767150-a48a237f0083?auto=format&fit=crop&w=800&q=82"}
    ];
}
