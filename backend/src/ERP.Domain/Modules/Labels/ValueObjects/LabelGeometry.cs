using ERP.Domain.Exceptions;

namespace ERP.Domain.Modules.Labels.ValueObjects;

/// <summary>Geometría física de Labels; no aplica reglas de precisión comercial.</summary>
public static class LabelGeometry
{
    public const int MillimeterDecimals = 2;
    public const decimal MinLabelAxisMm = 10m;
    public const decimal MaxAxisMm = 500m;

    public static void ValidateLabel(decimal widthMm, decimal heightMm)
    {
        ValidateMeasure(widthMm, MinLabelAxisMm, MaxAxisMm);
        ValidateMeasure(heightMm, MinLabelAxisMm, MaxAxisMm);
    }

    public static void ValidateMeasure(decimal value, decimal minimum, decimal maximum)
    {
        if (value < minimum || value > maximum || !ERP.Domain.Common.DecimalScale.Fits(value, MillimeterDecimals))
            throw new DomainRuleViolationException("Dimensión de etiqueta inválida; use milímetros con hasta dos decimales.");
    }

    public static void ValidateBox(decimal x, decimal y, decimal width, decimal height,
        decimal labelWidth, decimal labelHeight)
    {
        ValidateLabel(labelWidth, labelHeight);
        ValidateMeasure(x, 0, labelWidth);
        ValidateMeasure(y, 0, labelHeight);
        ValidateMeasure(width, 0.01m, labelWidth);
        ValidateMeasure(height, 0.01m, labelHeight);
        if (x + width > labelWidth || y + height > labelHeight)
            throw new DomainRuleViolationException("El elemento está fuera de la etiqueta.");
    }

    public static void ValidatePaper(decimal width, decimal height, decimal left, decimal top,
        decimal right, decimal bottom, int columns, int rows, decimal gapX, decimal gapY,
        bool isRoll)
    {
        ValidateMeasure(width, 0.01m, MaxAxisMm);
        ValidateMeasure(height, 0.01m, MaxAxisMm);
        ValidateMeasure(left, 0, width);
        ValidateMeasure(right, 0, width);
        ValidateMeasure(top, 0, height);
        ValidateMeasure(bottom, 0, height);
        ValidateMeasure(gapX, 0, width);
        ValidateMeasure(gapY, 0, height);
        if (columns < 1 || rows < 1 || (isRoll && (columns != 1 || rows != 1)))
            throw new DomainRuleViolationException("La cuadrícula del papel no es válida.");
        // Cualquier formato debe poder contener al menos la etiqueta mínima en cada celda.
        ValidateFit(width, height, left, top, right, bottom, columns, rows, gapX, gapY,
            MinLabelAxisMm, MinLabelAxisMm);
    }

    public static void ValidateFit(decimal width, decimal height, decimal left, decimal top,
        decimal right, decimal bottom, int columns, int rows, decimal gapX, decimal gapY,
        decimal labelWidth, decimal labelHeight)
    {
        ValidateLabel(labelWidth, labelHeight);
        if (columns < 1 || rows < 1 ||
            left + right + columns * labelWidth + (columns - 1) * gapX > width ||
            top + bottom + rows * labelHeight + (rows - 1) * gapY > height)
            throw new DomainRuleViolationException("La etiqueta no cabe en el formato de papel seleccionado.");
    }
}
