using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Xunit;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class Argon2PasswordHasherTests
{
    private const string ValidPassword = "Prueba-Segura-2026!";

    [Fact]
    public void HashPassword_WhenCalledTwice_UsesDifferentSalt()
    {
        var hasher = CreateHasher();
        var user = new ApplicationUser();

        string firstHash = hasher.HashPassword(user, ValidPassword);
        string secondHash = hasher.HashPassword(user, ValidPassword);

        Assert.NotEqual(firstHash, secondHash);
        Assert.StartsWith("$argon2id$v=19$", firstHash);
        Assert.StartsWith("$argon2id$v=19$", secondHash);
    }

    [Fact]
    public void VerifyHashedPassword_WithCorrectPassword_ReturnsSuccess()
    {
        var hasher = CreateHasher();
        var user = new ApplicationUser();

        string hash = hasher.HashPassword(user, ValidPassword);

        PasswordVerificationResult result =
            hasher.VerifyHashedPassword(user, hash, ValidPassword);

        Assert.Equal(PasswordVerificationResult.Success, result);
    }

    [Fact]
    public void VerifyHashedPassword_WithIncorrectPassword_ReturnsFailed()
    {
        var hasher = CreateHasher();
        var user = new ApplicationUser();

        string hash = hasher.HashPassword(user, ValidPassword);

        PasswordVerificationResult result =
            hasher.VerifyHashedPassword(
                user,
                hash,
                "Contraseña-Incorrecta-2026!");

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    [Fact]
    public void VerifyHashedPassword_WithMalformedHash_ReturnsFailed()
    {
        var hasher = CreateHasher();
        var user = new ApplicationUser();

        PasswordVerificationResult result =
            hasher.VerifyHashedPassword(
                user,
                "hash-invalido",
                ValidPassword);

        Assert.Equal(PasswordVerificationResult.Failed, result);
    }

    private static Argon2PasswordHasher CreateHasher()
    {
        var options = Options.Create(
            new Argon2PasswordHasherOptions
            {
                MemorySizeKiB = 19 * 1024,
                Iterations = 2,
                DegreeOfParallelism = 1,
                SaltSize = 16,
                HashSize = 32
            });

        return new Argon2PasswordHasher(options);
    }
}