using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using QuestPDF.Fluent;
using System.Runtime.ExceptionServices;

namespace ERP.Infrastructure.Labels;

/// <summary>Adaptador físico de Labels. No cambia la licencia ni la inicialización global de fuentes.</summary>
public sealed class QuestPdfLabelRenderer(TimeProvider? timeProvider = null) : ILabelPdfRenderer
{
    internal const int MaximumBytes = 20_000_000;
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);

    public byte[] Render(LabelComposition composition, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(composition);
        var clock = timeProvider ?? TimeProvider.System;
        var started = clock.GetTimestamp();
        void Check()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(started) >= Budget)
                throw new TimeoutException("La generación PDF de etiquetas excedió 30 segundos.");
        }
        Check();
        if (composition.PageWidthMm is < 10 or > 500 || composition.PageHeightMm is < 10 or > 500 ||
            composition.LabelCount is < 1 or > 1000 || composition.Pages.Count is < 1 or > 1000 ||
            composition.Pages.Sum(p => p.Labels.Count) != composition.LabelCount ||
            composition.Pages.Any(p => p.Labels.Count == 0))
            throw new DomainRuleViolationException("Composición PDF de etiquetas inválida.");

        var document = Document.Create(document =>
        {
            foreach (var page in composition.Pages)
            {
                Check();
                document.Page(p =>
                {
                    p.Size(Points(composition.PageWidthMm), Points(composition.PageHeightMm));
                    p.Margin(0);
                    // El viewport y el contenedor tienen exactamente las mismas dimensiones en puntos.
                    p.Content().Width(Points(composition.PageWidthMm)).Height(Points(composition.PageHeightMm))
                        .Svg(_ => LabelPageSvg.Create(composition, page, Check));
                });
            }
        });
        // 2025.4.0 no acepta CancellationToken y almacena el PDF nativo antes de copiar al stream.
        // No Task.Run/WaitAsync: no se devuelve mientras continúa una generación en segundo plano.
        using var output = new LabelPdfOutputStream(Check);
        try { document.GeneratePdf(output); }
        catch (Exception exception)
        {
            // QuestPDF puede envolver una excepción lanzada desde el callback gráfico.
            Check();
            for (Exception? inner = exception; inner is not null; inner = inner.InnerException)
                if (inner is DomainRuleViolationException)
                    ExceptionDispatchInfo.Capture(inner).Throw();
            throw;
        }
        Check();
        return output.ToArray();
    }

    internal static float Points(decimal mm) => (float)(mm * 72m / 25.4m);
}

/// <summary>Límite de salida, no de la memoria interna de QuestPDF.</summary>
internal sealed class LabelPdfOutputStream(Action check) : Stream
{
    private readonly MemoryStream storage = new();
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => storage.Length;
    public override long Position { get => storage.Position; set => throw new NotSupportedException(); }
    public byte[] ToArray() => storage.ToArray();
    public override void Flush() => check();
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        check();
        if (Position + buffer.Length > QuestPdfLabelRenderer.MaximumBytes)
            throw new DomainRuleViolationException("El PDF de etiquetas excede 20 MB.");
        storage.Write(buffer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) storage.Dispose();
        base.Dispose(disposing);
    }
}
