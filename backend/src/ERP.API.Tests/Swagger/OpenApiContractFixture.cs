using System.Text.Json.Nodes;
using ERP.API.Tests.Support;
using ERP.Application.Common;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ERP.API.Tests.Swagger;

/// <summary>Instalación PostgreSQL y documento exclusivos de OpenApiContractTests.</summary>
public sealed class OpenApiContractFixture : IAsyncLifetime
{
    private readonly PostgreSqlTestWebAppFactory _factory = new();
    private JsonNode _document = null!;

    internal WebApplicationFactory<Program> App { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        // JwtExtensions lee estas variables antes de la configuración en memoria del factory.
        // Mismo entorno sintético que usaba la clase; no cambia entre casos.
        Environment.SetEnvironmentVariable("JWT__SECRETKEY", IntegrationTestConstants.JwtSecretKey);
        Environment.SetEnvironmentVariable("JWT__ISSUER", "ZHTechnologies");
        Environment.SetEnvironmentVariable("JWT__AUDIENCE", "ERPUsers");

        try
        {
            // InitializeAsync ya migra e instala los datos iniciales; no repetir MigrateAsync.
            await _factory.InitializeAsync();
            App = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                // Evitar los contextos singleton mutables del factory en el host compartido y
                // sus derivados. Cada scope recibe los mismos valores iniciales, independientes.
                services.RemoveAll<MutableCurrentTenant>();
                services.RemoveAll<MutableCurrentCompany>();
                services.RemoveAll<MutableCurrentUser>();
                services.RemoveAll<ICurrentTenant>();
                services.RemoveAll<ICurrentCompany>();
                services.RemoveAll<ICurrentUser>();
                services.AddScoped<ICurrentTenant, MutableCurrentTenant>();
                services.AddScoped<ICurrentCompany, MutableCurrentCompany>();
                services.AddScoped<ICurrentUser, MutableCurrentUser>();
            }));
            using var client = App.CreateClient();
            _document = JsonNode.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"))!;
        }
        catch
        {
            await _factory.DisposeAsync();
            throw;
        }
    }

    internal JsonNode CopyDocument() => _document.DeepClone();

    // El factory propietario también libera App y todos los hosts derivados.
    public Task DisposeAsync() => _factory.DisposeAsync();
}
