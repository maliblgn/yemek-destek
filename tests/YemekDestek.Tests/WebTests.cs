using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Tests;

public sealed class AppFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection connection = new("DataSource=:memory:");

    public const string Password = "testsifre123";

    public AppFactory() => connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", "unused");
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("Database:EnsureCreatedForTests", "true");
        builder.UseSetting("Scheduler:Enabled", "false");
        builder.UseSetting("HttpsRedirection:Enabled", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(connection));
        });
    }

    public async Task<ApplicationUser> CreateUserAsync(string phone, string role, int? institutionId = null)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = "+90" + phone,
            PhoneNumber = "+90" + phone,
            FullName = role + " " + phone,
            InstitutionId = institutionId,
            CreatedAt = DateTime.UtcNow
        };
        var result = await users.CreateAsync(user, Password);
        Assert.True(result.Succeeded, string.Join(",", result.Errors.Select(e => e.Code)));
        await users.AddToRoleAsync(user, role);
        return user;
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) connection.Dispose();
    }
}

public class WebTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private static readonly Regex TokenPattern = new("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"");

    private static async Task<string> TokenAsync(HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        return TokenPattern.Match(html).Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string phone)
    {
        var token = await TokenAsync(client, "/giris");
        return await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = phone,
            ["Password"] = AppFactory.Password,
            ["__RequestVerificationToken"] = token
        }));
    }

    [Fact]
    public async Task Auth_limit_is_configurable_per_ip()
    {
        using var app = factory.WithWebHostBuilder(b => b.UseSetting("RateLimits:AuthPerMinute", "1"));
        using var client = app.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, "5550006099")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(client, "5550006099")).StatusCode);
    }

    [Fact]
    public async Task Public_updates_allow_600_requests_per_minute()
    {
        using var client = factory.NewClient();
        for (var i = 0; i < 600; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Home/DistributionUpdates")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/Home/DistributionUpdates")).StatusCode);
    }

    [Fact]
    public async Task Lookup_limit_is_per_staff_member_on_the_same_ip()
    {
        using var first = factory.NewClient();
        using var second = factory.NewClient();
        await factory.CreateUserAsync("5550006001", Roles.Staff);
        await factory.CreateUserAsync("5550006002", Roles.Staff);
        await LoginAsync(first, "5550006001");
        await LoginAsync(second, "5550006002");

        static async Task<HttpStatusCode> Lookup(HttpClient client, string token)
        {
            using var response = await client.PostAsync("/gorevli/Delivery/Lookup",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
            return response.StatusCode;
        }
        var token = await TokenAsync(first, "/gorevli");
        for (var i = 0; i < 40; i++)
            Assert.Equal(HttpStatusCode.OK, await Lookup(first, token));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Lookup(first, token));
        Assert.Equal(HttpStatusCode.OK, await Lookup(second, await TokenAsync(second, "/gorevli")));
    }

    [Fact]
    public async Task Suspension_is_only_disclosed_after_password_verification()
    {
        const string phone = "5550006010";
        var user = await factory.CreateUserAsync(phone, Roles.Applicant);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsSuspended, true).SetProperty(u => u.AccessFailedCount, 2)));
        using var client = factory.NewClient();
        var wrong = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = phone,
            ["Password"] = "wrong123",
            ["__RequestVerificationToken"] = await TokenAsync(client, "/giris")
        }));
        var html = await wrong.Content.ReadAsStringAsync();
        Assert.Contains("Telefon numarası veya şifre hatalı.", html);
        Assert.DoesNotContain("askıya alınmış", html);
        var correct = await LoginAsync(client, phone);
        Assert.Contains("Hesabınız askıya alınmış", await correct.Content.ReadAsStringAsync());
        Assert.Equal(2, await factory.WithDbAsync(db => db.Users.Where(u => u.Id == user.Id).Select(u => u.AccessFailedCount).SingleAsync()));
    }

    [Theory]
    [InlineData(Roles.Admin, "5550006021")]
    [InlineData(Roles.Staff, "5550006022")]
    public async Task Counter_hides_personnel_details(string role, string phone)
    {
        var institution = await factory.WithDbAsync(async db =>
        {
            var item = new Institution { Name = "Gişe " + role, CreatedAt = DateTime.UtcNow };
            db.Institutions.Add(item);
            await db.SaveChangesAsync();
            return item.Id;
        });
        var staffPhone = "555000603" + phone[^1];
        await factory.CreateUserAsync(staffPhone, Roles.Staff, institution);
        var target = await factory.CreateUserAsync(phone, role);
        using var client = factory.NewClient();
        await LoginAsync(client, staffPhone);
        var response = await client.PostAsync("/gorevli/Counter/Search", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["phone"] = phone,
            ["__RequestVerificationToken"] = await TokenAsync(client, "/gorevli/Counter")
        }));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("personel hesabına ait", html);
        Assert.DoesNotContain(target.FullName, html);
        Assert.DoesNotContain(PhoneNumber.Format(target.PhoneNumber), html);
        Assert.DoesNotContain(phone, html);
    }

    [Fact]
    public async Task Anonymous_users_are_sent_to_login()
    {
        var response = await factory.NewClient().GetAsync("/panel");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/giris", response.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task Public_pages_render_with_security_headers()
    {
        var client = factory.NewClient();
        foreach (var url in new[] { "/", "/giris", "/kayit", "/kvkk", "/Legal/Privacy", "/Home/Feedback", "/Account/ForgotPassword" })
        {
            var response = await client.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url} returned {response.StatusCode}");
            Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        }
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/yok-boyle-bir-sayfa")).StatusCode);
    }

    [Fact]
    public async Task Posting_without_an_antiforgery_token_is_rejected()
    {
        var response = await factory.NewClient().PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = "5550001111",
            ["Password"] = "x"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Applicants_cannot_open_staff_or_admin_areas()
    {
        await factory.CreateUserAsync("5550002001", Roles.Applicant);
        var client = factory.NewClient();
        var login = await LoginAsync(client, "5550002001");
        Assert.Equal("/panel", login.Headers.Location!.OriginalString);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/panel")).StatusCode);
        foreach (var url in new[] { "/yonetim", "/gorevli", "/yonetim/Users" })
        {
            var response = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.StartsWith("/Account/AccessDenied", response.Headers.Location!.PathAndQuery);
        }
    }

    [Fact]
    public async Task Staff_cannot_see_another_institutions_distribution()
    {
        var (mine, theirs) = await factory.WithDbAsync(async db =>
        {
            var a = new Institution { Name = "Kurum A", Address = "-", District = "-", City = "-", CreatedAt = DateTime.UtcNow };
            var b = new Institution { Name = "Kurum B", Address = "-", District = "-", City = "-", CreatedAt = DateTime.UtcNow };
            db.Institutions.AddRange(a, b);
            await db.SaveChangesAsync();
            var day = new DistributionDay
            {
                InstitutionId = b.Id,
                Date = DateOnly.FromDateTime(DateTime.UtcNow),
                Capacity = 5,
                CreatedAt = DateTime.UtcNow,
                ApplicationOpensAt = DateTime.UtcNow.AddHours(1),
                ApplicationClosesAt = DateTime.UtcNow.AddHours(2),
                PickupStartsAt = DateTime.UtcNow.AddHours(3),
                PickupEndsAt = DateTime.UtcNow.AddHours(4)
            };
            db.DistributionDays.Add(day);
            await db.SaveChangesAsync();
            return (a.Id, day.Id);
        });

        await factory.CreateUserAsync("5550003001", Roles.Staff, mine);
        var client = factory.NewClient();
        await LoginAsync(client, "5550003001");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/gorevli")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gorevli/Days/Details/{theirs}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/gorevli/Days/Export/{theirs}")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/yonetim")).StatusCode);
    }

    [Fact]
    public async Task Registration_creates_an_applicant_with_consent()
    {
        var client = factory.NewClient();
        var token = await TokenAsync(client, "/kayit");
        var form = new Dictionary<string, string>
        {
            ["FullName"] = "Deneme Kullanıcı",
            ["Phone"] = "5550004001",
            ["Password"] = "guvenli123",
            ["ConfirmPassword"] = "guvenli123",
            ["__RequestVerificationToken"] = token
        };

        var withoutConsent = await client.PostAsync("/kayit", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.OK, withoutConsent.StatusCode);
        Assert.Contains("aydınlatma metnini", await withoutConsent.Content.ReadAsStringAsync());

        form["KvkkConsent"] = "true";
        var response = await client.PostAsync("/kayit", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var user = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.UserName == "+905550004001"));
        Assert.NotNull(user.KvkkConsentAt);
        Assert.Equal(KvkkInfo.CurrentVersion, user.KvkkConsentVersion);
    }

    [Fact]
    public async Task Visitors_get_the_public_menu_on_the_landing_page()
    {
        var html = await factory.NewClient().GetStringAsync("/");
        Assert.Contains("Kurumunuzu tanıtın", html);
        Assert.Contains("href=\"/kayit\"", html);
        Assert.DoesNotContain("Panelim", html);
    }

    [Fact]
    public async Task Signed_in_users_are_sent_from_the_landing_page_to_their_own_panel()
    {
        await factory.CreateUserAsync("5550005001", Roles.Applicant);
        var client = factory.NewClient();
        await LoginAsync(client, "5550005001");

        var landing = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, landing.StatusCode);
        Assert.Equal("/panel", landing.Headers.Location!.OriginalString);

        var panel = await client.GetStringAsync("/panel");
        Assert.Contains(">Panelim</a>", panel);
        Assert.DoesNotContain("Kurumunuzu tanıtın", panel);
        // A title in the three-column public header pushed the account controls onto a second row.
        Assert.DoesNotContain("yd-topbar-title", panel);
    }

    [Fact]
    public async Task Footer_links_follow_the_sign_in_state()
    {
        var visitor = await factory.NewClient().GetStringAsync("/nasil-isler");
        Assert.Contains("yd-footer-links", visitor);
        Assert.Contains("Şifremi unuttum", visitor);
        Assert.DoesNotContain(">Hesabım</a>", visitor);

        await factory.CreateUserAsync("5550005002", Roles.Applicant);
        var client = factory.NewClient();
        await LoginAsync(client, "5550005002");
        var member = await client.GetStringAsync("/panel");
        Assert.Contains("yd-footer-links", member);
        Assert.Contains(">Hesabım</a>", member);
        Assert.DoesNotContain("Şifremi unuttum", member);
    }

    [Fact]
    public async Task Notifications_page_highlights_unread_once_then_marks_them_read()
    {
        var user = await factory.CreateUserAsync("5550005003", Roles.Applicant);
        await factory.WithDbAsync(async db =>
        {
            db.Notifications.Add(new Notification
            {
                UserId = user.Id,
                Title = "Başvurunuz onaylandı",
                Body = "Teslim kodunuz 123456.",
                Link = "/panel",
                CreatedAt = DateTime.UtcNow
            });
            return await db.SaveChangesAsync();
        });
        var client = factory.NewClient();
        await LoginAsync(client, "5550005003");

        var first = await client.GetStringAsync("/panel/Notifications");
        Assert.Contains("is-unread", first);
        Assert.Contains("bi-check2-circle", first);
        Assert.Contains("Bugün", first);
        Assert.Contains("href=\"/panel\"", first);

        var second = await client.GetStringAsync("/panel/Notifications");
        Assert.DoesNotContain("is-unread", second);
    }

    [Fact]
    public async Task Notifications_page_explains_the_empty_state()
    {
        await factory.CreateUserAsync("5550005004", Roles.Applicant);
        var client = factory.NewClient();
        await LoginAsync(client, "5550005004");
        var html = await client.GetStringAsync("/panel/Notifications");
        Assert.Contains("Henüz bildiriminiz yok", html);
    }
}
