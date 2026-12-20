namespace ERP.Application.Modules.InitialLoad.Processors;

/// <summary>
/// Nombres de columna (encabezado, fila 1) de la plantilla Excel de CxC Inicial — SSOT compartida
/// entre <c>InitialReceivableImportProcessor</c> y <c>ClosedXmlInitialReceivableImportSheetReader</c>.
/// IL-5A: una fila = un documento pendiente de un cliente al corte. El cliente se identifica igual
/// que en la Carga Inicial de Clientes (tipo + número SRI); la sucursal es la activa del lote.
/// </summary>
public static class InitialReceivableImportColumns
{
    public const string IdentificationType = OpeningBalanceImportColumns.IdentificationType;
    public const string IdentificationNumber = OpeningBalanceImportColumns.IdentificationNumber;
    public const string DocumentNumber = OpeningBalanceImportColumns.DocumentNumber;
    public const string IssueDate = OpeningBalanceImportColumns.IssueDate;
    public const string DueDate = OpeningBalanceImportColumns.DueDate;
    public const string Balance = OpeningBalanceImportColumns.Balance;
    public const string Currency = OpeningBalanceImportColumns.Currency;
    public const string CutoffDate = OpeningBalanceImportColumns.CutoffDate;

    public static readonly IReadOnlyList<string> All =
    [
        IdentificationType,
        IdentificationNumber,
        DocumentNumber,
        IssueDate,
        DueDate,
        Balance,
        Currency,
        CutoffDate,
    ];
}
