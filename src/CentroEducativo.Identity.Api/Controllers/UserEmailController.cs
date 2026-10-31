
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.RegularExpressions;
using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CentroEducativo.Identity.Api.Controllers;

public sealed record UpdateUserEmailRequest(string? Email);

[ApiController]
[Route("api/users")]
[Authorize(Roles = ApplicationRoles.Administrator)]
public sealed class UserEmailController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IAuditOutboxService _auditOutboxService;

    public UserEmailController(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IAuditOutboxService auditOutboxService)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _auditOutboxService = auditOutboxService;
    }

    [HttpPut("{usuarioId:guid}/email")]
    public async Task<IActionResult> UpdateEmail(
        Guid usuarioId,
        [FromBody] UpdateUserEmailRequest request,
        CancellationToken cancellationToken)
    {
        // Únicamente Administrador con MFA completado.
        if (!User.HasClaim("amr", "mfa"))
        {
            return Forbid();
        }

        if (usuarioId == Guid.Empty)
        {
            return BadRequest(new
            {
                code = "User.InvalidId",
                message = "El identificador no es válido."
            });
        }

        var email = request?.Email?.Trim();

        if (string.IsNullOrWhiteSpace(email) ||
            !IsValidEmail(email))
        {
            return BadRequest(new
            {
                code = "Email.Invalid",
                message =
                    "Ingrese un correo válido, por ejemplo usuario@dominio.com."
            });
        }

        var strategy =
            _dbContext.Database.CreateExecutionStrategy();

        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                await using var transaction =
                    await _dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable,
                        cancellationToken);

                try
                {
                    var usuario =
                        await _userManager.FindByIdAsync(
                            usuarioId.ToString());

                    if (usuario is null)
                    {
                        return NotFound(new
                        {
                            code = "User.NotFound",
                            message = "El usuario no existe."
                        });
                    }

                    if (!usuario.Activo)
                    {
                        return Conflict(new
                        {
                            code = "User.Inactive",
                            message =
                                "No se puede modificar un usuario desactivado."
                        });
                    }

                    // Si es exactamente el mismo correo, no
                    // se modifica ni se reinicia su confirmación.
                    if (string.Equals(
                        usuario.Email,
                        email,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return Ok(new
                        {
                            usuarioId = usuario.Id,
                            email = usuario.Email,
                            emailConfirmed = usuario.EmailConfirmed,
                            actualizado = false
                        });
                    }

                    // Control de correo duplicado.
                    var usuarioConCorreo =
                        await _userManager.FindByEmailAsync(email);

                    if (usuarioConCorreo is not null &&
                        usuarioConCorreo.Id != usuario.Id)
                    {
                        return Conflict(new
                        {
                            code = "Email.AlreadyExists",
                            message =
                                "El correo ya pertenece a otra cuenta."
                        });
                    }

                    var correoAnteriorRegistrado =
                        !string.IsNullOrWhiteSpace(usuario.Email);

                    var correoAnteriorConfirmado =
                        usuario.EmailConfirmed;

                    // ASP.NET Identity actualiza el correo
                    // normalizado y reinicia EmailConfirmed.
                    var resultado =
                        await _userManager.SetEmailAsync(
                            usuario, email);

                    if (!resultado.Succeeded)
                    {
                        var conflicto = resultado.Errors.Any(
                            error =>
                                error.Code == "ConcurrencyFailure" ||
                                error.Code == "DuplicateEmail");

                        return StatusCode(
                            conflicto
                                ? StatusCodes.Status409Conflict
                                : StatusCodes.Status400BadRequest,
                            new
                            {
                                code = "Email.UpdateFailed",
                                message =
                                    "No fue posible actualizar el correo."
                            });
                    }

                    // Defensa adicional: nunca confirmar
                    // automáticamente un correo actualizado.
                    usuario.EmailConfirmed = false;

                    // Auditoría sin guardar el correo completo.
                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType: "CorreoUsuarioActualizado",
                            AggregateType: "Usuario",
                            AggregateId: usuario.Id.ToString(),
                            WasSuccessful: true,
                            Before: new
                            {
                                CorreoRegistrado =
                                    correoAnteriorRegistrado,
                                CorreoConfirmado =
                                    correoAnteriorConfirmado
                            },
                            After: new
                            {
                                CorreoRegistrado = true,
                                CorreoConfirmado = false
                            }));

                    // Guarda el evento Outbox en la
                    // misma transacción de SQL Server.
                    await _dbContext.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    Response.Headers.CacheControl = "no-store";

                    return Ok(new
                    {
                        usuarioId = usuario.Id,
                        email = usuario.Email,
                        emailConfirmed = false,
                        actualizado = true
                    });
                }
                catch
                {
                    // El descarte de la transacción
                    // revierte los cambios no confirmados.
                    _dbContext.ChangeTracker.Clear();
                    throw;
                }
            });
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                is SqlException sqlException &&
                sqlException.Number is 2601 or 2627)
        {
            return Conflict(new
            {
                code = "Email.AlreadyExists",
                message = "El correo ya pertenece a otra cuenta."
            });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new
            {
                code = "Email.ConcurrentChange",
                message =
                    "La información cambió durante la actualización. Intente nuevamente."
            });
        }
    }

    private static bool IsValidEmail(string email)
    {
        if (email.Length > 254 ||
            !new EmailAddressAttribute().IsValid(email))
        {
            return false;
        }

        return Regex.IsMatch(
            email,
            @"^[A-Za-z0-9](?:[A-Za-z0-9._%+-]*[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$",
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));
    }
}
