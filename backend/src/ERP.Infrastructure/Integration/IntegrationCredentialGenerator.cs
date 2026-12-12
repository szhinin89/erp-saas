using System.Security.Cryptography;
using System.Text;

namespace ERP.Infrastructure.Integration;

/// <summary>
/// ZH-PLATFORM-F2 — generación de material de integración con el generador criptográfico del sistema
/// (<see cref="RandomNumberGenerator"/>), para el operador del despliegue
/// (<c>dotnet ERP.API.dll integration-generate-credentials</c>). El secreto se muestra una única vez y
/// se entrega a Platform por el canal de secretos; en la configuración del ERP solo va su verificador.
/// </summary>
public static class IntegrationCredentialGenerator
{
    public const string SecretPrefix = "zhis_";

    /// <summary>Secreto de cliente de 256 bits (Base64 URL) y su verificador SHA-256 en hexadecimal.</summary>
    public static (string Secret, string Sha256Hex) NewClientSecret()
    {
        var secret = SecretPrefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        return (secret, ComputeVerifier(secret));
    }

    /// <summary>Clave de firma HS256 de 256 bits en Base64 (valor de <c>Integration:SigningKey</c>).</summary>
    public static string NewSigningKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>Verificador que se configura en <c>SecretHashes[].Sha256</c>.</summary>
    public static string ComputeVerifier(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
