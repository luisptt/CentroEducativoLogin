using System.ComponentModel.DataAnnotations;

namespace CentroEducativo.Identity.Api.Contracts.Authentication;

public sealed record AuthenticatorSetupRequest(
    [property: Required(
        ErrorMessage =
            "El desafío de autenticación es obligatorio.")]
    [property: StringLength(
        512,
        ErrorMessage =
            "El desafío de autenticación no es válido.")]
    string? ChallengeToken);