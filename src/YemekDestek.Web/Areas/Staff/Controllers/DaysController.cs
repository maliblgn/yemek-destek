using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Staff.Controllers;

public class DaysController(AppDbContext db, DistributionService distribution, TimeProvider clock) : StaffControllerBase
{
    private const int PageSize = 30;

    public async Task<IActionResult> Index(int page = 1)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        page = Math.Max(1, page);
        var query = db.DistributionDays.Where(d => d.InstitutionId == InstitutionId);
        var total = await query.CountAsync();
        var days = await query
            .OrderByDescending(d => d.Date)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(d => new
            {
                Day = d,
                Applications = d.Applications.Count(a => a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled),
                Delivered = d.Applications.Count(a => a.Status == ApplicationStatus.Delivered),
                Waitlisted = d.Applications.Count(a => a.Status == ApplicationStatus.Waitlisted)
            })
            .ToListAsync();

        var items = days.Select(x => new DayListItem(x.Day.Id, x.Day.Date, x.Day.Capacity, DistributionService.GetPhase(x.Day, now), x.Applications, x.Delivered, x.Waitlisted)).ToList();
        var today = TurkeyTime.Today(clock);
        ViewBag.HasToday = await db.DistributionDays.AnyAsync(d => d.InstitutionId == InstitutionId && d.Date == today);
        return View(new PagedList<DayListItem>(items, page, PageSize, total));
    }

    [HttpGet]
    public async Task<IActionResult> Create(DateOnly? date)
    {
        var institution = await db.Institutions.FirstAsync(i => i.Id == InstitutionId);
        var today = TurkeyTime.Today(clock);
        return View("Form", new DayFormViewModel
        {
            Date = date is DateOnly d && d >= today ? d : today,
            Capacity = institution.DefaultCapacity,
            ApplicationOpens = institution.DefaultApplicationOpens,
            ApplicationCloses = institution.DefaultApplicationCloses,
            PickupStarts = institution.DefaultPickupStarts,
            PickupEnds = institution.DefaultPickupEnds
        });
    }

    [HttpPost]
    public async Task<IActionResult> Create(DayFormViewModel model)
    {
        if (!ModelState.IsValid) return View("Form", model);
        var result = await distribution.CreateAsync(InstitutionId, model.ToInput(), User.GetUserId());
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }
        TempData["Success"] = $"{TurkeyTime.FormatDate(model.Date)} dağıtımı açıldı. Başvuru saatleri: {model.ApplicationOpens:HH\\:mm}–{model.ApplicationCloses:HH\\:mm}.";
        return RedirectToAction(nameof(Details), new { id = result.Value });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.Id == id && d.InstitutionId == InstitutionId);
        if (day is null) return NotFound();
        if (day.Status != DistributionStatus.Scheduled)
        {
            TempData["Error"] = "Sıralaması yapılmış bir dağıtım düzenlenemez.";
            return RedirectToAction(nameof(Details), new { id });
        }
        return View("Form", new DayFormViewModel
        {
            Id = day.Id,
            Date = day.Date,
            Capacity = day.Capacity > 0 ? day.Capacity : null,
            ApplicationOpens = TimeOnly.FromDateTime(TurkeyTime.ToLocal(day.ApplicationOpensAt)),
            ApplicationCloses = TimeOnly.FromDateTime(TurkeyTime.ToLocal(day.ApplicationClosesAt)),
            PickupStarts = TimeOnly.FromDateTime(TurkeyTime.ToLocal(day.PickupStartsAt)),
            PickupEnds = TimeOnly.FromDateTime(TurkeyTime.ToLocal(day.PickupEndsAt)),
            MenuNote = day.MenuNote,
            DateLocked = await db.MealApplications.AnyAsync(a => a.DistributionDayId == id)
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, DayFormViewModel model)
    {
        model.Id = id;
        if (!ModelState.IsValid) return View("Form", model);
        var result = await distribution.UpdateAsync(id, InstitutionId, model.ToInput());
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Form", model);
        }
        TempData["Success"] = "Dağıtım güncellendi.";
        return RedirectToAction(nameof(Details), new { id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var model = await LoadDetailsAsync(id);
        return model is null ? NotFound() : View(model);
    }

    public async Task<IActionResult> Print(int id)
    {
        var model = await LoadDetailsAsync(id);
        return model is null ? NotFound() : View(model);
    }

    /// <summary>Contains names, so it is restricted to staff of this institution and recorded in the audit log.</summary>
    public async Task<IActionResult> Export(int id, [FromServices] AuditService audit)
    {
        var model = await LoadDetailsAsync(id);
        if (model is null) return NotFound();

        var sb = new StringBuilder();
        sb.AppendLine("Sıra;Ad Soyad;Telefon;Başvuru Saati;Öncelikli;Durum;Teslim Saati");
        foreach (var r in model.Rows)
            sb.AppendLine(string.Join(';', r.Position?.ToString(CultureInfo.InvariantCulture) ?? "", ReportService.Csv(r.FullName), r.MaskedPhone,
                TurkeyTime.FormatTime(r.CreatedAt), r.HasPriority ? "Evet" : "Hayır", Display.Status(r.Status),
                r.DeliveredAt is DateTime d ? TurkeyTime.FormatTime(d) : ""));

        await audit.LogAsync(AuditActions.ReportExported, nameof(DistributionDay), id, "applicant_list");
        return File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())], "text/csv; charset=utf-8",
            $"basvurular-{model.Day.Date:yyyy-MM-dd}.csv");
    }

    [HttpPost]
    public async Task<IActionResult> SetCapacity(int id, int capacity)
    {
        var result = await distribution.SetCapacityAsync(id, InstitutionId, capacity);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Porsiyon sayısı kaydedildi. Süre dolduysa sıralama başlatıldı." : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> CloseEarly(int id)
    {
        var result = await distribution.CloseEarlyAsync(id, InstitutionId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Başvurular kapatıldı ve sıralama yapıldı. Onaylananlara teslim kodları gönderildi."
            : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int id, string? reason)
    {
        var result = await distribution.CancelAsync(id, InstitutionId, reason ?? string.Empty);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Dağıtım iptal edildi ve başvuru sahiplerine bildirildi." : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<DayDetailsViewModel?> LoadDetailsAsync(int id)
    {
        var day = await db.DistributionDays.Include(d => d.Institution)
            .FirstOrDefaultAsync(d => d.Id == id && d.InstitutionId == InstitutionId);
        if (day is null) return null;

        var applications = await db.MealApplications
            .Where(a => a.DistributionDayId == id)
            .Select(a => new
            {
                Application = a,
                a.Applicant.FullName,
                a.Applicant.PhoneNumber,
                NoShow = db.MealApplications.Count(x => x.ApplicantId == a.ApplicantId && x.Status == ApplicationStatus.NoShow)
            })
            .ToListAsync();

        // Pending applications get their live rank; allocated ones keep the rank assigned at allocation.
        var livePositions = Queue.Order(applications.Where(x => x.Application.Status == ApplicationStatus.Pending).Select(x => x.Application))
            .Select((a, i) => (a.Id, Position: i + 1))
            .ToDictionary(x => x.Id, x => x.Position);

        var rows = applications
            .Select(x => new ApplicationRow(
                x.Application.Id,
                x.Application.QueuePosition ?? (livePositions.TryGetValue(x.Application.Id, out var live) ? live : (int?)null),
                x.FullName,
                PhoneNumber.Mask(x.PhoneNumber),
                x.Application.CreatedAt,
                x.Application.HasPriority,
                x.Application.Status,
                x.NoShow,
                x.Application.CreatedByStaffId is not null,
                x.Application.DeliveredAt))
            .OrderBy(r => r.Position ?? int.MaxValue).ThenBy(r => r.CreatedAt)
            .ToList();

        return new DayDetailsViewModel
        {
            Day = day,
            Phase = distribution.GetPhase(day),
            Rows = rows,
            NoShowThreshold = await db.SystemSettings.Select(s => s.NoShowWarningThreshold).FirstAsync()
        };
    }
}
