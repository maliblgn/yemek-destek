using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Applicant.Controllers;

[Area("Applicant")]
[Authorize(Roles = Roles.Applicant)]
public class DashboardController(
    AppDbContext db,
    ApplicationService applications,
    QrCodeService qr,
    TimeProvider clock) : Controller
{
    private static readonly string[] Tones = ["tone-blue", "tone-yellow", "tone-green", "tone-purple"];

    public async Task<IActionResult> Index()
    {
        var userId = User.GetUserId();
        var today = TurkeyTime.Today(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);

        // The application that matters right now: today's (or a later one) that is not finished.
        var current = await db.MealApplications
            .Include(a => a.DistributionDay).ThenInclude(d => d.Institution)
            .Where(a => a.ApplicantId == userId && a.DistributionDate >= today
                && (a.Status == ApplicationStatus.Pending || a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Waitlisted
                    || (a.Status == ApplicationStatus.Delivered && a.DistributionDate == today)))
            .OrderBy(a => a.DistributionDate)
            .ThenBy(a => a.Status == ApplicationStatus.Waitlisted)
            .FirstOrDefaultAsync();

        ActiveApplicationViewModel? active = null;
        if (current is not null)
        {
            var phase = DistributionService.GetPhase(current.DistributionDay, now);
            active = new ActiveApplicationViewModel
            {
                Application = current,
                Phase = phase,
                Queue = current.Status is ApplicationStatus.Pending or ApplicationStatus.Waitlisted ? await applications.GetQueueInfoAsync(current.Id) : null,
                QrSvg = current.Status == ApplicationStatus.Approved && current.QrToken is not null ? qr.RenderSvg(current.QrToken) : null,
                CanWithdraw = current.Status == ApplicationStatus.Pending && phase == DistributionPhase.Accepting
                    || current.Status == ApplicationStatus.Approved && phase is DistributionPhase.Allocated or DistributionPhase.Pickup
            };
        }

        var priorityInstitutionIds = await db.PriorityPasses
            .Where(p => p.ApplicantId == userId && p.UsedOnApplicationId == null && p.ExpiredAt == null)
            .Select(p => p.InstitutionId).Distinct().ToListAsync();

        var days = await db.DistributionDays
            .Include(d => d.Institution)
            .Where(d => d.Institution.IsActive && d.Status == DistributionStatus.Scheduled && d.Date >= today && d.Date <= today.AddDays(1))
            .OrderBy(d => d.ApplicationOpensAt).ThenBy(d => d.Institution.Name)
            .Select(d => new { Day = d, Count = d.Applications.Count(a => a.Status == ApplicationStatus.Pending) })
            .ToListAsync();

        var openDays = days
            .Select((x, i) => new OpenDayItem(x.Day, DistributionService.GetPhase(x.Day, now), x.Count,
                priorityInstitutionIds.Contains(x.Day.InstitutionId), Tones[i % Tones.Length]))
            .Where(x => x.Phase is DistributionPhase.Upcoming or DistributionPhase.Accepting)
            .ToList();

        var currentId = current?.Id ?? 0;
        var history = await db.MealApplications
            .Include(a => a.DistributionDay).ThenInclude(d => d.Institution)
            .Where(a => a.ApplicantId == userId && a.Id != currentId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(20)
            .ToListAsync();

        var priorityNames = await db.Institutions.Where(i => priorityInstitutionIds.Contains(i.Id)).Select(i => i.Name).ToListAsync();

        return View(new ApplicantDashboardViewModel
        {
            FirstName = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? user.FullName,
            Today = today,
            Active = active,
            OpenDays = openDays,
            Announcements = await LoadAnnouncementsAsync(now),
            History = history,
            PriorityInstitutions = priorityNames,
            TotalDelivered = await db.MealApplications.CountAsync(a => a.ApplicantId == userId && a.Status == ApplicationStatus.Delivered),
            TotalApplications = await db.MealApplications.CountAsync(a => a.ApplicantId == userId && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled),
            ActiveDates = (await db.MealApplications
                .Where(a => a.ApplicantId == userId && a.DistributionDate >= today
                    && (a.Status == ApplicationStatus.Pending || a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Delivered))
                .Select(a => a.DistributionDate).ToListAsync()).ToHashSet(),
            IsSuspended = user.IsSuspended
        });
    }

    [HttpPost]
    public async Task<IActionResult> Apply(int dayId)
    {
        var result = await applications.ApplyAsync(User.GetUserId(), dayId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Başvurunuz alındı. Sıranızı aşağıdan takip edebilirsiniz; sonuç başvuru süresi bitince bildirilecek."
            : result.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Withdraw(int id)
    {
        var result = await applications.WithdrawAsync(User.GetUserId(), id);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Başvurunuz geri çekildi." : result.Error;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Polled by the dashboard to refresh the live position without reloading the page.</summary>
    [HttpGet]
    public async Task<IActionResult> Queue(int id)
    {
        var userId = User.GetUserId();
        var application = await db.MealApplications.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id && a.ApplicantId == userId);
        if (application is null) return NotFound();
        if (application.Status != ApplicationStatus.Pending) return Json(new { reload = true });

        var info = await applications.GetQueueInfoAsync(id);
        return info is null
            ? Json(new { reload = true })
            : Json(new { position = info.Position, total = info.TotalApplicants, capacity = info.Capacity, withinCapacity = info.WithinCapacity });
    }

    private async Task<IReadOnlyList<AnnouncementItem>> LoadAnnouncementsAsync(DateTime now) =>
        await db.Announcements
            .Where(a => a.PublishedAt <= now && (a.ExpiresAt == null || a.ExpiresAt > now) && (a.InstitutionId == null || a.Institution!.IsActive))
            .OrderByDescending(a => a.PublishedAt)
            .Take(6)
            .Select(a => new AnnouncementItem(a.Title, a.Body, a.PublishedAt, a.Institution != null ? a.Institution.Name : null))
            .ToListAsync();
}
