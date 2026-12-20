using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class RetentionTests
{
    [Fact]
    public async Task Retention_clears_only_expired_audit_ips_even_without_stale_users()
    {
        using var factory = new AppFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = new FakeClock(new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc));
        (await db.SystemSettings.SingleAsync()).DataRetentionMonths = 3;
        var cutoff = clock.UtcNow.AddMonths(-3);
        db.AuditLogs.AddRange(
            new AuditLog { Action = "old", CreatedAt = cutoff.AddSeconds(-1), IpAddress = "192.0.2.1" },
            new AuditLog { Action = "boundary", CreatedAt = cutoff, IpAddress = "192.0.2.2" });
        await db.SaveChangesAsync();
        var retention = new DataRetentionService(db, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            clock, new AuditService(db, new HttpContextAccessor(), clock), NullLogger<DataRetentionService>.Instance);
        Assert.Equal(0, await retention.RunRetentionAsync());
        db.ChangeTracker.Clear();
        Assert.Null((await db.AuditLogs.SingleAsync(a => a.Action == "old")).IpAddress);
        Assert.Equal("192.0.2.2", (await db.AuditLogs.SingleAsync(a => a.Action == "boundary")).IpAddress);
    }

    private sealed class RejectAnonymisation : IUserValidator<ApplicationUser>
    {
        public bool Enabled { get; set; }
        public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
            Task.FromResult(Enabled ? IdentityResult.Failed(new IdentityError { Code = "InjectedValidationFailure" }) : IdentityResult.Success);
    }

    private sealed class SaveFailure : SaveChangesInterceptor
    {
        public int FailOnSave { get; set; }
        private int saves;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (FailOnSave > 0 && ++saves == FailOnSave) throw new DbUpdateException("Injected save failure");
            return ValueTask.FromResult(result);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task Anonymisation_is_atomic_including_identity_and_audit(int failOnSave)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var fault = new SaveFailure();
        var reject = new RejectAnonymisation();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(connection).AddInterceptors(fault));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();
        services.AddSingleton<IUserValidator<ApplicationUser>>(reject);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await db.Database.EnsureCreatedAsync();
        Assert.True((await roles.CreateAsync(new IdentityRole(Roles.Applicant))).Succeeded);
        var clock = new FakeClock(new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc));
        var old = clock.UtcNow.AddYears(-3);
        var user = new ApplicationUser
        {
            UserName = "+905551234567",
            PhoneNumber = "+905551234567",
            FullName = "Test Applicant",
            Email = "test@example.test",
            CreatedAt = old
        };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, Roles.Applicant)).Succeeded);
        var stamp = user.SecurityStamp;
        var inst = new Institution { Name = "Test", CreatedAt = old };
        db.Institutions.Add(inst);
        foreach (var status in new[] { ApplicationStatus.Pending, ApplicationStatus.Approved, ApplicationStatus.Waitlisted, ApplicationStatus.Delivered })
        {
            var date = DateOnly.FromDateTime(old.AddDays((int)status));
            db.MealApplications.Add(new MealApplication
            {
                ApplicantId = user.Id,
                Status = status,
                DistributionDate = date,
                CreatedAt = old,
                StatusChangedAt = old,
                PickupCode = ((int)status).ToString("D6"),
                QrToken = "token-" + status,
                DeliveredAt = status == ApplicationStatus.Delivered ? old : null,
                DistributionDay = new DistributionDay
                {
                    Institution = inst,
                    Date = date,
                    Capacity = 10,
                    CreatedAt = old,
                    Status = DistributionStatus.Completed
                }
            });
        }
        db.Notifications.Add(new Notification { UserId = user.Id, Title = "Test", Body = "Test", CreatedAt = old });
        db.PriorityPasses.Add(new PriorityPass { ApplicantId = user.Id, Institution = inst, SourceDate = DateOnly.FromDateTime(old), CreatedAt = old });
        await db.SaveChangesAsync();
        var audit = new AuditService(db, new HttpContextAccessor(), clock);
        var retention = new DataRetentionService(db, users, clock, audit, NullLogger<DataRetentionService>.Instance);
        fault.FailOnSave = failOnSave == 4 ? 1 : Math.Max(0, failOnSave);
        reject.Enabled = failOnSave == -1;

        if (failOnSave != 0)
        {
            if (failOnSave == 4) Assert.Equal(0, await retention.RunRetentionAsync());
            else Assert.False((await retention.AnonymizeAsync(user.Id)).Succeeded);
            db.ChangeTracker.Clear();
            var intact = await db.Users.SingleAsync();
            Assert.Equal("Test Applicant", intact.FullName);
            Assert.Equal("+905551234567", intact.PhoneNumber);
            Assert.Equal(stamp, intact.SecurityStamp);
            Assert.Null(intact.AnonymizedAt);
            Assert.Equal(1, await db.Notifications.CountAsync());
            Assert.Equal(1, await db.PriorityPasses.CountAsync());
            Assert.Equal(4, await db.MealApplications.CountAsync(a => a.QrToken != null && a.PickupCode != null));
            Assert.Equal(1, await db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Approved));
            Assert.Empty(await db.AuditLogs.ToListAsync());
            fault.FailOnSave = 0;
            reject.Enabled = false;
        }

        Assert.True((await retention.AnonymizeAsync(user.Id)).Succeeded);
        db.ChangeTracker.Clear();
        var anonymised = await db.Users.SingleAsync();
        Assert.Null(anonymised.PhoneNumber);
        Assert.Null(anonymised.Email);
        Assert.NotNull(anonymised.AnonymizedAt);
        Assert.NotEqual(stamp, anonymised.SecurityStamp);
        Assert.True(anonymised.IsSuspended);
        Assert.Empty(await db.Notifications.ToListAsync());
        Assert.Empty(await db.PriorityPasses.ToListAsync());
        Assert.Equal(3, await db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Withdrawn));
        Assert.Equal(1, await db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Delivered));
        Assert.Equal(4, await db.MealApplications.CountAsync(a => a.QrToken == null && a.PickupCode == null));
        Assert.Single(await db.AuditLogs.Where(a => a.Action == AuditActions.AccountDeleted).ToListAsync());
        Assert.False((await retention.AnonymizeAsync(user.Id)).Succeeded);
    }
}
