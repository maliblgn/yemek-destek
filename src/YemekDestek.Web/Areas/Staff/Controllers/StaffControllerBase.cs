using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Areas.Staff.Controllers;

/// <summary>Every staff action runs against the institution in the staff member's cookie; nothing takes it from the request.</summary>
[Area("Staff")]
[Authorize(Roles = Roles.Staff)]
public abstract class StaffControllerBase : Controller
{
    protected int InstitutionId { get; private set; }

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (User.GetInstitutionId() is not int id)
        {
            context.Result = View("~/Areas/Staff/Views/Shared/NoInstitution.cshtml");
            return;
        }
        InstitutionId = id;
        base.OnActionExecuting(context);
    }
}
