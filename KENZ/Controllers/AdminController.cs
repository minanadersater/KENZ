using System.Security.Claims;
using KENZ.Data;
using KENZ.Models;
using KENZ.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace KENZ.Controllers;

public sealed class AdminController(StoreService store, StoreDbContext db, IWebHostEnvironment environment, ILogger<AdminController> logger) : Controller
{
    [AllowAnonymous, HttpGet("admin/login")]
    public IActionResult Login() => User.Identity?.IsAuthenticated == true ? RedirectToAction(nameof(Index)) : View();

    [AllowAnonymous, HttpPost("admin/login")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    public async Task<IActionResult> Login(string username, string password)
    {
        var account = await db.AdminUsers.AsNoTracking().FirstOrDefaultAsync(a => a.UserName == username.Trim() && a.Active);
        var verification = account is null ? PasswordVerificationResult.Failed : new PasswordHasher<AdminUser>().VerifyHashedPassword(account, account.PasswordHash, password ?? "");
        if (account is not null && verification != PasswordVerificationResult.Failed)
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, account.UserName), new Claim(ClaimTypes.Role, account.Role), new Claim(ClaimTypes.NameIdentifier, account.Id)], CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8) });
            return RedirectToAction(nameof(Index));
        }
        logger.LogWarning("Failed login attempt for username {Username} from {IP}.", username?.Trim(), HttpContext.Connection.RemoteIpAddress);
        ViewBag.Error = "بيانات الدخول غير صحيحة أو الحساب غير مفعل.";
        return View();
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/logout")]
    public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); return RedirectToAction(nameof(Login)); }

    [Authorize(Roles = "Admin"), HttpGet("admin")]
    public async Task<IActionResult> Index() { ViewBag.Data = await store.GetAdminData(); ViewBag.Settings = await store.GetSettings(); return View(); }

    [Authorize(Roles = "Admin"), HttpGet("admin/data")]
    public async Task<IActionResult> Data() => Ok(await store.GetAdminData());

    [Authorize(Roles = "Admin"), HttpPost("admin/products")]
    public async Task<IActionResult> SaveProduct([FromBody] StoreProduct product)
    {
        if (!TryValidateModel(product)) return ValidationProblem(ModelState);
        if (product.Variants.GroupBy(v => v.SKU.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => string.IsNullOrWhiteSpace(g.Key) || g.Count() > 1)) return BadRequest(new { error = "Variant SKUs must be filled in and unique." });
        try { return Ok(await store.SaveProduct(product, User.Identity?.Name ?? "Admin")); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [Authorize(Roles = "Admin"), HttpDelete("admin/products/{id}")]
    public async Task<IActionResult> DeleteProduct(string id) => await store.DeleteProduct(id) ? NoContent() : NotFound();

    [Authorize(Roles = "Admin"), HttpPost("admin/categories")]
    public async Task<IActionResult> SaveCategory([FromBody] StoreCategory category)
    {
        if (!TryValidateModel(category)) return ValidationProblem(ModelState);
        try { return Ok(await store.SaveCategory(category)); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [Authorize(Roles = "Admin"), HttpDelete("admin/categories/{id}")]
    public async Task<IActionResult> DeleteCategory(string id)
    {
        var error=await store.DeleteCategory(id); return error is null ? NoContent() : BadRequest(new { error });
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/upload"), RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(IFormFile image)
    {
        if (image is null || image.Length is 0 or > 5 * 1024 * 1024) return BadRequest(new { error = "Choose an image smaller than 5 MB." });
        var buffer = new byte[12];
        await using (var input = image.OpenReadStream()) await input.ReadExactlyAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, image.Length)));
        string extension;
        if (buffer[0] == 0xFF && buffer[1] == 0xD8 && buffer[2] == 0xFF) extension = ".jpg";
        else if (buffer.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) extension = ".png";
        else if (System.Text.Encoding.ASCII.GetString(buffer, 0, 4) == "RIFF" && System.Text.Encoding.ASCII.GetString(buffer, 8, 4) == "WEBP") extension = ".webp";
        else return BadRequest(new { error = "Upload a valid JPG, PNG, or WebP image." });
        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var directory = Path.Combine(webRoot, "uploads"); Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}"; var path = Path.Combine(directory, fileName);
        await using (var output = System.IO.File.Create(path)) await image.CopyToAsync(output);
return Ok(new { url = $"/uploads/{fileName}" });
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/upload-model"), RequestSizeLimit(35 * 1024 * 1024)]
    public async Task<IActionResult> UploadModel(IFormFile modelFile)
    {
        if (modelFile is null || modelFile.Length is 0 or > 30 * 1024 * 1024)
            return BadRequest(new { error = "Choose a 3D model smaller than 30 MB." });

        var buffer = new byte[12];
        await using (var input = modelFile.OpenReadStream())
            await input.ReadExactlyAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, modelFile.Length)));

        string extension = ".glb";
        // GLB magic number is 0x46546C67 ("glTF" in ASCII)
        if (buffer[0] == 0x67 && buffer[1] == 0x6C && buffer[2] == 0x54 && buffer[3] == 0x46)
        {
            extension = ".glb";
        }
        else if (modelFile.FileName.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase) || modelFile.FileName.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            extension = Path.GetExtension(modelFile.FileName).ToLowerInvariant();
        }
        else
        {
            return BadRequest(new { error = "Upload a valid GLB or GLTF 3D model." });
        }

        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var directory = Path.Combine(webRoot, "uploads", "models");
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(directory, fileName);
        await using (var output = System.IO.File.Create(path))
            await modelFile.CopyToAsync(output);

        return Ok(new { url = $"/uploads/models/{fileName}" });
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/orders/{id}/status")]
    public async Task<IActionResult> SetOrderStatus(string id, [FromBody] StatusRequest request)
    {
        var result = await store.UpdateOrderStatus(id, request.Status);
        return result.Success ? Ok() : BadRequest(new { error = result.Error });
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/settings")]
    public async Task<IActionResult> SaveSettings([FromBody] StoreSettingsRequest request)
    {
        if (!TryValidateModel(request)) return ValidationProblem(ModelState);
        await store.SaveSettings(request); return Ok(await store.GetSettings());
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/coupons")]
    public async Task<IActionResult> SaveCoupon([FromBody] StoreCoupon coupon)
    {
        if (string.IsNullOrWhiteSpace(coupon.Code) || coupon.Value <= 0 || (coupon.Type != "percent" && coupon.Type != "fixed")) return BadRequest(new { error = "Enter a valid code, type, and value." });
        return Ok(await store.SaveCoupon(coupon));
    }

    [Authorize(Roles = "Admin"), HttpDelete("admin/coupons/{code}")]
    public async Task<IActionResult> DeleteCoupon(string code) => await store.DeleteCoupon(code) ? NoContent() : NotFound();

    [Authorize(Roles = "Admin"), HttpGet("admin/newsletter")]
    public async Task<IActionResult> NewsletterSubscribers() => Ok(await db.NewsletterSubscribers.AsNoTracking().OrderByDescending(s => s.SubscribedAt).ToListAsync());

    [Authorize(Roles = "Admin"), HttpGet("admin/accounts")]
    public async Task<IActionResult> Accounts() => Ok(await db.AdminUsers.AsNoTracking().OrderBy(a => a.UserName).Select(a => new { a.Id, a.UserName, a.Role, a.Active, a.CreatedAt }).ToListAsync());

    [Authorize(Roles = "Admin"), HttpPost("admin/accounts")]
    public async Task<IActionResult> CreateAccount([FromBody] AdminAccountRequest request)
    {
        if (!TryValidateModel(request)) return ValidationProblem(ModelState);
        var userName = request.UserName.Trim();
        if (await db.AdminUsers.AnyAsync(a => a.UserName == userName)) return Conflict(new { error = "That username is already in use." });
        var account = new AdminUser { UserName = userName, Role = request.Role };
        account.PasswordHash = new PasswordHasher<AdminUser>().HashPassword(account, request.Password);
        db.AdminUsers.Add(account);
        await db.SaveChangesAsync();
        return Ok(new { account.Id, account.UserName, account.Role, account.Active, account.CreatedAt });
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/accounts/{id}/active")]
    public async Task<IActionResult> SetAccountActive(string id, [FromBody] AccountActiveRequest request)
    {
        var account = await db.AdminUsers.FirstOrDefaultAsync(a => a.Id == id);
        if (account is null) return NotFound();
        if (account.Id == User.FindFirstValue(ClaimTypes.NameIdentifier) && !request.Active) return BadRequest(new { error = "You cannot disable the account you are currently using." });
        account.Active = request.Active;
        await db.SaveChangesAsync();
        return Ok();
    }

    [Authorize(Roles = "Admin"), HttpPost("admin/account/password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        if (!TryValidateModel(request)) return ValidationProblem(ModelState);
        var accountId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var account = await db.AdminUsers.FirstOrDefaultAsync(a => a.Id == accountId && a.Active);
        if (account is null) return Unauthorized();
        var hasher = new PasswordHasher<AdminUser>();
        if (hasher.VerifyHashedPassword(account, account.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return BadRequest(new { error = "Current password is incorrect." });
        account.PasswordHash = hasher.HashPassword(account, request.NewPassword);
        await db.SaveChangesAsync();
        return Ok(new { message = "Password updated." });
    }
}
