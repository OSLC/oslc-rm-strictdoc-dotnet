using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;
using StrictDocOslcRm.Services;

namespace StrictDocOslcRm.Tests;

public class SecurityPoliciesTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => p.Value))
            .Build();

    private static CorsPolicy BuildPolicy(IConfiguration config)
    {
        var builder = new CorsPolicyBuilder();
        SecurityPolicies.ConfigureCors(builder, config);
        return builder.Build();
    }

    [Test]
    public async Task DefaultMode_IsProduction()
    {
        await Assert.That(SecurityPolicies.IsDemoMode(Config())).IsFalse();
    }

    [Test]
    public async Task DemoMode_AllowsAnyOriginWithoutCredentials()
    {
        var policy = BuildPolicy(Config(("OSLC:DeploymentMode", "Demo")));

        await Assert.That(policy.IsOriginAllowed("https://any-origin.example")).IsTrue();
        await Assert.That(policy.SupportsCredentials).IsFalse();
        await Assert.That(policy.Methods).Contains("GET");
        await Assert.That(policy.Methods).Contains("HEAD");
        await Assert.That(policy.Methods).Contains("OPTIONS");
    }

    [Test]
    public async Task ProductionMode_RestrictsToConfiguredOrigins()
    {
        var policy = BuildPolicy(
            Config(
                ("OSLC:DeploymentMode", "Production"),
                ("OSLC:Cors:AllowedOrigins:0", "https://app.example.com")
            )
        );

        await Assert.That(policy.IsOriginAllowed("https://app.example.com")).IsTrue();
        await Assert.That(policy.IsOriginAllowed("https://evil.example")).IsFalse();
        await Assert.That(policy.SupportsCredentials).IsFalse();
    }

    [Test]
    public async Task ProductionMode_WithoutOrigins_AllowsNoCrossOrigin()
    {
        var policy = BuildPolicy(Config(("OSLC:DeploymentMode", "Production")));

        await Assert.That(policy.IsOriginAllowed("https://any.example")).IsFalse();
    }

    [Test]
    public async Task ProductionMode_CredentialsOnlyWhenExplicitlyConfigured()
    {
        var policy = BuildPolicy(
            Config(
                ("OSLC:DeploymentMode", "Production"),
                ("OSLC:Cors:AllowedOrigins:0", "https://app.example.com"),
                ("OSLC:Cors:AllowCredentials", "true")
            )
        );

        await Assert.That(policy.SupportsCredentials).IsTrue();
    }

    [Test]
    public async Task RequireHttps_DefaultsToFalse_AndHonoursConfiguration()
    {
        await Assert.That(SecurityPolicies.RequireHttps(Config())).IsFalse();
        await Assert
            .That(SecurityPolicies.RequireHttps(Config(("OSLC:RequireHttps", "true"))))
            .IsTrue();
        await Assert
            .That(SecurityPolicies.RequireHttps(Config(("OSLC:RequireHttps", "false"))))
            .IsFalse();
    }
}
