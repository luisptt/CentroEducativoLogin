using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;

public sealed class JwtOptionsValidator
    : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(
        string? name,
        JwtOptions options)
    {
        var failures = new List<string>();

        ValidateRequiredText(
            failures,
            options.Issuer,
            200,
            "Jwt:Issuer");

        ValidateRequiredText(
            failures,
            options.Audience,
            200,
            "Jwt:Audience");

        if (options.AccessTokenMinutes is < 5 or > 30)
        {
            failures.Add(
                "Jwt:AccessTokenMinutes debe estar "
                + "entre 5 y 30 minutos.");
        }

        if (options.RefreshTokenDays is < 1 or > 30)
        {
            failures.Add(
                "Jwt:RefreshTokenDays debe estar "
                + "entre 1 y 30 días.");
        }

        ValidateSigningKey(
            failures,
            options.SigningKey);

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateRequiredText(
        ICollection<string> failures,
        string? value,
        int maximumLength,
        string configurationName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add(
                $"{configurationName} es obligatorio.");

            return;
        }

        if (value.Length > maximumLength)
        {
            failures.Add(
                $"{configurationName} supera "
                + $"{maximumLength} caracteres.");
        }
    }

    private static void ValidateSigningKey(
        ICollection<string> failures,
        string? signingKey)
    {
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            failures.Add(
                "Jwt:SigningKey es obligatorio.");

            return;
        }

        byte[]? decodedKey = null;

        try
        {
            decodedKey =
                Convert.FromBase64String(signingKey);

            if (decodedKey.Length is < 64 or > 128)
            {
                failures.Add(
                    "Jwt:SigningKey debe contener "
                    + "entre 64 y 128 bytes.");
            }
        }
        catch (FormatException)
        {
            failures.Add(
                "Jwt:SigningKey debe estar codificado "
                + "correctamente en Base64.");
        }
        finally
        {
            if (decodedKey is not null)
            {
                CryptographicOperations.ZeroMemory(
                    decodedKey);
            }
        }
    }
}