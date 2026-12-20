namespace ERP.Application.Modules.Labels;

/// <summary>Salida efímera del modelo gráfico aprobado. No resuelve ni recompone datos.</summary>
public interface ILabelPdfRenderer
{
    /// <summary>
    /// Genera hasta 20 MB con presupuesto de 30 segundos. La cancelación es cooperativa:
    /// una llamada nativa en curso debe terminar antes de devolver el control; no deja tareas huérfanas.
    /// </summary>
    byte[] Render(LabelComposition composition, CancellationToken cancellationToken = default);
}
