using ERP.Domain.Modules.Items.Entities;
using ERP.Domain.Modules.Purchases.Entities;

namespace ERP.Infrastructure.Tests;

/// <summary>
/// ADR-054 — criterio explícito de participación en inventario para las compras que las pruebas
/// confirman directamente con <see cref="PurchaseInvoice.Confirm"/> (el caso de uso lo toma de
/// <c>Item.ParticipatesInInventory</c>). Cada prueba declara qué ítems entran al inventario.
/// </summary>
internal static class PurchaseConfirmationTestScope
{
    /// <summary>Todos los ítems de las líneas entran al inventario (mercaderías).</summary>
    public static IReadOnlySet<Guid> AllLineItems(PurchaseInvoice invoice) =>
        invoice.Lines.Where(l => l.ItemId.HasValue).Select(l => l.ItemId!.Value).ToHashSet();

    /// <summary>Los ítems de las líneas entran al inventario salvo los clasificados como servicio.</summary>
    public static IReadOnlySet<Guid> NonServiceLineItems(
        PurchaseInvoice invoice,
        IReadOnlyDictionary<Guid, ItemNature> natures
    ) =>
        invoice.Lines
            .Where(l => l.ItemId is { } id && !(natures.TryGetValue(id, out var n) && n == ItemNature.Service))
            .Select(l => l.ItemId!.Value)
            .ToHashSet();
}
