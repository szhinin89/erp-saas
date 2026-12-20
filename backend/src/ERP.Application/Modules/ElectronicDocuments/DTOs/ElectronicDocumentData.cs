namespace ERP.Application.Modules.ElectronicDocuments.DTOs;

/// <summary>
/// Modelo común e independiente de todo documento electrónico SRI. Es el único formato que
/// conoce el motor de ElectronicDocuments — lo produce el proveedor de datos del módulo dueño
/// del documento de origen (Sales, Purchases, Inventory, ...) y lo consumirán las fases
/// posteriores (generación de XML) sin volver a tocar entidades, repositorios ni DbContext
/// de ningún módulo de negocio.
///
/// Contiene únicamente tipos primitivos y records planos — cero entidades EF, cero navegación,
/// cero referencia a SalesInvoice ni a ninguna otra entidad de negocio.
///
/// Auditoría Fase 3 (justificación de por qué el contrato tiene esta forma):
/// - <see cref="Totals"/> es nullable: una Guía de Remisión (<c>ElectronicDocumentType.ShippingGuide</c>)
///   no lleva totales monetarios en el SRI — obligarla a fabricar un total de 0 sería un dato falso.
/// - <see cref="ElectronicDocumentDetailLine.Taxes"/>, <see cref="TaxSummary"/> y <see cref="Payments"/>
///   ya eran listas desde la Fase 2 — una lista vacía representa "no aplica" sin necesitar wrapper nullable.
/// - Se eliminó <c>Phone</c> de <see cref="ElectronicDocumentCounterpartyData"/>: el bloque "receptor" del
///   SRI no incluye teléfono; era un campo especulativo sin respaldo en ningún documento electrónico real.
/// - <see cref="ElectronicDocumentIssuerData.TaxRegime"/> es nullable: solo aplica a contribuyentes RIMPE,
///   y ya viene resuelto por el proveedor como el texto fijo exacto exigido por el SRI — nunca un código.
/// </summary>
public sealed record ElectronicDocumentData(
    ElectronicDocumentEmissionContext Emission,
    ElectronicDocumentIssuerData Issuer,
    ElectronicDocumentCounterpartyData Counterparty,
    IReadOnlyList<ElectronicDocumentDetailLine> Details,
    IReadOnlyList<ElectronicDocumentTaxSummary> TaxSummary,
    ElectronicDocumentTotals? Totals,
    IReadOnlyList<ElectronicDocumentPayment> Payments,
    IReadOnlyList<ElectronicDocumentAdditionalField> AdditionalInfo,
    /// <summary>
    /// Motivo de la modificación (SRI "motivo") — obligatorio para Nota de Crédito/Débito,
    /// <c>null</c> para el resto de tipos de documento (Factura, Guía de Remisión, ...). Campo
    /// opcional añadido de forma aditiva (P0-01 Fase 8/10): no rompe ningún productor existente
    /// (SalesInvoiceElectronicDocumentDataProvider sigue construyendo el record por nombre, sin
    /// pasar este parámetro).
    /// </summary>
    string? Reason = null,
    /// <summary>
    /// Referencia al comprobante modificado (SRI "codDocModificado"/"numDocModificado"/
    /// "fechaEmisionDocSustento") — obligatorio para Nota de Crédito/Débito, <c>null</c> para el
    /// resto. Mismo criterio aditivo que <see cref="Reason"/>.
    /// </summary>
    ElectronicDocumentModifiedReference? ModifiedDocument = null
);

/// <summary>Comprobante que la Nota de Crédito/Débito modifica — nunca se recalcula, se copia
/// tal cual del documento original ya autorizado.</summary>
public sealed record ElectronicDocumentModifiedReference(
    /// <summary>Código de tipo de comprobante SRI del documento original (p.ej. "01" = Factura).</summary>
    string DocTypeCode,
    /// <summary>Número del documento original, formato "EST-PTO-SECUENCIAL".</summary>
    string Number,
    /// <summary>Fecha de negocio (ZH-TEMPORAL-CONTRACT-02) — se formatea directo, sin DateTime.</summary>
    DateOnly IssueDate
);

/// <summary>Establecimiento, punto de emisión, secuencial y ambiente — contexto de emisión SRI.</summary>
public sealed record ElectronicDocumentEmissionContext(
    string Environment,
    string EmissionType,
    /// <summary>Código de tipo de comprobante SRI (tabla <c>sri_doc_types</c>, p.ej. "01" = Factura).
    /// Lo resuelve y valida el proveedor de datos contra el catálogo — el XmlBuilder nunca lo hardcodea.</summary>
    string DocTypeCode,
    string Establishment,
    /// <summary>Dirección del establecimiento emisor (dirEstablecimiento) — puede diferir de la matriz.</summary>
    string EstablishmentAddress,
    string EmissionPoint,
    string Sequential,
    /// <summary>Fecha de emisión = fecha de negocio (ZH-TEMPORAL-CONTRACT-02); "ddMMyyyy"/"dd/MM/yyyy" directo desde DateOnly.</summary>
    DateOnly IssueDate
);

