using System.ComponentModel.DataAnnotations;

namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record MfaVerificationRequest(
    [Required(
        ErrorMessage =
            "El desafío de autenticación es obligatorio.")]
    [StringLength(
        512,
        ErrorMessage =
            "El desafío de autenticación no es válido.")]
    string? ChallengeToken,

    [Required(
        ErrorMessage =
            "El código de autenticación es obligatorio.")]
    [StringLength(
        32,
        MinimumLength = 6,
        ErrorMessage =
            "El código de autenticación no es válido.")]
    string? Code);