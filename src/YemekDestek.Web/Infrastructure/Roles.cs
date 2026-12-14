namespace YemekDestek.Web.Infrastructure;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";
    public const string Applicant = "Applicant";

    public static readonly string[] All = [Admin, Staff, Applicant];
}

public static class AppClaims
{
    public const string FullName = "full_name";
    public const string InstitutionId = "institution_id";
    public const string InstitutionName = "institution_name";
    public const string MustChangePassword = "must_change_password";
}

public static class KvkkInfo
{
    /// <summary>Bump when the privacy notice text changes; consent records keep the version they agreed to.</summary>
    public const string CurrentVersion = "1.2";
}
