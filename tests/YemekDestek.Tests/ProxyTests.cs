using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace YemekDestek.Tests;

public class ProxyTests
{
    [Theory]
    [InlineData("192.0.2.10", "https", "203.0.113.7")]
    [InlineData("192.0.2.11", "http", "192.0.2.11")]
    public async Task Only_configured_proxy_can_forward_scheme_and_client_address(string sender, string scheme, string client)
    {
        using var factory = new AppFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:KnownProxies:0", "192.0.2.10"));
        var options = configured.Services.GetRequiredService<IOptions<ForwardedHeadersOptions>>();
        Assert.NotEmpty(options.Value.KnownProxies);
        Assert.NotEmpty(options.Value.KnownIPNetworks);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(sender);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        context.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, options);
        await middleware.Invoke(context);
        Assert.Equal(scheme, context.Request.Scheme);
        Assert.Equal(IPAddress.Parse(client), context.Connection.RemoteIpAddress);
    }
}