/// <summary>Empresa emisora del comprobante.</summary>
public sealed record ElectronicDocumentIssuerData(
    string TaxId,
    string LegalName,
    string? TradeName,
    /// <summary>Dirección del establecimiento matriz (dirMatriz) — distinta de la del establecimiento emisor.</summary>
    string MatrixAddress,
    /// <summary>Texto fijo "CONTRIBUYENTE RÉGIMEN RIMPE" ya resuelto por el proveedor — nulo para
    /// contribuyentes de régimen general o especial (no aplica). El XmlBuilder solo decide si
    /// incluye el elemento; nunca traduce códigos de régimen.</summary>
    string? TaxRegime,
    bool IsAccountingRequired,
    /// <summary>contribuyenteEspecial — número de resolución copiado tal cual de
    /// <c>Company.SpecialTaxpayerNo</c>; <c>null</c> si no aplica (el elemento SRI se omite). Fuente
    /// única para los tres tipos (Factura, Nota de crédito y Retención: "Obligatorio cuando
    /// corresponda", Ficha Técnica Offline, Anexos 3 y 1); cada builder lo ubica según su XSD.</summary>
    string? SpecialTaxpayerNumber = null,
    /// <summary>agenteRetencion (Anexo 21) — número de resolución ya evaluado contra la fecha de
    /// emisión (<c>Company.RetentionAgentResolutionFor</c>); <c>null</c> si no aplica y el elemento
    /// se omite. Aplica a todos los tipos; va en <c>infoTributaria</c>.</summary>
    string? RetentionAgentResolutionNumber = null,
    /// <summary>Gran Contribuyente (Anexo 24) — resolución ya evaluada contra la fecha de emisión;
    /// <c>null</c> si no aplica. Solo la consume su contributor de <c>infoAdicional</c>, que decide
    /// los tipos aplicables (venta, NC, ND); los builders no la leen.</summary>
    string? LargeTaxpayerResolutionNumber = null
);

/// <summary>Cliente/receptor del comprobante — identificación y dirección.</summary>
public sealed record ElectronicDocumentCounterpartyData(
    string IdentificationType,
    string IdentificationNumber,
    string LegalName,
    string? Address,
    string? Email
);

/// <summary>
/// Línea de detalle del comprobante con sus impuestos asociados. ADR-053 etapa 5: todos los importes
/// son los declarados y persistidos de la línea — <see cref="Discount"/> el descuento real y
/// <see cref="PriceTotalWithoutTax"/> el precio total sin impuestos neto de descuento
/// (precioTotalSinImpuesto); el generador XML no los recalcula.
/// </summary>
public sealed record ElectronicDocumentDetailLine(
    string Code,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount,
    decimal PriceTotalWithoutTax,
    IReadOnlyList<ElectronicDocumentDetailTax> Taxes,
    IReadOnlyList<ElectronicDocumentAdditionalField>? AdditionalDetails = null
);

/// <summary>Impuesto de una línea: <see cref="TaxableBase"/> es la base declarada de ese impuesto
/// (IVA = base + ICE; IRBPNR específico = unidades; ICE = base comercial).</summary>
public sealed record ElectronicDocumentDetailTax(
    string TaxCode,
    string TaxPercentageCode,
    decimal TaxableBase,
    decimal TaxRate,
    decimal TaxAmount
);

/// <summary>Resumen de impuestos agregado a nivel de documento (no por línea).</summary>
public sealed record ElectronicDocumentTaxSummary(
    string TaxCode,
    string TaxPercentageCode,
    decimal TaxableBase,
    decimal TaxAmount
);

/// <summary><see cref="TotalWithoutTaxes"/> = Σ precio total sin impuestos (totalSinImpuestos).</summary>
public sealed record ElectronicDocumentTotals(
    decimal TotalWithoutTaxes,
    decimal TotalDiscount,
    decimal TotalTax,
    decimal GrandTotal,
    string CurrencyCode
);

/// <summary>Forma de pago SRI — un documento puede declarar más de una.</summary>
public sealed record ElectronicDocumentPayment(
    string PaymentMethodCode,
    decimal Amount,
    int? Term,
    string? TimeUnit
);

/// <summary>Campo adicional libre (información adicional del comprobante SRI).</summary>
public sealed record ElectronicDocumentAdditionalField(string Name, string Value);
