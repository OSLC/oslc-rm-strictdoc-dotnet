using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using StrictDocOslcRm.Middleware;

namespace StrictDocOslcRm.Tests;

public class StaticFileMiddlewareTests : IDisposable
{
    private readonly string _root;
    private readonly string _staticDir;

    public StaticFileMiddlewareTests()
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            "oslc-middleware-tests-" + Guid.NewGuid().ToString("N")
        );
        _staticDir = Path.Combine(_root, "html");
        Directory.CreateDirectory(_staticDir);
        // Sibling directory sharing the "html" prefix: passed the old StartsWith check.
        Directory.CreateDirectory(Path.Combine(_root, "html-secret"));
        File.WriteAllText(Path.Combine(_staticDir, "index.html"), "INDEX");
        File.WriteAllText(Path.Combine(_staticDir, "page.html"), "PAGE");
        File.WriteAllText(Path.Combine(_root, "html-secret", "secret.txt"), "SECRET");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of the temp directory.
        }
    }

    private StaticFileWithContentNegotiationMiddleware CreateMiddleware(RequestDelegate next)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["StrictDoc:StaticFilesPath"] = _staticDir }
            )
            .Build();
        return new StaticFileWithContentNegotiationMiddleware(
            next,
            Substitute.For<IWebHostEnvironment>(),
            Substitute.For<ILogger<StaticFileWithContentNegotiationMiddleware>>(),
            config
        );
    }

    private static DefaultHttpContext CreateContext(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Headers.Accept = "text/html";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static async Task<string> ReadBodyAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

    [Test]
    public async Task NormalFile_IsServed()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("/page");

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsFalse();
        await Assert.That(await ReadBodyAsync(context)).IsEqualTo("PAGE");
    }

    [Test]
    public async Task RootPath_ServesIndexHtml()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("/");

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsFalse();
        await Assert.That(await ReadBodyAsync(context)).IsEqualTo("INDEX");
    }

    [Test]
    public async Task SiblingPrefixDirectory_IsNotServed()
    {
        // Regression test: the old check compared fullStaticPath.StartsWith(fullBasePath)
        // without a trailing directory separator, so "html-secret" (sharing the "html"
        // prefix) passed and its files were served via "/../html-secret/secret.txt".
        var nextCalled = false;
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("/../html-secret/secret.txt");

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(await ReadBodyAsync(context)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TraversalOutsideRoot_IsNotServed()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("/../../../../etc/passwd");

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(await ReadBodyAsync(context)).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task MissingFile_FallsThroughToNext()
    {
        var nextCalled = false;
        var middleware = CreateMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = CreateContext("/no-such-page");

        await middleware.InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
    }
}
