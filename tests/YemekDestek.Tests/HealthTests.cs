using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YemekDestek.Web.Data;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Tests;

public class HealthTests
{
    [Fact]
    public async Task Database_outage_returns_503_while_liveness_stays_healthy()
    {
        using var factory = new AppFactory();
        // Complete app startup with a working database, then isolate health request scopes.
        using var client = factory.NewClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        using var failing = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            // The initializer still needs a database; replace only the health check
            // with the real implementation using an unreachable SQL Server connection.
            services.AddKeyedScoped<AppDbContext>("health-outage", (_, _) => new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(
                    "Server=127.0.0.1,1;Database=Unavailable;User Id=test;Password=test;Connect Timeout=1;Encrypt=False").Options));
            services.RemoveAll<DatabaseHealthCheck>();
            services.AddTransient(sp => new DatabaseHealthCheck(sp.GetRequiredKeyedService<AppDbContext>("health-outage")));
        }));
        using var failingClient = failing.CreateClient();
        var response = await failingClient.GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("Password", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await failingClient.GetAsync("/health/live")).StatusCode);
    }
}
