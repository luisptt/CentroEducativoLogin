
namespace CentroEducativo.Identity.Api.Application.Security;

public static class RateLimitPolicyNames
{
    public const string Registration = "registration";

    public const string Login = "login";

    public const string Mfa = "mfa";

    public const string Upload = "upload";

    // Renovación de sesiones con Refresh Token.
    public const string SessionRefresh = "session-refresh";

    // Cierre de sesión y revocación de Refresh Token.
    public const string SessionLogout = "session-logout";
}
