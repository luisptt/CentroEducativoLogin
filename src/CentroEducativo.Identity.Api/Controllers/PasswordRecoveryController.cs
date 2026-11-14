using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Security;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting(RateLimitPolicyNames.Login)]
[Route("api/authentication/password-recovery")]
public sealed class PasswordRecoveryController(
    UserManager<ApplicationUser> users,
    ApplicationDbContext db,
    IWebHostEnvironment environment,
    IConfiguration configuration,
    IAuditOutboxService audit,
    ILogger<PasswordRecoveryController> logger) : ControllerBase
{
    private static readonly HttpClient MailHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    [AllowAnonymous]
    [HttpPost("request")]
    public async Task<IActionResult> RequestReset(RecoveryRequest input, CancellationToken ct)
    {
        var origin = PublicOrigin();
        if (origin is null) return StatusCode(503, new { message = "Recuperación por correo no disponible." });

        var normalized = users.NormalizeEmail(input.Email.Trim());
        var matches = await db.Users.AsNoTracking()
            .Where(u => u.Activo && u.NormalizedEmail == normalized)
            .Take(2).ToListAsync(ct);

        if (matches.Count == 1 && matches[0].EmailConfirmed)
        {
            var user = matches[0];
            var token = await users.GeneratePasswordResetTokenAsync(user);
            await Send(user.Email!, "Restablecer contraseña",
                Link(origin, "/restablecer-contrasena", user.Id, token), ct);
        }

        return Accepted(new { message = "Si la cuenta tiene un correo confirmado, recibirás instrucciones." });
    }

    [Authorize]
    [HttpPost("/api/account/email-confirmation/request")]
    public async Task<IActionResult> RequestConfirmation(CancellationToken ct)
    {
        if (!User.HasClaim("amr", "mfa")) return Forbid();
        var origin = PublicOrigin();
        if (origin is null) return StatusCode(503, new { message = "Confirmación por correo no disponible." });

        var user = await users.GetUserAsync(User);
        if (user is null && Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            user = await users.FindByIdAsync(userId.ToString("D"));
        if (user is null || !user.Activo) return Forbid();
        if (user.EmailConfirmed) return Ok(new { message = "El correo de la cuenta ya está confirmado." });
        var email = user.Email;
        var normalizedEmail = user.NormalizedEmail;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(normalizedEmail) ||
            await db.Users.AnyAsync(u => u.Id != user.Id && u.Activo &&
                u.NormalizedEmail == normalizedEmail, ct))
            return BadRequest(new { message = "Solicita un correo exclusivo en Gestión de usuarios." });

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var sent = await Send(email, "Confirmar correo",
            Link(origin, "/confirmar-correo", user.Id, token), ct);
        return sent
            ? Accepted(new { message = "Revisa el correo registrado en tu cuenta." })
            : StatusCode(503, new { message = "El servicio de correo no está disponible." });
    }

    [AllowAnonymous]
    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(LinkRequest input, CancellationToken ct)
    {
        if (PublicOrigin() is null) return NotFound();
        var user = await users.FindByIdAsync(input.Usuario.ToString("D"));
        if (user is null || !user.Activo || user.EmailConfirmed ||
            string.IsNullOrWhiteSpace(user.NormalizedEmail) ||
            await db.Users.AnyAsync(u => u.Id != user.Id && u.Activo &&
                u.NormalizedEmail == user.NormalizedEmail, ct))
            return InvalidLink();
        var result = await users.ConfirmEmailAsync(user, input.Token);
        return result.Succeeded ? Ok(new { message = "Correo confirmado." }) : InvalidLink();
    }

    [AllowAnonymous]
    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetRequest input, CancellationToken ct)
    {
        if (PublicOrigin() is null) return NotFound();
        return await db.Database.CreateExecutionStrategy().ExecuteAsync<IActionResult>(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var user = await users.FindByIdAsync(input.Usuario.ToString("D"));
            if (user is null || !user.Activo || !user.EmailConfirmed ||
                string.IsNullOrWhiteSpace(user.NormalizedEmail) ||
                await db.Users.AnyAsync(u => u.Id != user.Id && u.Activo &&
                    u.NormalizedEmail == user.NormalizedEmail, ct))
                return InvalidLink();

            var result = await users.ResetPasswordAsync(user, input.Token, input.NuevaContrasena);
            if (!result.Succeeded)
            {
                if (result.Errors.Any(e => e.Code is "InvalidToken" or "ConcurrencyFailure"))
                    return InvalidLink();
                return BadRequest(new {
                    message = "La nueva contraseña no cumple la política de seguridad.",
                    errores = result.Errors.Select(e => e.Description)
                });
            }

            await AccountRecoverySessions.RevokeAsync(db, user.Id, "PasswordReset", ct);
            audit.Enqueue(new AuditEvent("ContrasenaRestablecida", "Usuario", user.Id.ToString(), true,
                ActorUserId: user.Id, ActorUserName: user.UserName));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Ok(new { message = "Contraseña actualizada. Inicia sesión de nuevo." });
        });
    }

    private string? PublicOrigin()
    {
        if (environment.IsDevelopment()) return "http://127.0.0.1:4200";
        return Uri.TryCreate(configuration["Recovery:PublicOrigin"], UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0
            && uri.AbsolutePath == "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && new[] { "Sender", "ClientId", "ClientSecret", "RefreshToken" }
                .All(key => !string.IsNullOrWhiteSpace(configuration[$"Recovery:Gmail:{key}"]))
            ? uri.GetLeftPart(UriPartial.Authority) : null;
    }

    private static string Link(string origin, string path, Guid id, string token) =>
        QueryHelpers.AddQueryString(origin + path, new Dictionary<string, string?>
        {
            ["usuario"] = id.ToString("D"), ["token"] = token
        });

    private async Task<bool> Send(string recipient, string subject, string link, CancellationToken ct)
    {
        var body = $"Abre este enlace del Centro Educativo:\n\n{link}\n\nSi no lo solicitaste, ignora el mensaje.";
        try
        {
            if (environment.IsDevelopment())
            {
                using var message = new MailMessage("centroeducativo@example.test", recipient, subject, body);
                using var smtp = new SmtpClient("127.0.0.1", 1025);
                await smtp.SendMailAsync(message, ct);
                return true;
            }

            string Get(string key) => configuration[$"Recovery:Gmail:{key}"]!;
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = Get("ClientId"), ["client_secret"] = Get("ClientSecret"),
                ["refresh_token"] = Get("RefreshToken"), ["grant_type"] = "refresh_token"
            });
            using var oauth = await MailHttp.PostAsync("https://oauth2.googleapis.com/token", form, ct);
            oauth.EnsureSuccessStatusCode();
            using var credentials = await JsonDocument.ParseAsync(await oauth.Content.ReadAsStreamAsync(ct),
                cancellationToken: ct);

            var from = new MailAddress(Get("Sender")).Address;
            var to = new MailAddress(recipient).Address;
            var encodedSubject = Convert.ToBase64String(Encoding.UTF8.GetBytes(subject));
            var encodedBody = Convert.ToBase64String(Encoding.UTF8.GetBytes(body),
                Base64FormattingOptions.InsertLineBreaks);
            var mime = $"From: {from}\r\nTo: {to}\r\nSubject: =?UTF-8?B?{encodedSubject}?=\r\n" +
                "MIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\n" +
                $"Content-Transfer-Encoding: base64\r\n\r\n{encodedBody}\r\n";
            using var request = new HttpRequestMessage(HttpMethod.Post,
                "https://gmail.googleapis.com/gmail/v1/users/me/messages/send");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
                credentials.RootElement.GetProperty("access_token").GetString());
            request.Content = JsonContent.Create(new { raw = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(mime)) });
            using var response = await MailHttp.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return true;
        }
        catch (Exception error) when (error is SmtpException or HttpRequestException or JsonException
            or FormatException or KeyNotFoundException || error is OperationCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Falló el correo de recuperación. Tipo {ErrorType}.", error.GetType().Name);
            return false;
        }
    }

    private BadRequestObjectResult InvalidLink() =>
        BadRequest(new { message = "El enlace es inválido, venció o ya fue utilizado." });

    public sealed record RecoveryRequest([Required, EmailAddress, StringLength(256)] string Email);
    public sealed record LinkRequest(Guid Usuario, [Required, StringLength(4096)] string Token);
    public sealed record ResetRequest(Guid Usuario, [Required, StringLength(4096)] string Token,
        [Required, StringLength(128, MinimumLength = 12)] string NuevaContrasena);
}
