using System.ComponentModel.DataAnnotations;

namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record PasswordLoginRequest(
    [property: Required(
        ErrorMessage = "El usuario es obligatorio.")]
    [property: StringLength(
        256,
        ErrorMessage =
            "El usuario excede la longitud permitida.")]
    string? UserName,

    [property: Required(
        ErrorMessage = "La contraseña es obligatoria.")]
    [property: StringLength(
        256,
        ErrorMessage =
            "La contraseña excede la longitud permitida.")]
    string? Password);