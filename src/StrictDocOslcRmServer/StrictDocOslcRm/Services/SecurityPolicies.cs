using Microsoft.AspNetCore.Cors.Infrastructure;

namespace StrictDocOslcRm.Services;

/// <summary>
/// Deployment-mode dependent security policies (CORS, HTTPS redirection).
/// Demo mode serves public read-only data to any origin; Production mode restricts
/// cross-origin access to configured origins. Secure defaults apply when the
/// configuration keys are absent.
/// </summary>
public static class SecurityPolicies
{
    public const string DemoMode = "Demo";
    public const string ProductionMode = "Production";

    public static bool IsDemoMode(IConfiguration configuration) =>
        string.Equals(
            configuration["OSLC:DeploymentMode"],
            DemoMode,
            StringComparison.OrdinalIgnoreCase
        );

    public static bool RequireHttps(IConfiguration configuration) =>
        string.Equals(
            configuration["OSLC:RequireHttps"],
            "true",
            StringComparison.OrdinalIgnoreCase
        );

    public static void ConfigureCors(CorsPolicyBuilder policy, IConfiguration configuration)
    {
        policy.WithMethods("GET", "HEAD", "OPTIONS").AllowAnyHeader();

        if (IsDemoMode(configuration))
        {
            // Demo mode: public read-only data, any origin, but never credentials.
            policy.SetIsOriginAllowed(_ => true);
            return;
        }

        var origins = configuration
            .GetSection("OSLC:Cors:AllowedOrigins")
            .GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Cast<string>()
            .ToArray();
        if (origins.Length > 0)
        {
            policy.WithOrigins(origins);
        }

        if (
            string.Equals(
                configuration["OSLC:Cors:AllowCredentials"],
                "true",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            policy.AllowCredentials();
        }
    }
}
