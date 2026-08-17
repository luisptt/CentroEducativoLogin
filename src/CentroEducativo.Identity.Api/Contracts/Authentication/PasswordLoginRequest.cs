using System.ComponentModel.DataAnnotations;

namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record PasswordLoginRequest(
    [Required(
        ErrorMessage = "El usuario es obligatorio.")]
    [StringLength(
        256,
        ErrorMessage =
            "El usuario excede la longitud permitida.")]
    string? UserName,

    [Required(
        ErrorMessage = "La contraseña es obligatoria.")]
    [StringLength(
        256,
        ErrorMessage =
            "La contraseña excede la longitud permitida.")]
    string? Password);