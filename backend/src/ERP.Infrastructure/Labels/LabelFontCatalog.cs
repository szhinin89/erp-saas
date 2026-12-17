using ERP.Application.Modules.Labels;
namespace ERP.Infrastructure.Labels;

/// <summary>Familias instaladas que el renderizador puede dibujar como contornos en normal y negrita.</summary>
public sealed class LabelFontCatalog : ILabelFontCatalog
{
    public IReadOnlyCollection<string> Families => LabelTypeface.Families;
}
