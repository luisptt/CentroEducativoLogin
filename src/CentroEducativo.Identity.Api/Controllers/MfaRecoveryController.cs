using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Domain.Enums;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting(RateLimitPolicyNames.Login)]
[Route("api/mfa-recovery")]
public sealed class MfaRecoveryController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IMfaChallengeService challenges,
    IAuditOutboxService audit,
    ApplicationDbContext db) : ControllerBase
{
    private const string Provider = "CentroEducativo";
    private const string TokenName = "MfaReplacement";

    [Authorize(Roles = ApplicationRoles.Administrator)]
    [HttpPost("authorize")]
    public async Task<IActionResult> AuthorizeReplacement(Approval input, CancellationToken ct)
    {
        if (!User.HasClaim("amr", "mfa") ||
            !Guid.TryParse(User.FindFirst("sub")?.Value, out var actorId))
            return Forbid();

        return await InTransaction(async () =>
        {
            var actor = await users.FindByIdAsync(actorId.ToString("D"));
            if (actor is null || !actor.Activo || !actor.TwoFactorEnabled ||
                !await users.IsInRoleAsync(actor, ApplicationRoles.Administrator))
                return Forbid();

            if (!await users.VerifyTwoFactorTokenAsync(actor, TokenOptions.DefaultAuthenticatorProvider, input.Totp) ||
                !await users.CheckPasswordAsync(actor, input.ClaveAdministrador))
                return Forbid();

            var user = await users.FindByNameAsync(input.Usuario.Trim());
            if (user is null || !user.Activo || !user.TwoFactorEnabled)
                return BadRequest(new { message = "Seleccione una cuenta activa con MFA configurado." });
            if (user.Id == actorId)
                return BadRequest(new { message = "Otro administrador debe autorizar esta cuenta." });

            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var expires = DateTimeOffset.UtcNow.AddMinutes(20);
            var value = expires.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + ":" + Hash(code) + ":" + user.SecurityStamp;
            if (!(await users.SetAuthenticationTokenAsync(user, Provider, TokenName, value)).Succeeded)
                return Conflict(new { message = "La cuenta cambió. Vuelva a intentar." });

            audit.Enqueue(new AuditEvent("ReemplazoMfaAutorizado", "Usuario", user.Id.ToString(), true,
                After: new { Motivo = input.Motivo.Trim(), VenceEnUtc = expires },
                ActorUserId: actorId, ActorUserName: actor.UserName, ActorRole: ApplicationRoles.Administrator));
            return Ok(new { codigo = code, venceEnUtc = expires });
        }, ct);
    }

    [AllowAnonymous]
    [HttpPost("/api/authentication/mfa-recovery/redeem")]
    public Task<IActionResult> Redeem(Redemption input, CancellationToken ct) => InTransaction(async () =>
    {
        var user = await users.FindByNameAsync(input.Usuario.Trim());
        if (user is null || !user.Activo || !user.TwoFactorEnabled)
            return Invalid();

        var password = await signIn.CheckPasswordSignInAsync(user, input.Contrasena, lockoutOnFailure: true);
        if (!password.Succeeded) return Invalid();

        var saved = await users.GetAuthenticationTokenAsync(user, Provider, TokenName);
        var parts = saved?.Split(':', 3);
        if (parts is not { Length: 3 } || parts[2] != user.SecurityStamp || !long.TryParse(parts[0], out var expires) ||
            expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
            !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(parts[1]),
                Encoding.ASCII.GetBytes(Hash(input.Codigo.Trim().ToUpperInvariant()))))
            return Invalid();

        // Identity actualiza la cuenta con control de concurrencia.
        Require(await users.RemoveAuthenticationTokenAsync(user, Provider, TokenName));
        Require(await users.ResetAuthenticatorKeyAsync(user));
        Require(await users.SetTwoFactorEnabledAsync(user, false));

        await AccountRecoverySessions.RevokeAsync(db, user.Id, "MfaReplacement", ct);
        var challenge = await challenges.IssueAsync(user, MfaChallengePurpose.SetupAuthenticator, ct);
        audit.Enqueue(new AuditEvent("ReemplazoMfaIniciado", "Usuario", user.Id.ToString(), true,
            ActorUserId: user.Id, ActorUserName: user.UserName));

        return Ok(new {
            challengePurpose = "setupAuthenticator",
            challengeToken = challenge.ChallengeToken,
            challengeExpiresAtUtc = challenge.ExpiresAtUtc
        });
    }, ct);

    private async Task<IActionResult> InTransaction(Func<Task<IActionResult>> action, CancellationToken ct)
    {
        try
        {
            return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var result = await action();
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return result;
            });
        }
        catch (RecoveryConflictException)
        {
            return Conflict(new { message = "La cuenta cambió. Revise el estado antes de volver a intentar." });
        }
    }

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded) throw new RecoveryConflictException();
    }

    private static string Hash(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(code)));

    private BadRequestObjectResult Invalid() =>
        BadRequest(new { message = "La contraseña o la autorización de MFA no es válida." });

    private sealed class RecoveryConflictException : Exception { }

    public sealed record Approval(
        [Required, StringLength(256)] string Usuario,
        [Required, StringLength(500)] string Motivo,
        [Required, StringLength(128)] string ClaveAdministrador,
        [Required, RegularExpression("^[0-9]{6}$")] string Totp);

    public sealed record Redemption(
        [Required, StringLength(256)] string Usuario,
        [Required, StringLength(128)] string Contrasena,
        [Required, RegularExpression("^[a-fA-F0-9]{48}$")] string Codigo);
}
