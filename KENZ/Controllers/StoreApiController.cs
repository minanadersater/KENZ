using KENZ.Models;
using KENZ.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KENZ.Controllers;

[ApiController]
[Route("api")]
public sealed class StoreApiController(StoreService store) : ControllerBase
{
    [HttpGet("products")]
    public async Task<IActionResult> Products() => Ok(await store.GetProducts());

    [HttpGet("categories")]
    public async Task<IActionResult> Categories() => Ok(await store.GetCategories());

    [HttpPost("newsletter")]
    public async Task<IActionResult> Subscribe([FromBody] NewsletterRequest request)
    {
        if (string.IsNullOrWhiteSpace(request?.Email)) return BadRequest(new { error = "Enter a valid email address." });
        return Ok(await store.SubscribeNewsletter(request.Email));
    }

    [HttpPost("orders")]
    [EnableRateLimiting("orders")]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        var (order, error) = await store.CreateOrder(request);
        if (error is not null) return Conflict(new { error });
        var settings = await store.GetSettings();
        var items = string.Join("\n", order!.Items.Select(item =>
            $"• {item.ProductName}\n  Qty: {item.Quantity} | Color: {(item.Color.Length == 0 ? "—" : item.Color)} | Size: {(item.Size.Length == 0 ? "—" : item.Size)} | Unit: EGP {item.UnitPrice:N0} | Total: EGP {item.Total:N0}"));
        var message = $"Hello {settings.StoreName},\n\nI would like to place the following order:\nOrder Reference: {order.Reference}\n\nCustomer Information:\nName: {order.CustomerName}\nPhone: {order.Phone}\nAddress: {order.Address}\n\nOrder Details:\n{items}\n\nSubtotal: EGP {order.Subtotal:N0}\nDiscount: EGP {order.Discount:N0}\nFinal Total: EGP {order.Total:N0}\nAdditional Notes: {(order.Notes.Length == 0 ? "None" : order.Notes)}\n\nPlease confirm my order.";
        return Created($"/api/orders/{order.Reference}", new { order.Reference, order.Subtotal, order.Discount, order.Total, order.Status, WhatsAppNumber = settings.WhatsAppNumber, Message = message });
    }
}
