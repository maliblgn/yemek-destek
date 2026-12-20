using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.Data;

internal static class DemoSeeder
{
    public static async Task SeedAsync(IServiceProvider sp)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        if (!sp.GetRequiredService<IHostEnvironment>().IsDevelopment() || !config.GetValue<bool>("Demo:Seed")) return;

        var db = sp.GetRequiredService<AppDbContext>();
        if (await db.Institutions.AnyAsync()) return;
        var password = config["Demo:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("DemoSeeder")
                .LogWarning("Demo:Password is missing. Skipping demo data.");
            return;
        }

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var clock = sp.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;
        var today = TurkeyTime.Today(clock);
        var created = now.AddDays(-16);
        Institution[] institutions =
        [
            new() { Name = "Selçuk Öğrenci Yurdu", Type = InstitutionType.Dormitory, District = "Selçuklu", Address = "Çınar Sokak No. 8" },
            new() { Name = "Meram Yemekhanesi", Type = InstitutionType.Cafeteria, District = "Meram", Address = "Park Caddesi No. 12" },
            new() { Name = "Karatay Sofrası", Type = InstitutionType.Restaurant, District = "Karatay", Address = "Gül Sokak No. 5" }
        ];
        var staff = new List<ApplicationUser>();
        var applicants = new List<ApplicationUser>();
        string[] names = ["Ada Kaya", "Emre Şen", "Ece Aydın", "Can Ak", "Elif Arı", "Ali Güneş",
            "Duru Çelik", "Efe Kılıç", "İpek Koç", "Mert Yıldız", "Aslı Demir", "Arda Yılmaz"];

        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            foreach (var institution in institutions)
            {
                institution.City = "Konya";
                institution.CreatedAt = created;
                db.Institutions.Add(institution);
            }
            await db.SaveChangesAsync();
            foreach (var institution in institutions)
                staff.Add(await CreateUserAsync(staff.Count + 1, institution.District + " Görevlisi", institution.Id));
            foreach (var name in names)
                applicants.Add(await CreateUserAsync(applicants.Count + 101, name));

            for (var i = 1; i <= 14; i++)
            {
                var index = i % institutions.Length;
                var start = TurkeyTime.ToUtc(today.AddDays(-i), new TimeOnly(12, 0));
                var day = NewDay(index, today.AddDays(-i), start, 5 + i % 6);
                day.Status = DistributionStatus.Completed;
                day.AllocatedAt = day.ApplicationClosesAt;
                day.CompletedAt = day.PickupEndsAt;
                var codes = new HashSet<string>();
                for (var j = 0; j < day.Capacity; j++)
                {
                    var a = AddApplication(day, applicants[(i + j) % applicants.Count], j);
                    a.QueuePosition = j + 1;
                    do a.PickupCode = SecureCodes.NewPickupCode(); while (!codes.Add(a.PickupCode));
                    a.QrToken = SecureCodes.NewQrToken();
                    if (j < day.Capacity - i % 3)
                    {
                        a.Status = ApplicationStatus.Delivered;
                        a.DeliveredAt = a.StatusChangedAt = day.PickupStartsAt.AddMinutes(j + 1);
                        a.DeliveredById = staff[index].Id;
                    }
                    else
                    {
                        a.Status = ApplicationStatus.NoShow;
                        a.StatusChangedAt = day.PickupEndsAt;
                    }
                }
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }

        var open = NewDay(0, today, now.AddMinutes(-15), 8);
        var pickup = NewDay(1, today, now.AddMinutes(-90), 4);
        for (var i = 0; i < 5; i++) AddApplication(pickup, applicants[i], i);
        await db.SaveChangesAsync();

        var applications = sp.GetRequiredService<ApplicationService>();
        foreach (var applicant in applicants.Skip(5).Take(3))
            if (!(await applications.ApplyAsync(applicant.Id, open.Id)).Succeeded)
                throw new InvalidOperationException("Demo application failed.");

        if (!await sp.GetRequiredService<DistributionService>().AllocateAsync(pickup.Id))
            throw new InvalidOperationException("Demo allocation failed.");
        var first = pickup.Applications.Single(a => a.QueuePosition == 1);
        var result = await sp.GetRequiredService<DeliveryService>().DeliverAsync(pickup.InstitutionId, first.Id, staff[1].Id);
        if (!result.Succeeded) throw new InvalidOperationException("Demo delivery failed.");

        async Task<ApplicationUser> CreateUserAsync(int number, string name, int? institutionId = null)
        {
            var phone = $"+905550000{number:D3}";
            var user = new ApplicationUser
            {
                FullName = name,
                UserName = phone,
                PhoneNumber = phone,
                InstitutionId = institutionId,
                CreatedAt = created,
                KvkkConsentAt = created,
                KvkkConsentVersion = KvkkInfo.CurrentVersion
            };
            var role = institutionId.HasValue ? Roles.Staff : Roles.Applicant;
            if (!(await users.CreateAsync(user, password)).Succeeded || !(await users.AddToRoleAsync(user, role)).Succeeded)
                throw new InvalidOperationException("Demo account creation failed. Check Demo:Password and phone availability.");
            return user;
        }

        DistributionDay NewDay(int index, DateOnly date, DateTime start, int capacity)
        {
            var day = new DistributionDay
            {
                InstitutionId = institutions[index].Id,
                Date = date,
                Capacity = capacity,
                CreatedById = staff[index].Id,
                CreatedAt = start.AddHours(-1),
                ApplicationOpensAt = start,
                ApplicationClosesAt = start.AddHours(1),
                PickupStartsAt = start.AddMinutes(75),
                PickupEndsAt = start.AddHours(3),
                MenuNote = "Mercimek çorbası, pilav ve ayran"
            };
            db.DistributionDays.Add(day);
            return day;
        }
    }

    private static MealApplication AddApplication(DistributionDay day, ApplicationUser user, int index)
    {
        var applied = day.ApplicationOpensAt.AddMinutes(index + 1);
        var application = new MealApplication
        {
            ApplicantId = user.Id,
            DistributionDate = day.Date,
            CreatedAt = applied,
            StatusChangedAt = applied
        };
        day.Applications.Add(application);
        return application;
    }
}
