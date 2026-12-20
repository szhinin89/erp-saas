using ERP.Application.Common.Interfaces;
using ERP.Application.Modules.Labels;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Company.Interfaces;
using SkiaSharp;

namespace ERP.Infrastructure.Labels;

/// <summary>
/// Logotipo de la marca oficial (<see cref="ICompanyBrandingResolver"/>) leído del almacenamiento autorizado.
/// Solo lee la cabecera de la imagen para conocer sus píxeles; el renderer valida y decodifica.
/// </summary>
public sealed class LabelCompanyLogoSource(ICompanyBrandingResolver branding, IFileStorage storage) : ILabelLogoSource
{
    public async Task<LabelLogo?> GetAsync(Guid tenantId, Guid companyId, CancellationToken ct)
    {
        var settings = await branding.GetAsync(tenantId, companyId, ct);
        if (settings.LogoStoragePath is not { } path)
            return null;
        var stream = await storage.GetAsync(path, ct);
        if (stream is null)
            return null;
        byte[] content;
        await using (stream)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81_920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > QuestPdfLabelRenderer.MaximumBytes)
                    throw new DomainRuleViolationException("El logotipo de etiquetas excede el límite de recursos.");
                buffer.Write(chunk, 0, read);
            }
            content = buffer.ToArray();
        }
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width < 1 || codec.Info.Height < 1)
            throw new DomainRuleViolationException("El logotipo de la empresa no es una imagen válida.");
        return new LabelLogo(content, codec.Info.Width, codec.Info.Height);
    }
}
