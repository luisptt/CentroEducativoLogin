using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CentroEducativo.Identity.Api.Domain.Entities;
using Konscious.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CentroEducativo.Identity.Api.Infrastructure.Security;

public sealed class Argon2PasswordHasher
    : IPasswordHasher<ApplicationUser>
{
    private const int Argon2Version = 19;
    private const int MaximumMemorySizeKiB = 256 * 1024;
    private const int MaximumIterations = 10;
    private const int MaximumParallelism = 16;

    private readonly Argon2PasswordHasherOptions _options;

    public Argon2PasswordHasher(
        IOptions<Argon2PasswordHasherOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
    }

    public string HashPassword(
        ApplicationUser user,
        string password)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrEmpty(password))
        {
            throw new ArgumentException(
                "La contraseña no puede estar vacía.",
                nameof(password));
        }

        byte[] salt = RandomNumberGenerator.GetBytes(_options.SaltSize);

        byte[] hash = DeriveHash(
            password,
            salt,
            _options.MemorySizeKiB,
            _options.Iterations,
            _options.DegreeOfParallelism,
            _options.HashSize);

        return
            $"$argon2id$v={Argon2Version}" +
            $"$m={_options.MemorySizeKiB}," +
            $"t={_options.Iterations}," +
            $"p={_options.DegreeOfParallelism}" +
            $"${Convert.ToBase64String(salt)}" +
            $"${Convert.ToBase64String(hash)}";
    }

    public PasswordVerificationResult VerifyHashedPassword(
        ApplicationUser user,
        string hashedPassword,
        string providedPassword)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(hashedPassword) ||
            string.IsNullOrEmpty(providedPassword))
        {
            return PasswordVerificationResult.Failed;
        }

        try
        {
            string[] parts = hashedPassword.Split('$');

            if (parts.Length != 6 ||
                parts[0] != string.Empty ||
                parts[1] != "argon2id" ||
                !parts[2].StartsWith("v=", StringComparison.Ordinal))
            {
                return PasswordVerificationResult.Failed;
            }

            if (!int.TryParse(
                    parts[2][2..],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int version) ||
                version != Argon2Version)
            {
                return PasswordVerificationResult.Failed;
            }

            if (!TryParseParameters(
                    parts[3],
                    out int memorySizeKiB,
                    out int iterations,
                    out int parallelism))
            {
                return PasswordVerificationResult.Failed;
            }

            byte[] salt = Convert.FromBase64String(parts[4]);
            byte[] expectedHash = Convert.FromBase64String(parts[5]);

            if (!AreParametersSafe(
                    memorySizeKiB,
                    iterations,
                    parallelism,
                    salt.Length,
                    expectedHash.Length))
            {
                return PasswordVerificationResult.Failed;
            }

            byte[] actualHash = DeriveHash(
                providedPassword,
                salt,
                memorySizeKiB,
                iterations,
                parallelism,
                expectedHash.Length);

            bool isValid = CryptographicOperations.FixedTimeEquals(
                actualHash,
                expectedHash);

            CryptographicOperations.ZeroMemory(actualHash);

            if (!isValid)
            {
                return PasswordVerificationResult.Failed;
            }

            bool requiresRehash =
                memorySizeKiB != _options.MemorySizeKiB ||
                iterations != _options.Iterations ||
                parallelism != _options.DegreeOfParallelism ||
                salt.Length != _options.SaltSize ||
                expectedHash.Length != _options.HashSize;

            return requiresRehash
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Success;
        }
        catch (FormatException)
        {
            return PasswordVerificationResult.Failed;
        }
        catch (CryptographicException)
        {
            return PasswordVerificationResult.Failed;
        }
        catch (ArgumentException)
        {
            return PasswordVerificationResult.Failed;
        }
    }

    private static byte[] DeriveHash(
        string password,
        byte[] salt,
        int memorySizeKiB,
        int iterations,
        int parallelism,
        int hashSize)
    {
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);

        try
        {
            using var argon2 = new Argon2id(passwordBytes)
            {
                Salt = salt,
                MemorySize = memorySizeKiB,
                Iterations = iterations,
                DegreeOfParallelism = parallelism
            };

            return argon2.GetBytes(hashSize);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    private static bool TryParseParameters(
        string encodedParameters,
        out int memorySizeKiB,
        out int iterations,
        out int parallelism)
    {
        memorySizeKiB = 0;
        iterations = 0;
        parallelism = 0;

        foreach (string parameter in encodedParameters.Split(','))
        {
            string[] pair = parameter.Split(
                '=',
                2,
                StringSplitOptions.TrimEntries);

            if (pair.Length != 2 ||
                !int.TryParse(
                    pair[1],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int value))
            {
                return false;
            }

            switch (pair[0])
            {
                case "m":
                    memorySizeKiB = value;
                    break;

                case "t":
                    iterations = value;
                    break;

                case "p":
                    parallelism = value;
                    break;

                default:
                    return false;
            }
        }

        return memorySizeKiB > 0 &&
               iterations > 0 &&
               parallelism > 0;
    }

    private static bool AreParametersSafe(
        int memorySizeKiB,
        int iterations,
        int parallelism,
        int saltSize,
        int hashSize)
    {
        return memorySizeKiB >= 8 * 1024 &&
               memorySizeKiB <= MaximumMemorySizeKiB &&
               iterations >= 1 &&
               iterations <= MaximumIterations &&
               parallelism >= 1 &&
               parallelism <= MaximumParallelism &&
               saltSize is >= 16 and <= 64 &&
               hashSize is >= 16 and <= 64;
    }
}