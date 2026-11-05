using KENZ.Models;
using KENZ.Services;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace KENZ.Controllers
{
    public sealed class HomeController(StoreService store) : Controller
    {
        public async Task<IActionResult> Index()
        {
            ViewBag.StoreSettings = await store.GetSettings();
            return View();
        }

        public async Task<IActionResult> Privacy()
        {
            var settings = await store.GetSettings();
            ViewBag.PageTitle = "Privacy Policy";
            ViewBag.PageContent = string.IsNullOrWhiteSpace(settings.PrivacyPolicy) ? "Our privacy policy will be published here soon. For questions, contact us using the details below." : settings.PrivacyPolicy;
            return View("Content");
        }

        public async Task<IActionResult> Terms()
        {
            var settings = await store.GetSettings();
            ViewBag.PageTitle = "Terms & Conditions";
            ViewBag.PageContent = string.IsNullOrWhiteSpace(settings.TermsAndConditions) ? "Our terms and conditions will be published here soon." : settings.TermsAndConditions;
            return View("Content");
        }

        public async Task<IActionResult> Delivery()
        {
            var settings = await store.GetSettings();
            ViewBag.PageTitle = "Delivery Information";
            ViewBag.PageContent = string.IsNullOrWhiteSpace(settings.DeliveryInfo) ? "Please contact us on WhatsApp for delivery information." : settings.DeliveryInfo;
            return View("Content");
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
