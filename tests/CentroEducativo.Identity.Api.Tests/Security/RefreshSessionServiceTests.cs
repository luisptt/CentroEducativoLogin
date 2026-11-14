
using CentroEducativo.Identity.Api.Application.Abstractions.Authentication;
using CentroEducativo.Identity.Api.Domain.Entities;
using CentroEducativo.Identity.Api.Infrastructure.Persistence;
using CentroEducativo.Identity.Api.Infrastructure.Security.Jwt;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CentroEducativo.Identity.Api.Tests.Security;

public sealed class RefreshSessionServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RenewAsync_TokenVacio_DebeRechazar(
        string? token)
    {
        using var fixture = new TestFixture();

        var result = await fixture.Service.RenewAsync(
            token,
            CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(fixture.Database.RefreshTokens);
    }

    [Fact]
    public async Task RenewAsync_TokenMuyLargo_DebeRechazar()
    {
        using var fixture = new TestFixture();

        var token = new string('A', 513);

        var result = await fixture.Service.RenewAsync(
            token,
            CancellationToken.None);

        Assert.Null(result);
        Assert.Empty(fixture.Database.RefreshTokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RevokeAsync_TokenVacio_NoDebeModificarDatos(
        string? token)
    {
        using var fixture = new TestFixture();

        await fixture.Service.RevokeAsync(
            token,
            CancellationToken.None);

        Assert.Empty(fixture.Database.RefreshTokens);
    }

    [Fact]
    public async Task RevokeAsync_TokenMuyLargo_NoDebeModificarDatos()
    {
        using var fixture = new TestFixture();

        await fixture.Service.RevokeAsync(
            new string('A', 513),
            CancellationToken.None);

        Assert.Empty(fixture.Database.RefreshTokens);
    }

    private sealed class TestFixture : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly IServiceScope _scope;

        public IRefreshSessionService Service { get; }

        public ApplicationDbContext Database { get; }

        public TestFixture()
        {
            var services = new ServiceCollection();

            services.AddLogging();

            services.AddDbContext<ApplicationDbContext>(
                options => options.UseInMemoryDatabase(
                    $"RefreshSessionTests-{Guid.NewGuid():N}"));

            services
                .AddIdentityCore<ApplicationUser>()
                .AddRoles<IdentityRole<Guid>>()
                .AddEntityFrameworkStores<ApplicationDbContext>();

            services.AddSingleton<TimeProvider>(
                TimeProvider.System);

            services.Configure<JwtOptions>(options =>
            {
                options.Issuer =
                    "CentroEducativo.Identity.Api";

                options.Audience =
                    "CentroEducativo.Angular";

                options.SigningKey =
                    Convert.ToBase64String(
                        Enumerable.Repeat(
                            (byte)0x5A,
                            64).ToArray());

                options.AccessTokenMinutes = 10;
                options.RefreshTokenDays = 7;
            });

            services.AddScoped<
                IAuthenticationTokenService,
                JwtAuthenticationTokenService>();

            services.AddScoped<
                IRefreshSessionService,
                RefreshSessionService>();

            _provider = services.BuildServiceProvider();
            _scope = _provider.CreateScope();

            Service = _scope.ServiceProvider
                .GetRequiredService<IRefreshSessionService>();

            Database = _scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();
        }

        public void Dispose()
        {
            _scope.Dispose();
            _provider.Dispose();
        }
    }
}
