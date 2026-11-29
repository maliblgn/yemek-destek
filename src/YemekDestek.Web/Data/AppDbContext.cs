using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Institution> Institutions => Set<Institution>();
    public DbSet<InstitutionRequest> InstitutionRequests => Set<InstitutionRequest>();
    public DbSet<DistributionDay> DistributionDays => Set<DistributionDay>();
    public DbSet<MealApplication> MealApplications => Set<MealApplication>();
    public DbSet<PriorityPass> PriorityPasses => Set<PriorityPass>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<SystemSettings> SystemSettings => Set<SystemSettings>();

    /// <summary>Statuses that count as "holding a meal" for the one-application-per-date rule. Waitlisted is excluded so a person can try another institution.</summary>
    public const string ActiveApplicationFilter = "[Status] IN (1, 2, 4, 5)";

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Every DateTime is UTC; restore the Kind on read so conversions to local time are correct.
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();
        builder.Properties<DateTime?>().HaveConversion<NullableUtcConverter>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<InstitutionRequest>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.NormalizedName).HasMaxLength(150).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300).IsRequired();
            e.Property(x => x.City).HasMaxLength(80).IsRequired();
            e.Property(x => x.District).HasMaxLength(80).IsRequired();
            e.Property(x => x.ContactName).HasMaxLength(100).IsRequired();
            e.Property(x => x.ContactPhone).HasMaxLength(20).IsRequired();
            e.Property(x => x.ContactEmail).HasMaxLength(254);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.ConsentVersion).HasMaxLength(20).IsRequired();
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.HasIndex(x => x.NormalizedName).IsUnique().HasFilter("[Status] = 1");
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne(x => x.Institution).WithMany().HasForeignKey(x => x.InstitutionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(100).IsRequired();
            e.Property(x => x.KvkkConsentVersion).HasMaxLength(20);
            e.HasOne(x => x.Institution).WithMany(i => i.Staff).HasForeignKey(x => x.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.PhoneNumber);
        });

        b.Entity<Institution>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.District).HasMaxLength(80);
            e.Property(x => x.City).HasMaxLength(80);
            e.Property(x => x.ContactPhone).HasMaxLength(20);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<DistributionDay>(e =>
        {
            e.Property(x => x.MenuNote).HasMaxLength(300);
            e.Property(x => x.CancelReason).HasMaxLength(300);
            e.HasOne(x => x.Institution).WithMany(i => i.DistributionDays).HasForeignKey(x => x.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.InstitutionId, x.Date }).IsUnique();
            e.HasIndex(x => new { x.Status, x.ApplicationClosesAt });
        });

        b.Entity<MealApplication>(e =>
        {
            e.Property(x => x.PickupCode).HasMaxLength(6);
            e.Property(x => x.QrToken).HasMaxLength(64);
            e.HasOne(x => x.DistributionDay).WithMany(d => d.Applications).HasForeignKey(x => x.DistributionDayId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Applicant).WithMany().HasForeignKey(x => x.ApplicantId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ApplicantId, x.DistributionDate }).IsUnique().HasFilter(ActiveApplicationFilter);
            e.HasIndex(x => new { x.DistributionDayId, x.ApplicantId });
            e.HasIndex(x => new { x.DistributionDayId, x.PickupCode }).IsUnique().HasFilter("[PickupCode] IS NOT NULL");
            e.HasIndex(x => x.QrToken).IsUnique().HasFilter("[QrToken] IS NOT NULL");
        });

        b.Entity<PriorityPass>(e =>
        {
            e.HasOne(x => x.Applicant).WithMany().HasForeignKey(x => x.ApplicantId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Institution).WithMany().HasForeignKey(x => x.InstitutionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ApplicantId, x.InstitutionId });
        });

        b.Entity<Announcement>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            e.HasOne(x => x.Institution).WithMany().HasForeignKey(x => x.InstitutionId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
            e.Property(x => x.Body).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Link).HasMaxLength(300);
            e.HasIndex(x => new { x.UserId, x.IsRead });
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(80).IsRequired();
            e.Property(x => x.EntityType).HasMaxLength(60);
            e.Property(x => x.EntityId).HasMaxLength(60);
            e.Property(x => x.Details).HasMaxLength(1000);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<Feedback>(e => e.Property(x => x.Message).HasMaxLength(1000).IsRequired());

        b.Entity<SystemSettings>().HasData(new SystemSettings { Id = 1 });
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v : v.Value.ToUniversalTime()) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}
