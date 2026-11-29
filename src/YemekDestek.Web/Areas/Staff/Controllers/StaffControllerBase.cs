using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using YemekDestek.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;

namespace YemekDestek.Web.Areas.Staff.Controllers;

/// <summary>Every staff action runs against the institution in the staff member's cookie; nothing takes it from the request.</summary>
[Area("Staff")]
[Authorize(Roles = Roles.Staff)]
public abstract class StaffControllerBase : Controller
{
    protected int InstitutionId { get; private set; }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (User.GetInstitutionId() is not int id)
        {
            context.Result = View("~/Areas/Staff/Views/Shared/NoInstitution.cshtml");
            return;
        }
        var db = HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await db.Institutions.AnyAsync(i => i.Id == id && i.IsActive))
        {
            context.Result = Forbid();
            return;
        }
        InstitutionId = id;
        await base.OnActionExecutionAsync(context, next);
    }
}
