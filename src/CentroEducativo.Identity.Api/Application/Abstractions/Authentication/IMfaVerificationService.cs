using CentroEducativo.Identity.Api.Application.Authentication;

namespace CentroEducativo.Identity.Api.Application.Abstractions.Authentication;

public interface IMfaVerificationService
{
    Task<MfaVerificationResult> VerifyAsync(
        MfaVerificationCommand command,
        CancellationToken cancellationToken = default);
}