using ERP.Domain.Common;
using ERP.Domain.Modules.Labels.Services;
using ERP.Domain.Exceptions;
using ERP.Domain.Modules.Labels.ValueObjects;

namespace ERP.Domain.Modules.Labels.Entities;

/// <summary>Formato físico de papel/rollo por empresa, independiente de la plantilla.</summary>
public sealed class LabelPaperFormat : AuditableEntity, ICompanyOperationalEntity
{
    public Guid CompanyId { get; private set; }
    public string Name { get; private set; } = null!;
    public string NormalizedName { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
    public bool IsRoll { get; private set; }
    public decimal WidthMm { get; private set; }
    public decimal HeightMm { get; private set; }
    public decimal LeftMm { get; private set; }
    public decimal TopMm { get; private set; }
    public decimal RightMm { get; private set; }
    public decimal BottomMm { get; private set; }
    public int Columns { get; private set; }
    public int Rows { get; private set; }
    public decimal GapXMm { get; private set; }
    public decimal GapYMm { get; private set; }

    private LabelPaperFormat() { }

    public static LabelPaperFormat Create(Guid tenantId, Guid companyId, string name,
        bool isRoll, decimal width, decimal height, decimal left, decimal top, decimal right,
        decimal bottom, int columns, int rows, decimal gapX, decimal gapY, Guid actor)
    {
        EnsureId(tenantId);
        EnsureId(companyId);
        EnsureId(actor);
        var paper = new LabelPaperFormat { TenantId = tenantId, CompanyId = companyId };
        paper.Apply(name, isRoll, width, height, left, top, right, bottom, columns, rows, gapX, gapY);
        paper.SetCreated(actor);
        return paper;
    }

    public void Update(string name, bool isRoll, decimal width, decimal height, decimal left,
        decimal top, decimal right, decimal bottom, int columns, int rows, decimal gapX,
        decimal gapY, Guid actor)
    {
        EnsureId(actor);
        Apply(name, isRoll, width, height, left, top, right, bottom, columns, rows, gapX, gapY);
        SetUpdated(actor);
    }

    public void Deactivate(Guid actor)
    {
        EnsureId(actor);
        if (!IsActive)
            throw new DomainRuleViolationException("El formato ya está inactivo.");
        IsActive = false;
        SetUpdated(actor);
    }

    public void Activate(Guid actor)
    {
        EnsureId(actor);
        if (IsActive)
            throw new DomainRuleViolationException("El formato ya está activo.");
        IsActive = true;
        SetUpdated(actor);
    }

    public void EnsureCompatible(LabelTemplateVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (!IsActive || version.TenantId != TenantId || version.CompanyId != CompanyId)
            throw new DomainRuleViolationException("Formato no disponible para la plantilla.");
        LabelGeometry.ValidateFit(WidthMm, HeightMm, LeftMm, TopMm, RightMm, BottomMm,
            Columns, Rows, GapXMm, GapYMm, version.WidthMm, version.HeightMm);
    }

    private void Apply(string name, bool isRoll, decimal width, decimal height, decimal left,
        decimal top, decimal right, decimal bottom, int columns, int rows, decimal gapX, decimal gapY)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 150)
            throw new DomainRuleViolationException("Nombre de formato inválido.");
        LabelGeometry.ValidatePaper(width, height, left, top, right, bottom, columns, rows, gapX, gapY, isRoll);
        var clean = name.Trim();
        var normalized = LabelNameNormalizer.NormalizeRequired(clean, 150);
        Name = clean;
        NormalizedName = normalized;
        IsRoll = isRoll;
        WidthMm = width;
        HeightMm = height;
        LeftMm = left;
        TopMm = top;
        RightMm = right;
        BottomMm = bottom;
        Columns = columns;
        Rows = rows;
        GapXMm = gapX;
        GapYMm = gapY;
    }

    private static void EnsureId(Guid id)
    {
        if (id == Guid.Empty)
            throw new DomainRuleViolationException("Identidad requerida para el formato.");
    }
}
