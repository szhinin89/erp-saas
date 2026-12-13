namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — sección <c>Integration</c> de la configuración del despliegue (operador de
/// infraestructura, nunca formularios del suscriptor). Sin la sección, o con
/// <see cref="Enabled"/>=false (valor por defecto), la integración queda cerrada y el ERP funciona
/// igual. Valores secretos (<see cref="SigningKey"/>, <see cref="PreviousSigningKey"/>) solo por el
/// mecanismo de secretos del despliegue (variables de entorno o User Secrets); nunca en archivos
/// versionados. De los clientes solo se guardan verificadores SHA-256 de sus secretos.
/// <para>
/// Indicadores, versiones y límites se leen como texto y los valida <see cref="IntegrationClientRegistry"/>
/// (un valor no convertible invalida el cliente o la integración y queda registrado, nunca se descarta en
/// silencio). Los instantes son <see cref="DateTime"/> UTC con zona (ADR-034); si el binder no puede
/// convertirlos, el registro cierra la integración. El registro enlaza la sección en cada recarga dentro de
/// su propio control de errores: un error nunca escapa de la recarga ni deja vigente la configuración anterior.
/// </para>
/// </summary>
public sealed class IntegrationOptions
{
    public const string SectionName = "Integration";

    /// <summary><c>true</c>/<c>false</c>; ausente = false.</summary>
    public string? Enabled { get; set; }

    /// <summary>Clave HS256 vigente, Base64 de al menos 32 bytes, distinta de <c>Jwt:SecretKey</c>.</summary>
    public string? SigningKey { get; set; }

    /// <summary>Clave anterior durante una rotación: solo valida tokens ya emitidos, nunca firma.</summary>
    public string? PreviousSigningKey { get; set; }

    /// <summary>Fin obligatorio de la transición: después, la clave anterior se ignora.</summary>
    public DateTime? PreviousSigningKeyNotAfterUtc { get; set; }

    /// <summary>Tenants propios de ZH: fuera del ámbito de toda identidad administrativa.</summary>
    public List<string> ProtectedTenantIds { get; set; } = [];

    /// <summary>Solicitudes de token por IP y minuto (política <c>integration-token-ip</c>). Por defecto 10.</summary>
    public string? TokenRequestsPerIpPerMinute { get; set; }

    /// <summary>
    /// Tokens EMITIDOS por identidad técnica y ventana (solo cuentan emisiones con credenciales
    /// válidas: un tercero sin el secreto no puede agotarlo). Por defecto 10.
    /// </summary>
    public string? TokenRequestsPerClientPerWindow { get; set; }

    /// <summary>
    /// Intentos FALLIDOS por par identidad técnica + IP y ventana. Agotado, ese par recibe 429 aunque
    /// las credenciales sean correctas; las demás IP de la misma identidad no se ven afectadas.
    /// Por defecto 5.
    /// </summary>
    public string? TokenFailuresPerClientAndIpPerWindow { get; set; }

    /// <summary>Duración en minutos de las dos ventanas anteriores. Por defecto 10.</summary>
    public string? TokenClientWindowMinutes { get; set; }

    public List<IntegrationClientOptions> Clients { get; set; } = [];
}

public sealed class IntegrationClientOptions
{
    /// <summary>Identificador público: minúsculas, dígitos, <c>.</c>, <c>_</c> o <c>-</c>; 3–64 caracteres.</summary>
    public string? ClientId { get; set; }

    /// <summary>Actor técnico estable (Guid no vacío, único): se persiste en CreatedBy/UpdatedBy.</summary>
    public string? ActorId { get; set; }

    /// <summary><c>true</c>/<c>false</c>; ausente = false: un cliente se habilita explícitamente.</summary>
    public string? Enabled { get; set; }

    /// <summary>Versión de credencial (≥ 1). Incrementarla revoca los tokens emitidos con la anterior.</summary>
    public string? CredentialVersion { get; set; }

    /// <summary><c>Administrative</c> o <c>Financial</c>.</summary>
    public string? Kind { get; set; }

    public List<string> Scopes { get; set; } = [];

    /// <summary><c>["*"]</c> (todos salvo protegidos y excluidos) o una lista de ids de tenant.</summary>
    public List<string> TenantScope { get; set; } = [];

    public List<string> ExcludedTenantIds { get; set; } = [];

    /// <summary><c>["*"]</c> (todas las empresas de los tenants en ámbito) o una lista de ids.</summary>
    public List<string> CompanyScope { get; set; } = [];

    /// <summary>Verificadores aceptados (varios durante una rotación del secreto).</summary>
    public List<IntegrationSecretHashOptions> SecretHashes { get; set; } = [];

    /// <summary>
    /// ZH-PLATFORM-F5-A — contexto facturador: obligatorio para <c>Financial</c> y prohibido para
    /// <c>Administrative</c>. El tenant y la empresa son los únicos de <see cref="TenantScope"/> y
    /// <see cref="CompanyScope"/>.
    /// </summary>
    public IntegrationFinanceContextOptions? Finance { get; set; }
}

/// <summary>
/// ZH-PLATFORM-F5-A — sucursal, caja y punto de emisión de la empresa facturadora de ZH. Ids explícitos
/// (nunca comodín); cada consulta comprueba en la base de datos que la sucursal es de la empresa, la caja
/// de esa sucursal y que el punto de emisión es el asociado vigente de la caja.
/// </summary>
public sealed class IntegrationFinanceContextOptions
{
    public string? BranchId { get; set; }
    public string? CashRegisterId { get; set; }
    public string? EmissionPointId { get; set; }

    /// <summary>
    /// ZH-PLATFORM-F5-B1 — identidad operativa de servicio (<c>identity_users.id</c>, tipo Service) que
    /// actúa en las operaciones financieras automatizadas. Nunca viene de la petición.
    /// </summary>
    public string? OperatorUserId { get; set; }

    internal bool IsEmpty =>
        string.IsNullOrWhiteSpace(BranchId)
        && string.IsNullOrWhiteSpace(CashRegisterId)
        && string.IsNullOrWhiteSpace(EmissionPointId)
        && string.IsNullOrWhiteSpace(OperatorUserId);
}

public sealed class IntegrationSecretHashOptions
{
    /// <summary>SHA-256 del secreto (UTF-8) en hexadecimal: 64 caracteres.</summary>
    public string? Sha256 { get; set; }

    /// <summary>Opcional, UTC con zona (<c>2026-12-12T15:00:00Z</c>): después, el verificador deja de aceptarse.</summary>
    public DateTime? NotAfterUtc { get; set; }
}
