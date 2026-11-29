using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Controllers;

[AllowAnonymous]
[Route("kurum-basvurusu")]
public class InstitutionRequestsController(InstitutionRequestService requests) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View(new InstitutionRequestViewModel());
    [HttpPost("")]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Index(InstitutionRequestViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var result = await requests.SubmitAsync(model);
        if (!result.Succeeded) { ModelState.AddModelError(string.Empty, result.Error!); return View(model); }
        return RedirectToAction(nameof(Received));
    }
    [HttpGet("alindi")]
    public IActionResult Received() => View();
}
