using System.Collections.Concurrent;
using System.Security.Cryptography;
using ERP.Application.Modules.Integration.Security;
using ERP.Infrastructure.Integration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ERP.Infrastructure.Tests.Security;

/// <summary>Captura los mensajes ya formateados de todas las categorías.</summary>
internal sealed class CapturingLoggerFactory : ILoggerFactory
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(Messages);

    public void AddProvider(ILoggerProvider provider) { }

    public void Dispose() { }

    public string All => string.Join("\n", Messages);

    private sealed class Logger(ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => sink.Enqueue($"{eventId.Id}|{formatter(state, exception)}");
    }
}

internal static class IntegrationSecurityTestData
{
    public const string HumanJwtKey = "ZH-Technologies-ERP-IntegrationTests-SecretKey-32chars-min!!";
    public static readonly byte[] SigningKeyBytes = SHA256.HashData("infra-tests-signing-key"u8);
    public static readonly byte[] PreviousKeyBytes = SHA256.HashData("infra-tests-previous-key"u8);
    public static readonly Guid ProtectedTenant = Guid.Parse("11111111-0000-4000-8000-0000000000f0");
    public static readonly Guid ActorId = Guid.Parse("11111111-0000-4000-8000-00000000a001");
    public const string ClientId = "zh-platform-admin";
    public const string Secret = "zhis_infra-tests-admin-secret-0123456789abcdefghijklmnop";

    public static IntegrationOptions ValidOptions(Action<IntegrationClientOptions>? client = null)
    {
        var c = Client(ClientId, ActorId, Secret);
        client?.Invoke(c);
        return new IntegrationOptions
        {
            Enabled = "true",
            SigningKey = Convert.ToBase64String(SigningKeyBytes),
            ProtectedTenantIds = [ProtectedTenant.ToString()],
            Clients = [c],
        };
    }

    public static IntegrationClientOptions Client(string clientId, Guid actorId, string secret) =>
        new()
        {
            ClientId = clientId,
            ActorId = actorId.ToString(),
            Enabled = "true",
            CredentialVersion = "1",
            Kind = "Administrative",
            Scopes = [.. IntegrationScopes.Administrative],
            TenantScope = ["*"],
            CompanyScope = ["*"],
            SecretHashes = [new() { Sha256 = IntegrationCredentialGenerator.ComputeVerifier(secret) }],
        };

    /// <summary>Registro sobre la configuración real (enlace y recarga verdaderos) a partir de opciones tipadas.</summary>
    public static (IntegrationClientRegistry Registry, MutableConfigurationProvider Monitor, CapturingLoggerFactory Logs)
        Registry(IntegrationOptions options) => RealRegistry(Flatten(options));

