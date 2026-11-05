using KENZ.Services;
using Microsoft.AspNetCore.Mvc;

namespace KENZ.Controllers;

public sealed class ProductController(StoreService store) : Controller
{
    [HttpGet("product/{id}")]
    public async Task<IActionResult> Details(string id)
    {
        var model=await store.GetProductDetails(id);
        if(model is null)return NotFound();
        ViewData["Title"]=$"{model.Product.Name} | {model.StoreSettings.StoreName}";
        ViewData["Description"]=string.IsNullOrWhiteSpace(model.Product.Description)?model.Product.Name:model.Product.Description;
        return View(model);
    }
}
