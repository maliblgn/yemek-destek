using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Tests;

public class InstitutionRequestWebTests(AppFactory factory) : IClassFixture<AppFactory>
{
    private static string Token(string html) => Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
    [Fact]
    public async Task Anonymous_can_submit_but_cannot_review_and_forged_state_is_ignored()
    {
        using var client = factory.NewClient();
        var html = await client.GetStringAsync("/kurum-basvurusu");
        var form = new Dictionary<string, string>
        {
            ["Name"] = "Web Test Kurumu",
            ["Type"] = "1",
            ["Address"] = "Adres",
            ["City"] = "Konya",
            ["District"] = "Selçuklu",
            ["ContactName"] = "Yetkili Kişi",
            ["ContactPhone"] = "5551234567",
            ["Consent"] = "true",
            ["Status"] = "Approved",
            ["InstitutionId"] = "42"
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/kurum-basvurusu", new FormUrlEncodedContent(form))).StatusCode);
        form["__RequestVerificationToken"] = Token(html);
        var response = await client.PostAsync("/kurum-basvurusu", new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/kurum-basvurusu/alindi", response.Headers.Location!.OriginalString);
        var request = await factory.WithDbAsync(db => db.InstitutionRequests.SingleAsync(r => r.Name == "Web Test Kurumu"));
        Assert.Equal(InstitutionRequestStatus.Pending, request.Status);
        Assert.Null(request.InstitutionId);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/yonetim/InstitutionRequests")).StatusCode);
    }
    [Fact]
    public async Task Admin_can_approve_and_open_prefilled_staff_form()
    {
        await factory.CreateUserAsync("5550008765", Roles.Admin);
        using var client = factory.NewClient();
        var token = Token(await client.GetStringAsync("/giris"));
        var login = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Phone"] = "5550008765",
            ["Password"] = AppFactory.Password,
            ["__RequestVerificationToken"] = token
        }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var id = await factory.WithDbAsync(async db =>
        {
            var r = new InstitutionRequest
            {
                Name = "Onay Test Kurumu",
                NormalizedName = "ONAY TEST KURUMU",
                Type = InstitutionType.Restaurant,
                Address = "Adres",
                City = "Konya",
                District = "Meram",
                ContactName = "Kurum Yetkilisi",
                ContactPhone = "+905551234568",
                CreatedAt = DateTime.UtcNow,
                ConsentVersion = "1.0"
            };
            db.InstitutionRequests.Add(r); await db.SaveChangesAsync(); return r.Id;
        });
        var detail = await client.GetStringAsync($"/yonetim/InstitutionRequests/Details/{id}");
        var response = await client.PostAsync($"/yonetim/InstitutionRequests/Review/{id}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["approve"] = "true",
            ["__RequestVerificationToken"] = Token(detail)
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var request = await factory.WithDbAsync(db => db.InstitutionRequests.SingleAsync(r => r.Id == id));
        Assert.Equal(InstitutionRequestStatus.Approved, request.Status);
        var staffForm = await client.GetStringAsync($"/yonetim/Staff/Create?institutionId={request.InstitutionId}&requestId={id}");
        Assert.Contains("Kurum Yetkilisi", staffForm);
        Assert.Contains("5551234568", staffForm);
    }
}
