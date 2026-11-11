using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Services;

/// <summary>Read-only figures for the admin and staff overview pages.</summary>
public class DashboardService(AppDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<InstitutionStatusRow>> GetInstitutionStatusAsync(DateOnly date, int? institutionId = null)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var staffRoleId = await db.Roles.Where(r => r.Name == Roles.Staff).Select(r => r.Id).FirstOrDefaultAsync();

        var query = db.Institutions.Where(i => i.IsActive);
        if (institutionId is int id) query = query.Where(i => i.Id == id);

        var rows = await query
            .OrderBy(i => i.Name)
            .Select(i => new
            {
                i.Id,
                i.Name,
                Today = i.DistributionDays.FirstOrDefault(d => d.Date == date && d.Status != DistributionStatus.Cancelled),
                StaffCount = i.Staff.Count(u => !u.IsSuspended && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == staffRoleId))
            })
            .ToListAsync();

        var dayIds = rows.Where(r => r.Today != null).Select(r => r.Today!.Id).ToList();
        var counts = await db.MealApplications
            .Where(a => dayIds.Contains(a.DistributionDayId))
            .GroupBy(a => new { a.DistributionDayId, a.Status })
            .Select(g => new { g.Key.DistributionDayId, g.Key.Status, Count = g.Count() })
            .ToListAsync();

        int Count(int dayId, params ApplicationStatus[] statuses) =>
            counts.Where(c => c.DistributionDayId == dayId && statuses.Contains(c.Status)).Sum(c => c.Count);

        return rows.Select(r =>
        {
            if (r.Today is null) return new InstitutionStatusRow(r.Id, r.Name, null, null, 0, 0, 0, 0, r.StaffCount);
            var d = r.Today.Id;
            return new InstitutionStatusRow(r.Id, r.Name, r.Today, DistributionService.GetPhase(r.Today, now),
                Count(d, ApplicationStatus.Pending, ApplicationStatus.Approved, ApplicationStatus.Waitlisted, ApplicationStatus.Delivered, ApplicationStatus.NoShow),
                Count(d, ApplicationStatus.Approved, ApplicationStatus.Delivered, ApplicationStatus.NoShow),
                Count(d, ApplicationStatus.Delivered),
                Count(d, ApplicationStatus.Waitlisted),
                r.StaffCount);
        }).ToList();
    }

    public async Task<IReadOnlyList<DailyPoint>> GetDailySeriesAsync(DateOnly from, DateOnly to, int? institutionId = null)
    {
        var days = db.DistributionDays.Where(d => d.Date >= from && d.Date <= to && d.Status != DistributionStatus.Cancelled);
        if (institutionId is int id) days = days.Where(d => d.InstitutionId == id);

        // Per-day rows first: SQL Server cannot SUM over a correlated subquery.
        var perDay = await days
            .Select(d => new
            {
                d.Date,
                d.Capacity,
                Applications = d.Applications.Count(a => a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled),
                Delivered = d.Applications.Count(a => a.Status == ApplicationStatus.Delivered)
            })
            .ToListAsync();

        var points = new List<DailyPoint>();
        for (var date = from; date <= to; date = date.AddDays(1))
        {
            var rows = perDay.Where(x => x.Date == date).ToList();
            points.Add(new DailyPoint(date, rows.Sum(r => r.Applications), rows.Sum(r => r.Delivered), rows.Sum(r => r.Capacity)));
        }
        return points;
    }

    public async Task<AdminDashboardViewModel> GetAdminDashboardAsync()
    {
        var today = TurkeyTime.Today(clock);
        var institutions = await GetInstitutionStatusAsync(today);
        var withDay = institutions.Where(i => i.Today is not null).ToList();
        var applicantRoleId = await db.Roles.Where(r => r.Name == Roles.Applicant).Select(r => r.Id).FirstOrDefaultAsync();
        var since = today.AddDays(-30);
        var weekAgo = clock.GetUtcNow().UtcDateTime.AddDays(-7);

        return new AdminDashboardViewModel
        {
            Today = today,
            DaysToday = withDay.Count,
            AcceptingToday = withDay.Count(i => i.Phase is DistributionPhase.Upcoming or DistributionPhase.Accepting or DistributionPhase.AwaitingAllocation),
            AllocatedToday = withDay.Count(i => i.Phase is DistributionPhase.Allocated or DistributionPhase.Pickup),
            CompletedToday = withDay.Count(i => i.Phase == DistributionPhase.Completed),
            CapacityToday = withDay.Sum(i => i.Today!.Capacity),
            ApplicationsToday = withDay.Sum(i => i.Applications),
            DeliveredToday = withDay.Sum(i => i.Delivered),
            WaitlistedToday = withDay.Sum(i => i.Waitlisted),
            ApplicantCount = await db.UserRoles.CountAsync(ur => ur.RoleId == applicantRoleId && db.Users.Any(u => u.Id == ur.UserId && u.AnonymizedAt == null)),
            ActiveApplicants30Days = await db.MealApplications.Where(a => a.DistributionDate >= since).Select(a => a.ApplicantId).Distinct().CountAsync(),
            NewFeedbackCount = await db.Feedbacks.CountAsync(f => f.CreatedAt >= weekAgo),
            TotalDelivered = await db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Delivered),
            Institutions = institutions,
            Last14Days = await GetDailySeriesAsync(today.AddDays(-13), today)
        };
    }
}
