using ERP.Application;
using ERP.Application.Common;
using ERP.Application.Setup;
using ERP.Application.Setup.CreateInitialAdmin;
using ERP.Domain.CommercialEntitlements;
using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Seeding.Global;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ERP.Infrastructure.Tests.Setup;

/// <summary>
/// ZH-PLATFORM-F4-A (decisión del propietario, opción 2) — en ManagedSaaS el First Run NO tiene bypass:
/// su tenant nuevo no tiene proyección publicada ni puede figurar como exento, así que la empresa
/// automática se rechaza con <c>COMMERCIAL_LIMIT_UNAVAILABLE</c> y la instalación se revierte completa
/// (sin tenant, empresa, sucursal, usuario, rol global ni membresía; el token sigue vigente). El
/// procedimiento soportado es instalar en Standalone y pasar después a ManagedSaaS (security.md).
/// DI, EF, aprovisionamiento y pipeline MediatR reales sobre PostgreSQL desechable.
/// </summary>
[Collection("FirstRunPostgreSql")]
[Trait("Category", "PostgreSql")]
public sealed class FirstRunCommercialLimitsPostgreSqlTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine").WithDatabase("first_run_f4a_isolated")
        .WithUsername("synthetic_f4a_owner").WithPassword("SyntheticF4aContainer1!").Build();

    private string ConnectionString => new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
        { Pooling = false }.ConnectionString;

    public Task InitializeAsync() => _postgres.StartAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    [Fact]
    public async Task ManagedSaaS_sin_derechos_rechaza_el_First_Run_y_lo_revierte_completo()
    {
        using var output = new StringWriter();
        var originalOutput = Console.Out;
        Console.SetOut(output); // El token sintético nunca se expone, ni siquiera si falla una aserción.
        try
        {
            await using var provider = Provider();
            await using (var scope = provider.CreateAsyncScope())
            {
                await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Database.MigrateAsync();
                await scope.ServiceProvider.GetRequiredService<IGlobalBootstrapOrchestrator>().RunAsync();
            }
            await using (var scope = provider.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<IFirstRunSetupService>().EnsureSetupTokenAsync();

            var token = output.ToString()
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Single(line => line.Length == SetupTokenCrypto.RawTokenByteLength * 2 && line.All(Uri.IsHexDigit));
            output.GetStringBuilder().Clear();
            var before = await CountsAsync();

            Result<string> result;
            await using (var scope = provider.CreateAsyncScope())
                result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                    new CreateInitialAdminCommand(
                        "synthetic.f4a.owner",
                        "Synthetic",
                        "Owner",
                        "f4a.owner@example.invalid",
                        "SyntheticInstall1!",
                        token
                    )
                );

            Assert.False(result.IsSuccess);
            Assert.Equal(CommercialLimitExceededException.UnavailableCode, result.Code);
            Assert.Equal(before, await CountsAsync());
            Assert.Equal(new long[] { 0, 0, 0, 0, 0, 0, 0 }, await CountsAsync());

            await using (var scope = provider.CreateAsyncScope())
            {
                var state = await scope.ServiceProvider.GetRequiredService<ISystemSetupRepository>().GetAsync();
                Assert.NotNull(state);
                Assert.False(state.IsInitialized);
                Assert.True(state.HasActiveSetupToken(DateTime.UtcNow), "un rechazo no consume el token");
            }
        }
        finally
        {
            output.GetStringBuilder().Clear();
            Console.SetOut(originalOutput);
        }
    }

    private ServiceProvider Provider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = ConnectionString,
                    ["InstallData:Enabled"] = "false",
                    ["Snowflake:WorkerId"] = "18",
                    ["Erp:DeploymentMode"] = "ManagedSaaS",
                    ["CommercialEntitlements:ContingencyHours"] = "72",
                }
            )
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging(logging => logging.ClearProviders());
        services.AddDistributedMemoryCache();
        services.AddSingleton<IHostApplicationLifetime, NoopLifetime>();
        services.AddInfrastructure(config);
        services.AddApplication();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Tenants, empresas, sucursales, bodegas, usuarios, roles globales y membresías.</summary>
    private async Task<long[]> CountsAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT (SELECT count(*) FROM tenants), (SELECT count(*) FROM company), (SELECT count(*) FROM branches),
                   (SELECT count(*) FROM warehouses), (SELECT count(*) FROM identity_users),
                   (SELECT count(*) FROM access.global_user_roles), (SELECT count(*) FROM company_user_memberships)
            """,
            connection
        );
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return Enumerable.Range(0, 7).Select(reader.GetInt64).ToArray();
    }

    private sealed class NoopLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() { }
    }
}
