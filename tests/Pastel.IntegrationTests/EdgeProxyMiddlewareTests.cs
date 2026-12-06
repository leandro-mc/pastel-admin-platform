using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pastel.Platform.Security;
using Xunit;

namespace Pastel.IntegrationTests;

/// <summary>El borde (Worker de Cloudflare) es la única entrada a <c>/api</c> cuando hay secreto; sin secreto no cambia nada.</summary>
public sealed class EdgeProxyMiddlewareTests
{
    private const string Secret = "secreto-de-prueba-de-al-menos-32-caracteres!";

    private static (EdgeProxyMiddleware Middleware, Func<bool> Reached) Create(string? secret)
    {
        var reached = false;
        var middleware = new EdgeProxyMiddleware(
            _ =>
            {
                reached = true;
                return Task.CompletedTask;
            },
            Options.Create(new EdgeProxyOptions { EdgeSecret = secret }),
            NullLogger<EdgeProxyMiddleware>.Instance);
        return (middleware, () => reached);
    }

    private static DefaultHttpContext Request(string path, string? secret = null, string? clientIp = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
        if (secret is not null)
        {
            context.Request.Headers[EdgeProxyMiddleware.SecretHeader] = secret;
        }

        if (clientIp is not null)
        {
            context.Request.Headers[EdgeProxyMiddleware.ClientIpHeader] = clientIp;
        }

        return context;
    }

    [Fact]
    public async Task WithTheSecretTheClientIpAndHttpsComeFromTheEdge()
    {
        var (middleware, reached) = Create(Secret);
        var context = Request("/api/auth/login", Secret, "203.0.113.9");

        await middleware.InvokeAsync(context);

        Assert.True(reached());
        Assert.Equal(IPAddress.Parse("203.0.113.9"), context.Connection.RemoteIpAddress);
        Assert.Equal("https", context.Request.Scheme);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("otro-secreto")]
    [InlineData("secreto-de-prueba-de-al-menos-32-caracteres")]
    public async Task ADirectRequestToTheApiWithoutTheRightSecretIsRejectedAndItsClaimedIpIgnored(string? presented)
    {
        var (middleware, reached) = Create(Secret);
        var context = Request("/api/auth/login", presented, "203.0.113.9");

        await middleware.InvokeAsync(context);

        Assert.False(reached());
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal(IPAddress.Parse("10.1.2.3"), context.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthChecksStayOpenForThePlatformProbe(string path)
    {
        var (middleware, reached) = Create(Secret);
        var context = Request(path);

        await middleware.InvokeAsync(context);

        Assert.True(reached());
        Assert.Equal(IPAddress.Parse("10.1.2.3"), context.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task WithTheSecretButAnInvalidIpTheConnectionAddressIsKept()
    {
        var (middleware, reached) = Create(Secret);
        var context = Request("/api/auth/login", Secret, "no-es-una-ip");

        await middleware.InvokeAsync(context);

        Assert.True(reached());
        Assert.Equal(IPAddress.Parse("10.1.2.3"), context.Connection.RemoteIpAddress);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WithoutAConfiguredSecretTheMiddlewareDoesNothing(string? configured)
    {
        var (middleware, reached) = Create(configured);
        var context = Request("/api/auth/login", "cualquiera", "203.0.113.9");

        await middleware.InvokeAsync(context);

        Assert.True(reached());
        Assert.Equal(IPAddress.Parse("10.1.2.3"), context.Connection.RemoteIpAddress);
        Assert.NotEqual("https", context.Request.Scheme);
    }
}
