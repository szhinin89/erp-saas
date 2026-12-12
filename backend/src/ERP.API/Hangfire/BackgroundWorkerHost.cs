using ERP.API.Hosting;
using Microsoft.Extensions.Options;

namespace ERP.API.Hangfire;

/// <summary>
/// The same executable can host only workers, without creating an HTTP server. Composition comes
/// exclusively from <see cref="ErpHostRegistration"/> plus the Background Processing catalog.
/// </summary>
public static class BackgroundWorkerHost
{
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddErpConfigurationSources(builder.Environment.EnvironmentName, args);
        builder.Services.AddErpHostCore(builder.Configuration, builder.Environment);
        builder.Services.AddErpBackgroundProcessing(builder.Configuration);
        var host = builder.Build();
        if (host.Services.GetRequiredService<IOptions<HangfireOptions>>().Value.Server.Enabled != true)
            throw new InvalidOperationException("Worker host requires Hangfire:Server:Enabled=true.");

        // ZH-PLATFORM-F3 — misma modalidad efectiva que la API (configuración + marca persistente). Los
        // procesos internos del worker nunca se restringen comercialmente; la modalidad solo se valida.
        using (var scope = host.Services.CreateScope())
            scope
                .ServiceProvider.GetRequiredService<ERP.Infrastructure.CommercialEntitlements.DeploymentModeGuard>()
                .EnsureAsync("worker")
                .GetAwaiter()
                .GetResult();
        return host;
    }
}
