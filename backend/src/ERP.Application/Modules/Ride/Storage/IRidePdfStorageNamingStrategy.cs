using ERP.Domain.Modules.Ride.Enums;

namespace ERP.Application.Modules.Ride.Storage;

/// <summary>
/// Convención de ruta del PDF en <c>IFileStorage</c> (ADR-025 §15) — mismo estilo de
/// segmentación que <c>ElectronicDocumentStorageNamingStrategy</c> (tenant primero). La versión
/// recibida identifica el archivo. RidePipeline entrega su fingerprint físico completo; el
/// parámetro conserva el nombre histórico templateVersion para los consumidores existentes.
/// </summary>
public interface IRidePdfStorageNamingStrategy
{
    string BuildRelativePath(
        Guid tenantId,
        RideDocumentType documentType,
        Guid electronicDocumentId,
        string templateVersion
    );
}
