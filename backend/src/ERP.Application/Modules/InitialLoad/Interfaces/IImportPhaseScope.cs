namespace ERP.Application.Modules.InitialLoad.Interfaces;

/// <summary>
/// Processor que reutiliza lecturas de catálogo durante una fase (validar o confirmar un lote). El
/// handler llama a <see cref="BeginPhase"/> dentro de la transacción de la fase: nada leído —ni creado
/// y luego revertido— en una fase anterior sobrevive a la siguiente.
/// </summary>
public interface IImportPhaseScope
{
    void BeginPhase();
}
