using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace YemekDestek.Web.Controllers;

[AllowAnonymous]
public class LegalController : Controller
{
    public IActionResult Kvkk() => View();

    public IActionResult Privacy() => View();
}
