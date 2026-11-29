using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public sealed class FakeClock(DateTime utcNow) : TimeProvider
{
    public DateTime UtcNow { get; set; } = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
    public override DateTimeOffset GetUtcNow() => new(UtcNow);
    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

/// <summary>A fresh SQLite in-memory or isolated SQL Server database with the real services.</summary>
public sealed class TestWorld : IDisposable
{
    private readonly SqliteConnection? connection;
    private readonly bool deleteDatabase;

    // 11 Nov 2026 12:00 Istanbul time (UTC+3).
    public static readonly DateOnly Day1 = new(2026, 11, 11);

    public FakeClock Clock { get; } = new(new DateTime(2026, 11, 11, 9, 0, 0, DateTimeKind.Utc));
    public AppDbContext Db { get; }
    public DistributionService Distribution { get; }
    public ApplicationService Applications { get; }
    public DeliveryService Delivery { get; }

    public TestWorld(string? sqlServerConnection = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>();
        if (sqlServerConnection is null)
        {
            connection = new SqliteConnection("DataSource=:memory:");
            connection.Open();
            options.UseSqlite(connection);
        }
        else
        {
            // Never use or delete an existing database supplied by the caller.
            var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(sqlServerConnection)
            {
                InitialCatalog = "YemekDestekTests_" + Guid.NewGuid().ToString("N")
            };
            options.UseSqlServer(builder.ConnectionString);
            deleteDatabase = true;
        }
        Db = new AppDbContext(options.Options);
        Db.Database.EnsureCreated();

        var audit = new AuditService(Db, new HttpContextAccessor(), Clock);
        var notifications = new NotificationService(Db, new NullSmsSender(NullLogger<NullSmsSender>.Instance), Clock, NullLogger<NotificationService>.Instance);
        Distribution = new DistributionService(Db, Clock, notifications, audit, NullLogger<DistributionService>.Instance);
        Applications = new ApplicationService(Db, Clock, audit);
        Delivery = new DeliveryService(Db, Clock, audit);
    }

    public Institution AddInstitution(string name = "Pilot Yurdu")
    {
        var i = new Institution { Name = name, Type = InstitutionType.Dormitory, Address = "Adres", District = "Selçuklu", City = "Konya", CreatedAt = Clock.UtcNow };
        Db.Institutions.Add(i);
        Db.SaveChanges();
        return i;
    }

    public ApplicationUser AddUser(string name)
    {
        var u = new ApplicationUser { UserName = name, FullName = name, PhoneNumber = "+90555" + Random.Shared.Next(1000000, 9999999), CreatedAt = Clock.UtcNow };
        Db.Users.Add(u);
        Db.SaveChanges();
        return u;
    }

    /// <summary>Creates a day whose application window is open right now (opens 12:00, closes 13:00, pickup 14:00-15:00 local).</summary>
    public async Task<int> OpenDayAsync(Institution institution, DateOnly date, int capacity)
    {
        var result = await Distribution.CreateAsync(institution.Id,
            new DayInput(date, capacity, new TimeOnly(12, 0), new TimeOnly(13, 0), new TimeOnly(14, 0), new TimeOnly(15, 0), null), null);
        Assert.True(result.Succeeded, result.Error);
        return result.Value;
    }

    /// <summary>Moves the clock to a local time on the given date.</summary>
    public void SetLocal(DateOnly date, int hour, int minute = 0) => Clock.UtcNow = TurkeyTime.ToUtc(date, new TimeOnly(hour, minute));

    public async Task<int> ApplyAsync(ApplicationUser user, int dayId)
    {
        Clock.Advance(TimeSpan.FromSeconds(1));
        var result = await Applications.ApplyAsync(user.Id, dayId);
        Assert.True(result.Succeeded, result.Error);
        return result.Value;
    }

    public MealApplication Reload(int applicationId)
    {
        Db.ChangeTracker.Clear();
        return Db.MealApplications.Single(a => a.Id == applicationId);
    }

    public void Dispose()
    {
        if (deleteDatabase) Db.Database.EnsureDeleted();
        Db.Dispose();
        connection?.Dispose();
    }
}
