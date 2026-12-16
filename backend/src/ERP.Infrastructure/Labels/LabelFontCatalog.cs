using ERP.Application.Modules.Labels;
using SkiaSharp;
namespace ERP.Infrastructure.Labels;

public sealed class LabelFontCatalog : ILabelFontCatalog
{
    public IReadOnlyCollection<string> Families { get; } = SKFontManager.Default.FontFamilies.ToArray();
}
