using ERP.Infrastructure.Persistence;
using ERP.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP.API.Tests.Hangfire;

/// <summary>
/// ZH-PLATFORM-F3 — el worker valida la modalidad de despliegue (<c>DeploymentModeGuard</c>) contra el
/// esquema ERP, pero nunca lo migra. Las pruebas que construyen el worker preparan aquí, desde el
/// fixture, la base desechable con la baseline oficial antes de construirlo.
/// </summary>
internal static class WorkerTestDatabase
{
    public static async Task MigrateAsync(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
        services.AddScoped<ERP.Application.Common.ICurrentTenant, CurrentTenantService>();
        services.AddScoped<ERP.Application.Common.ICurrentCompany, CurrentCompanyService>();
        services.AddSingleton<MediatR.IPublisher, NoOpPublisher>();
        services.AddDbContext<ErpDbContext>(o => o.UseNpgsql(connectionString));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Database.MigrateAsync();
    }

    public static async Task<object?> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new Npgsql.NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private sealed class NoOpPublisher : MediatR.IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : MediatR.INotification => Task.CompletedTask;
    }
}
