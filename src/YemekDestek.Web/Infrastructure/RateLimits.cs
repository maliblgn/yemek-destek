namespace YemekDestek.Web.Infrastructure;

public static class RateLimits
{
    /// <summary>Sign-in and registration, per client IP.</summary>
    public const string Auth = "auth";

    /// <summary>Pickup code and QR lookups, per signed-in staff member.</summary>
    public const string Lookup = "lookup";

    public const string DistributionUpdates = "distribution-updates";
}
