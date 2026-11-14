using CentroEducativo.Identity.Api.Application.Abstractions.Auditing;
using CentroEducativo.Identity.Api.Application.Abstractions.Files;
using CentroEducativo.Identity.Api.Application.Abstractions.Identity;
using CentroEducativo.Identity.Api.Application.Auditing;
using CentroEducativo.Identity.Api.Application.Files;
using CentroEducativo.Identity.Api.Application.Users;
using CentroEducativo.Identity.Api.Domain.Constants;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace CentroEducativo.Identity.Api.Infrastructure.Identity;

public sealed class UserRegistrationService
    : IUserRegistrationService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole<Guid>> _roleManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IFileValidationService _fileValidationService;
    private readonly IFileStorageService _fileStorageService;
    private readonly IAuditOutboxService _auditOutboxService;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UserRegistrationService> _logger;

    public UserRegistrationService(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        ApplicationDbContext dbContext,
        IFileValidationService fileValidationService,
        IFileStorageService fileStorageService,
        IAuditOutboxService auditOutboxService,
        TimeProvider timeProvider,
        ILogger<UserRegistrationService> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _dbContext = dbContext;
        _fileValidationService = fileValidationService;
        _fileStorageService = fileStorageService;
        _auditOutboxService = auditOutboxService;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<RegisterUserResult> RegisterAsync(
        RegisterUserCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validationErrors = ValidateCommand(command);

        if (validationErrors.Length > 0)
        {
            return RegisterUserResult.Failure(validationErrors);
        }

        var canonicalRole = ResolveCanonicalRole(command.Role);

        if (canonicalRole is null)
        {
            return RegisterUserResult.Failure(
                new RegistrationError(
                    "Role.NotAllowed",
                    "El rol solicitado no está permitido."));
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!await _roleManager.RoleExistsAsync(canonicalRole))
        {
            return RegisterUserResult.Failure(
                new RegistrationError(
                    "Role.NotAvailable",
                    "El rol solicitado no está configurado."));
        }

        var userName = command.UserName.Trim();

        if (await _userManager.FindByNameAsync(userName) is not null)
        {
            return RegisterUserResult.Failure(
                new RegistrationError(
                    "UserName.AlreadyExists",
                    "El nombre de usuario ya está registrado."));
        }

        var email = command.Email?.Trim();

        if (!string.IsNullOrWhiteSpace(email))
        {
            var usuarioConCorreo =
                await _userManager.FindByEmailAsync(email);

            if (usuarioConCorreo is not null)
            {
                return RegisterUserResult.Failure(
                    new RegistrationError(
                        "Email.AlreadyExists",
                        "El correo electrónico ya está registrado."));
            }
        }

        var document = command.Document!;

        var fileValidation =
            await _fileValidationService.ValidateAsync(
                document,
                cancellationToken);

        if (!fileValidation.IsValid)
        {
            return RegisterUserResult.Failure(
                new RegistrationError(
                    fileValidation.ErrorCode
                        ?? "Document.Invalid",
                    fileValidation.ErrorMessage
                        ?? "El documento no es válido."));
        }

        if (string.IsNullOrWhiteSpace(
                fileValidation.NormalizedExtension)
            || string.IsNullOrWhiteSpace(
                fileValidation.DetectedContentType))
        {
            throw new InvalidOperationException(
                "El validador no devolvió los metadatos del archivo.");
        }

        var originalFileName =
            GetSafeOriginalFileName(document);

        StoredFileResult? storedFile = null;

        try
        {
            storedFile = await _fileStorageService.StoreAsync(
                document,
                fileValidation.NormalizedExtension,
                cancellationToken);

            var userId = Guid.NewGuid();

            var result = await PersistRegistrationAsync(
                command,
                userName,
                canonicalRole,
                originalFileName,
                fileValidation.NormalizedExtension,
                fileValidation.DetectedContentType,
                storedFile,
                userId,
                cancellationToken);

            if (!result.Succeeded)
            {
                await TryDeleteStoredFileAsync(
                    storedFile.StorageKey);
            }

            return result;
        }
        catch
        {
            if (storedFile is not null)
            {
                await TryDeleteStoredFileAsync(
                    storedFile.StorageKey);
            }

            throw;
        }
    }

    private async Task<RegisterUserResult>
        PersistRegistrationAsync(
            RegisterUserCommand command,
            string userName,
            string role,
            string originalFileName,
            string normalizedExtension,
            string detectedContentType,
            StoredFileResult storedFile,
            Guid userId,
            CancellationToken cancellationToken)
    {
        var executionStrategy =
            _dbContext.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(
            async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                var alreadyCommitted =
                    await _userManager.FindByIdAsync(
                        userId.ToString());

                if (alreadyCommitted is not null)
                {
                    return RegisterUserResult.Success(userId);
                }

                await using var transaction =
                    await _dbContext.Database
                        .BeginTransactionAsync(cancellationToken);

                try
                {
                    var createdAtUtc =
                        _timeProvider.GetUtcNow();

                    var user = new ApplicationUser
                    {
                        Id = userId,
                        Nombres = command.Nombres.Trim(),
                        Apellidos = command.Apellidos.Trim(),
                        UserName = userName,
                        PhoneNumber = command.PhoneNumber.Trim(),

                        Email = string.IsNullOrWhiteSpace(command.Email)
                            ? null
                            : command.Email.Trim(),

                        EmailConfirmed = false,

                        Activo = true,
                        CreadoEnUtc = createdAtUtc
                    };

                    var createResult =
                        await _userManager.CreateAsync(
                            user,
                            command.Password);

                    if (!createResult.Succeeded)
                    {
                        return await RollbackFailureAsync(
                            transaction,
                            RegisterUserResult.Failure(
                                MapIdentityErrors(createResult)));
                    }

                    cancellationToken.ThrowIfCancellationRequested();

                    var roleResult =
                        await _userManager.AddToRoleAsync(
                            user,
                            role);

                    if (!roleResult.Succeeded)
                    {
                        return await RollbackFailureAsync(
                            transaction,
                            RegisterUserResult.Failure(
                                MapIdentityErrors(roleResult)));
                    }

                    if (role == ApplicationRoles.Teacher &&
                        _dbContext.Database.IsSqlServer())
                    {
                        var fechaIngreso = createdAtUtc.ToOffset(TimeSpan.FromHours(-6)).Date;
                        var codigoPersonal = "DOC-" + user.Id.ToString("N")[..26];

                        await _dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT dbo.PersonalInstitucional
                                (UsuarioId, CodigoPersonal, CargoId, FechaIngreso, FechaEgreso, Activo)
                            SELECT {user.Id}, {codigoPersonal}, CargoId, {fechaIngreso}, NULL, 1
                            FROM dbo.Cargo
                            WHERE Codigo = 'DOCENTE' AND Activo = 1;

                            IF @@ROWCOUNT <> 1
                                THROW 51010, N'No hay un cargo DOCENTE activo para completar el alta.', 1;

                            INSERT dbo.Docente (PersonalId)
                            VALUES (CONVERT(bigint, SCOPE_IDENTITY()));
                            """, cancellationToken);
                    }

                    var userDocument = new UserDocument
                    {
                        Id = Guid.NewGuid(),
                        UserId = user.Id,
                        OriginalFileName = originalFileName,
                        StoredFileName =
                            storedFile.StoredFileName,
                        StorageKey = storedFile.StorageKey,
                        ContentType = detectedContentType,
                        Extension = normalizedExtension,
                        SizeBytes = storedFile.SizeBytes,
                        Sha256 = storedFile.Sha256,
                        CreatedAtUtc = createdAtUtc,
                        IsActive = true,
                        User = user
                    };

                    _dbContext.Set<UserDocument>()
                        .Add(userDocument);

                    _auditOutboxService.Enqueue(
                        new AuditEvent(
                            EventType: "UsuarioCreado",
                            AggregateType: "Usuario",
                            AggregateId:
                                user.Id.ToString(),
                            WasSuccessful: true,
                            Before: null,
                            After: new
                            {
                                user.Id,
                                user.Nombres,
                                user.Apellidos,
                                user.UserName,
                                user.PhoneNumber,
                                Role = role,
                                Documento = new
                                {
                                    userDocument.Id,
                                    userDocument.OriginalFileName,
                                    userDocument.ContentType,
                                    userDocument.Extension,
                                    userDocument.SizeBytes,
                                    userDocument.Sha256
                                }
                            }));

                    await _dbContext.SaveChangesAsync(
                        cancellationToken);

                    await transaction.CommitAsync(
                        cancellationToken);

                    return RegisterUserResult.Success(user.Id);
                }
                catch
                {
                    await TryRollbackAsync(
                        transaction,
                        userId);

                    _dbContext.ChangeTracker.Clear();
                    throw;
                }
            });
    }

    private async Task<RegisterUserResult>
        RollbackFailureAsync(
            IDbContextTransaction transaction,
            RegisterUserResult failure)
    {
        await transaction.RollbackAsync(
            CancellationToken.None);

        _dbContext.ChangeTracker.Clear();

        return failure;
    }

    private async Task TryRollbackAsync(
        IDbContextTransaction transaction,
        Guid userId)
    {
        try
        {
            await transaction.RollbackAsync(
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                exception,
                "No fue posible confirmar el rollback "
                + "del registro {UserId}.",
                userId);
        }
    }

    private async Task TryDeleteStoredFileAsync(
        string storageKey)
    {
        try
        {
            await _fileStorageService.DeleteIfExistsAsync(
                storageKey,
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "No fue posible ejecutar la compensación "
                + "del documento almacenado.");
        }
    }

    private static RegistrationError[]
        ValidateCommand(RegisterUserCommand command)
    {
        var errors = new List<RegistrationError>();

        AddRequiredAndLengthError(
            errors,
            command.Nombres,
            100,
            "Nombres");

        AddRequiredAndLengthError(
            errors,
            command.Apellidos,
            100,
            "Apellidos");

        AddRequiredAndLengthError(
            errors,
            command.UserName,
            256,
            "UserName");

        AddRequiredAndLengthError(
            errors,
            command.PhoneNumber,
            30,
            "PhoneNumber");

        if (string.IsNullOrEmpty(command.Password))
        {
            errors.Add(
                new RegistrationError(
                    "Password.Required",
                    "La contraseña es obligatoria."));
        }
        else if (command.Password.Length > 128)
        {
            errors.Add(
                new RegistrationError(
                    "Password.TooLong",
                    "La contraseña no puede superar "
                    + "128 caracteres."));
        }

        if (!string.Equals(
                command.Password,
                command.PasswordConfirmation,
                StringComparison.Ordinal))
        {
            errors.Add(
                new RegistrationError(
                    "Password.ConfirmationMismatch",
                    "La contraseña y su confirmación "
                    + "no coinciden."));
        }

        if (string.IsNullOrWhiteSpace(command.Role))
        {
            errors.Add(
                new RegistrationError(
                    "Role.Required",
                    "El rol es obligatorio."));
        }

        if (command.Document is null
            || command.Document.Length <= 0)
        {
            errors.Add(
                new RegistrationError(
                    "Document.Required",
                    "El documento es obligatorio."));
        }
        else
        {
            var originalName =
                GetSafeOriginalFileName(command.Document);

            if (string.IsNullOrWhiteSpace(originalName)
                || originalName.Length > 255)
            {
                errors.Add(
                    new RegistrationError(
                        "Document.InvalidFileName",
                        "El nombre del documento "
                        + "no es válido."));
            }
        }

        // Permite compatibilidad con comandos internos anteriores.
        // Las solicitudes HTTP nuevas exigen correo obligatorio.
        // El correo es obligatorio también en la capa de aplicación.
        if (string.IsNullOrWhiteSpace(command.Email))
        {
            errors.Add(
                new RegistrationError(
                    "Email.Required",
                    "El correo electrónico es obligatorio."));
        }
        else
        {
            var email = command.Email.Trim();

            var formatoValido =
                email.Length <= 254
                && new EmailAddressAttribute().IsValid(email)
                && Regex.IsMatch(
                    email,
                    @"^[A-Za-z0-9](?:[A-Za-z0-9._%+-]*[A-Za-z0-9])?@[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]*[A-Za-z0-9])?)+$",
                    RegexOptions.CultureInvariant,
                    TimeSpan.FromMilliseconds(100));

            if (!formatoValido)
            {
                errors.Add(
                    new RegistrationError(
                        "Email.Invalid",
                        "El correo debe tener el formato usuario@dominio.com."));
            }
        }

        return errors.ToArray();
    }

    private static void AddRequiredAndLengthError(
        ICollection<RegistrationError> errors,
        string? value,
        int maximumLength,
        string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(
                new RegistrationError(
                    $"{fieldName}.Required",
                    $"El campo {fieldName} es obligatorio."));

            return;
        }

        if (value.Trim().Length > maximumLength)
        {
            errors.Add(
                new RegistrationError(
                    $"{fieldName}.TooLong",
                    $"El campo {fieldName} supera "
                    + $"los {maximumLength} caracteres."));
        }
    }

    private static string?
        ResolveCanonicalRole(string? requestedRole)
    {
        if (string.IsNullOrWhiteSpace(requestedRole))
        {
            return null;
        }

        return ApplicationRoles.All.FirstOrDefault(
            role => string.Equals(
                role,
                requestedRole.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }

    private static string GetSafeOriginalFileName(
        Microsoft.AspNetCore.Http.IFormFile file)
    {
        var suppliedName =
            (file.FileName ?? string.Empty)
            .Replace('\\', '/');

        return Path.GetFileName(suppliedName).Trim();
    }

    private static RegistrationError[]
        MapIdentityErrors(IdentityResult identityResult)
    {
        var errors = identityResult.Errors
            .Select(
                error => new RegistrationError(
                    $"Identity.{error.Code}",
                    error.Description))
            .ToArray();

        return errors.Length > 0
            ? errors
            : new[]
            {
                new RegistrationError(
                    "Identity.OperationFailed",
                    "No fue posible crear el usuario.")
            };
    }
}