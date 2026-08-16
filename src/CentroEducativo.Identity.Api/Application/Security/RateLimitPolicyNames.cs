namespace CentroEducativo.Identity.Api.Application.Security;

public static class RateLimitPolicyNames
{
    public const string Registration = "registration";
    public const string Login = "login";
    public const string Mfa = "mfa";
    public const string Upload = "upload";
}