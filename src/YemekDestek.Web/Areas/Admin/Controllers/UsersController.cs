using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class UsersController(AppDbContext db, UserManager<ApplicationUser> users, UserAdminService admin, DataRetentionService retention) : Controller
{
    private const int PageSize = 25;

    public async Task<IActionResult> Index(string? q, string? filter, int page = 1)
    {
        var applicantRoleId = await db.Roles.Where(r => r.Name == Roles.Applicant).Select(r => r.Id).FirstAsync();
        var query = db.Users.Where(u => u.AnonymizedAt == null && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == applicantRoleId));

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            var digits = new string(term.Where(char.IsDigit).ToArray()).TrimStart('0');
            query = digits.Length >= 3
                ? query.Where(u => u.PhoneNumber!.Contains(digits))
                : query.Where(u => u.FullName.Contains(term));
        }
        if (filter == "suspended") query = query.Where(u => u.IsSuspended);

        page = Math.Max(1, page);
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(u => new UserListItem(u.Id, u.FullName, u.PhoneNumber, u.CreatedAt, u.IsSuspended,
                db.MealApplications.Count(a => a.ApplicantId == u.Id && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled),
                db.MealApplications.Count(a => a.ApplicantId == u.Id && a.Status == ApplicationStatus.Delivered),
                db.MealApplications.Count(a => a.ApplicantId == u.Id && a.Status == ApplicationStatus.NoShow)))
            .ToListAsync();

        ViewBag.Query = q;
        ViewBag.Filter = filter;
        ViewBag.NoShowThreshold = await db.SystemSettings.Select(s => s.NoShowWarningThreshold).FirstAsync();
        return View(new PagedList<UserListItem>(items, page, PageSize, total));
    }

    public async Task<IActionResult> Details(string id)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.AnonymizedAt == null);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Applicant)) return NotFound();

        var applications = await db.MealApplications
            .Include(a => a.DistributionDay).ThenInclude(d => d.Institution)
            .Where(a => a.ApplicantId == id)
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .ToListAsync();

        return View(new UserDetailViewModel
        {
            User = user,
            Applications = applications,
            NoShowCount = applications.Count(a => a.Status == ApplicationStatus.NoShow),
            NoShowThreshold = await db.SystemSettings.Select(s => s.NoShowWarningThreshold).FirstAsync(),
            CreatedAtCounter = user.CreatedByStaffId is not null
        });
    }

    [HttpPost]
    public async Task<IActionResult> Suspend(string id, bool suspend)
    {
        var result = await admin.SetSuspendedAsync(id, suspend, User.GetUserId());
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? suspend ? "Kullanıcı askıya alındı; yeni başvuru yapamaz." : "Kullanıcı yeniden etkinleştirildi."
            : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var result = await admin.ResetPasswordAsync(id, Roles.Applicant);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Details), new { id });
        }
        var user = await users.FindByIdAsync(id);
        Response.Headers.CacheControl = "no-store";
        return View("TemporaryPassword", new TemporaryPasswordViewModel(user!.FullName, PhoneNumber.Format(user.PhoneNumber), result.Value!,
            Url.Action(nameof(Details), new { id })!, "Kullanıcı kaydına dön"));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Applicant)) return NotFound();
        var result = await retention.AnonymizeAsync(id);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Kullanıcının kişisel verileri silindi." : result.Error;
        return RedirectToAction(nameof(Index));
    }
}
