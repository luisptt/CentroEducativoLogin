using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace CentroEducativo.Identity.Api.Contracts.Users;

public sealed class RegisterUserRequest
{
    [Required(ErrorMessage = "Los nombres son obligatorios.")]
    [StringLength(
        100,
        ErrorMessage =
            "Los nombres no pueden superar 100 caracteres.")]
    public string Nombres { get; set; } = string.Empty;

    [Required(ErrorMessage = "Los apellidos son obligatorios.")]
    [StringLength(
        100,
        ErrorMessage =
            "Los apellidos no pueden superar 100 caracteres.")]
    public string Apellidos { get; set; } = string.Empty;

    [Required(
        ErrorMessage =
            "El nombre de usuario es obligatorio.")]
    [StringLength(
        256,
        ErrorMessage =
            "El nombre de usuario no puede superar "
            + "256 caracteres.")]
    public string UserName { get; set; } = string.Empty;

    [Required(
        ErrorMessage =
            "El número telefónico es obligatorio.")]
    [StringLength(
        30,
        ErrorMessage =
            "El número telefónico no puede superar "
            + "30 caracteres.")]
    public string PhoneNumber { get; set; } = string.Empty;
    [Required(
    ErrorMessage = "El correo electrónico es obligatorio.")]
    [EmailAddress(
        ErrorMessage = "Ingresa un correo electrónico válido.")]
    [RegularExpression(
        @"^[A-Za-z0-9](?:[A-Za-z0-9._%+-]*[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$",
        ErrorMessage =
            "El correo debe tener el formato usuario@dominio.com.")]
    [StringLength(
        254,
        ErrorMessage =
            "El correo no puede superar 254 caracteres.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [StringLength(
        128,
        MinimumLength = 12,
        ErrorMessage =
            "La contraseña debe tener entre "
            + "12 y 128 caracteres.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(
        ErrorMessage =
            "La confirmación de contraseña es obligatoria.")]
    [StringLength(
        128,
        MinimumLength = 12,
        ErrorMessage =
            "La confirmación debe tener entre "
            + "12 y 128 caracteres.")]
    [Compare(
        nameof(Password),
        ErrorMessage =
            "La contraseña y su confirmación no coinciden.")]
    [DataType(DataType.Password)]
    public string PasswordConfirmation { get; set; } =
        string.Empty;

    [Required(ErrorMessage = "El rol es obligatorio.")]
    [StringLength(
        50,
        ErrorMessage =
            "El rol no puede superar 50 caracteres.")]
    public string Role { get; set; } = string.Empty;

    [Required(ErrorMessage = "El documento es obligatorio.")]
    public IFormFile? Document { get; set; }
}