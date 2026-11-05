using System.Xml.Linq;
using KENZ.Services;
using Microsoft.AspNetCore.Mvc;

namespace KENZ.Controllers;

[ApiController]
public sealed class SeoController(StoreService store) : ControllerBase
{
    [HttpGet("sitemap.xml")]
    [Produces("application/xml")]
    public async Task<IActionResult> Sitemap()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var products = await store.GetProducts();
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var document = new XDocument(new XElement(ns + "urlset",
            new XElement(ns + "url", new XElement(ns + "loc", baseUrl + "/")),
            products.Select(p => new XElement(ns + "url",
                new XElement(ns + "loc", $"{baseUrl}/product/{Uri.EscapeDataString(p.Id)}"),
                new XElement(ns + "lastmod", p.UpdatedAt.ToString("yyyy-MM-dd"))))));
        return Content(document.ToString(), "application/xml; charset=utf-8");
    }

    [HttpGet("robots.txt")]
    [Produces("text/plain")]
    public IActionResult Robots() => Content("User-agent: *\nAllow: /\nDisallow: /admin\nDisallow: /api\nSitemap: " +
        $"{Request.Scheme}://{Request.Host}/sitemap.xml\n", "text/plain; charset=utf-8");
}