    /// <summary>Opciones tipadas → claves planas de configuración (más la clave humana).</summary>
    public static Dictionary<string, string?> Flatten(IntegrationOptions o)
    {
        var s = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Jwt:SecretKey"] = HumanJwtKey,
            ["Integration:Enabled"] = o.Enabled,
            ["Integration:SigningKey"] = o.SigningKey,
            ["Integration:PreviousSigningKey"] = o.PreviousSigningKey,
            ["Integration:PreviousSigningKeyNotAfterUtc"] = InstantText(o.PreviousSigningKeyNotAfterUtc),
            ["Integration:TokenRequestsPerIpPerMinute"] = o.TokenRequestsPerIpPerMinute,
            ["Integration:TokenRequestsPerClientPerWindow"] = o.TokenRequestsPerClientPerWindow,
            ["Integration:TokenFailuresPerClientAndIpPerWindow"] = o.TokenFailuresPerClientAndIpPerWindow,
            ["Integration:TokenClientWindowMinutes"] = o.TokenClientWindowMinutes,
        };
        AddList(s, "Integration:ProtectedTenantIds", o.ProtectedTenantIds);
        for (var c = 0; c < o.Clients.Count; c++)
        {
            var client = o.Clients[c];
            var p = "Integration:Clients:" + c;
            s[p + ":ClientId"] = client.ClientId;
            s[p + ":ActorId"] = client.ActorId;
            s[p + ":Enabled"] = client.Enabled;
            s[p + ":CredentialVersion"] = client.CredentialVersion;
            s[p + ":Kind"] = client.Kind;
            AddList(s, p + ":Scopes", client.Scopes);
            AddList(s, p + ":TenantScope", client.TenantScope);
            AddList(s, p + ":ExcludedTenantIds", client.ExcludedTenantIds);
            AddList(s, p + ":CompanyScope", client.CompanyScope);
            if (client.Finance is not null)
            {
                s[p + ":Finance:BranchId"] = client.Finance.BranchId;
                s[p + ":Finance:CashRegisterId"] = client.Finance.CashRegisterId;
                s[p + ":Finance:EmissionPointId"] = client.Finance.EmissionPointId;
                s[p + ":Finance:OperatorUserId"] = client.Finance.OperatorUserId;
            }
            for (var h = 0; h < client.SecretHashes.Count; h++)
            {
                s[p + ":SecretHashes:" + h + ":Sha256"] = client.SecretHashes[h].Sha256;
                s[p + ":SecretHashes:" + h + ":NotAfterUtc"] = InstantText(client.SecretHashes[h].NotAfterUtc);
            }
        }
        return s;
    }

    private static string? InstantText(DateTime? value) =>
        value?.ToString("O", System.Globalization.CultureInfo.InvariantCulture);

    private static void AddList(Dictionary<string, string?> settings, string prefix, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
            settings[prefix + ":" + i] = values[i];
    }

    /// <summary>Recarga real con opciones tipadas.</summary>
    public static void Set(this MutableConfigurationProvider provider, IntegrationOptions options) =>
        provider.Replace(Flatten(options));

    /// <summary>Configuración plana válida (un cliente administrativo comodín) más la clave humana.</summary>
    public static Dictionary<string, string?> Settings(Action<Dictionary<string, string?>>? mutate = null)
    {
        var s = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Jwt:SecretKey"] = HumanJwtKey,
            ["Integration:Enabled"] = "true",
            ["Integration:SigningKey"] = Convert.ToBase64String(SigningKeyBytes),
            ["Integration:ProtectedTenantIds:0"] = ProtectedTenant.ToString(),
            ["Integration:Clients:0:ClientId"] = ClientId,
            ["Integration:Clients:0:ActorId"] = ActorId.ToString(),
            ["Integration:Clients:0:Enabled"] = "true",
            ["Integration:Clients:0:CredentialVersion"] = "1",
            ["Integration:Clients:0:Kind"] = "Administrative",
            ["Integration:Clients:0:TenantScope:0"] = "*",
            ["Integration:Clients:0:CompanyScope:0"] = "*",
            ["Integration:Clients:0:SecretHashes:0:Sha256"] = IntegrationCredentialGenerator.ComputeVerifier(Secret),
        };
        for (var i = 0; i < IntegrationScopes.Administrative.Count; i++)
            s[$"Integration:Clients:0:Scopes:{i}"] = IntegrationScopes.Administrative[i];
        mutate?.Invoke(s);
        return s;
    }

    /// <summary>
    /// Registro con el binder y la recarga REALES de la configuración sobre un proveedor
    /// mutable: <see cref="MutableConfigurationProvider.Replace"/> dispara una recarga verdadera.
    /// </summary>
    public static (IntegrationClientRegistry Registry, MutableConfigurationProvider Provider, CapturingLoggerFactory Logs)
        RealRegistry(Dictionary<string, string?> settings)
    {
        var source = new MutableConfigurationSource();
        var configuration = new ConfigurationBuilder().Add(source).Build();
        source.Provider.Replace(settings);
        var logs = new CapturingLoggerFactory();
        var registry = new IntegrationClientRegistry(configuration, logs);
        return (registry, source.Provider, logs);
    }
}

internal sealed class MutableConfigurationSource : IConfigurationSource
{
    public MutableConfigurationProvider Provider { get; } = new();

    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider;
}

/// <summary>Proveedor cuyo contenido completo se sustituye y notifica una recarga real.</summary>
internal sealed class MutableConfigurationProvider : ConfigurationProvider
{
    public void Replace(IDictionary<string, string?> data)
    {
        Data = new Dictionary<string, string?>(data, StringComparer.OrdinalIgnoreCase);
        OnReload();
    }
}
