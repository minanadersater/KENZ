# KENZ storefront

This ASP.NET Core MVC project now includes a responsive customer storefront, persistent browser cart, server-validated guest orders, WhatsApp handoff, and a password-protected store admin page backed by SQL Server.

## Run locally

From the solution folder, configure the admin credentials and the store WhatsApp number, then start the app:

```powershell
$env:Admin__Username = "store-admin"
$env:Admin__Password = "choose-a-long-unique-secret"
$env:Store__WhatsAppNumber = "2010XXXXXXXX"
dotnet run --project .\KENZ\KENZ.csproj
```

Open `/admin/login` to sign in. Keep the credentials in environment variables or a managed secret store; do not commit them to configuration files. The app requires HTTPS for the admin session cookie. The default connection string in `appsettings.json` uses SQL Server LocalDB. For SQL Server Express, Developer, or a hosted SQL Server, override `ConnectionStrings__Kenz` with that server's connection string.

## Included

- Catalog seeded with example accessories; create, edit, deactivate, and remove products in the admin dashboard. Product detail pages show a multi-image gallery, variant choices, and related pieces.
- Manage main and subcategories, homepage hero copy/image, store contact details, and low-stock threshold.
- Variant options have their own SKU, color, size, price override, active flag, and stock; the storefront filters by category, availability, and price and sorts by newest, popularity, or price.
- Product images can be uploaded as JPG, PNG, or WebP files up to 5 MB.
- Product pages include canonical URLs, Open Graph sharing tags, and Schema.org Product/Offer data. `/sitemap.xml` lists the storefront and active products; `/robots.txt` points crawlers to the sitemap and excludes admin/API routes.
- Guest checkout recalculates prices, coupon discounts, and stock on the server, saves an order and customer record, then prepares the WhatsApp message.
- Orders move through Pending, Confirmed, Preparing, Shipped, Delivered, and Cancelled. Stock is deducted on confirmation and restored on cancellation. Stock movements are recorded.
- Admin order search/status history, customer list, coupon create/edit/activate/deactivate/delete, and store settings.
- Login and order rate limits, role-protected admin endpoints, fixed-time credential comparison, and image signature validation.

## SQL Server schema and data

On first start, EF Core applies the checked-in migrations to the `KENZ` database, then seeds the sample catalog and settings. The schema contains Categories, Products, ProductImages, ProductVariants, Orders, OrderItems, Customers, Coupons, OrderStatusHistory, InventoryMovements, and StoreSettings. Products can track stock by color/size SKU; order item rows keep product, variant, and price snapshots. Stock confirmation and cancellation run in SQL transactions. An existing `App_Data/store-data.json` is imported on first initialization and renamed to `.migrated` after a successful import.

For production, configure a managed SQL Server connection, database backups, credential storage, monitoring, and a deployment-specific upload store. Add schema changes through EF Core migrations. The example products, contact email, and social links also need the store owner's real content.

Category CRUD, variant SKU/stock, coupon date windows, and hero copy/image controls are available in the admin UI. The homepage currently uses a single hero and a unified catalog; separate best-seller/new-arrival/offer section controls, banner collections, delivery/policy page editing, and a sales analytics view remain future work. Production deployment still needs the real store content, secure secrets, managed SQL Server, backups, and a persistent upload location.

Homepage management includes editable hero copy/image and toggles for featured products, best sellers, new arrivals, and sale offers. Featured products are selected in product editing; other section membership is derived from order popularity, creation date, and sale price.


Store settings can publish delivery information, a privacy policy, and terms and conditions. These appear on customer-facing information pages and are editable from the admin dashboard.


The AdminUsers migration creates the SQL Server administrator account table. On first initialization, Admin__Username and Admin__Password seed one administrator account using ASP.NET Core's password hasher. Additional administrator accounts can be created and disabled from Store Settings; disabling an account invalidates its existing login cookie on the next request. Set both environment variables before first launch to provision the initial account.


Store settings also support a store description, uploaded logo, and favicon. Logo/favicon images use the secure image upload endpoint and are stored with the existing uploads.

