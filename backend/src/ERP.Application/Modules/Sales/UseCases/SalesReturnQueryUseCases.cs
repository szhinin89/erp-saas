using ERP.Application.Common;
using ERP.Application.Modules.Sales.DTOs;
using ERP.Domain.Modules.ElectronicDocuments.Interfaces;
using ERP.Domain.Modules.Finance.Interfaces;
using ERP.Domain.Modules.Sales.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Sales.UseCases;

// ── Queries ─────────────────────────────────────────────────────────────

public sealed record GetSalesReturnByIdQuery(Guid Id)
    : IRequest<Result<SalesReturnDto>>,
        IBranchScopedRequest;

public sealed record GetSalesReturnListQuery(
    string? Search = null,
    string? Status = null,
    int PageNumber = 1,
    int PageSize = 25
) : IRequest<Result<SalesReturnListResponse>>, IBranchScopedRequest;


/// <summary>
/// API-DOC-F-17: rango de paginación válido (mismo criterio que el listado de asientos). Antes un
/// <c>pageNumber &lt; 1</c> o <c>pageSize &lt; 0</c> llegaba a PostgreSQL como OFFSET/LIMIT negativo
/// y respondía error de servidor; el frontend solo envía 25 o 50.
/// </summary>
public sealed class GetSalesReturnListQueryValidator : AbstractValidator<GetSalesReturnListQuery>
{
    public GetSalesReturnListQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed record SalesReturnListResponse(
    IReadOnlyList<SalesReturnListDto> Items,
    int Total,
    int Page,
    int PageSize
);

// ── Handlers ────────────────────────────────────────────────────────────

public sealed class GetSalesReturnByIdHandler
    : IRequestHandler<GetSalesReturnByIdQuery, Result<SalesReturnDto>>
{
    private readonly ISalesReturnRepository _repo;
    private readonly ICustomerAdvanceRepository _advances;
    private readonly ICurrentTenant _t;

    public GetSalesReturnByIdHandler(
        ISalesReturnRepository repo,
        ICustomerAdvanceRepository advances,
        ICurrentTenant t
    )
    {
        _repo = repo;
        _advances = advances;
        _t = t;
    }

    public async Task<Result<SalesReturnDto>> Handle(
        GetSalesReturnByIdQuery q,
        CancellationToken ct
    )
    {
        var salesReturn = await _repo.GetByIdAsync(_t.TenantId, q.Id, ct);
        if (salesReturn is null)
            return Result<SalesReturnDto>.NotFound("Devolución no encontrada.");
        // B05 — anticipo generado (relación persistida, misma empresa); sin él, null.
        var advanceId = await SalesReturnMapper.ResolveCustomerAdvanceIdAsync(
            _advances,
            _t.TenantId,
            salesReturn,
            ct
        );
        return Result<SalesReturnDto>.Success(SalesReturnMapper.ToDto(salesReturn, advanceId));
    }
}

public sealed class GetSalesReturnListHandler
    : IRequestHandler<GetSalesReturnListQuery, Result<SalesReturnListResponse>>
{
    private readonly ISalesReturnRepository _repo;
    private readonly ISalesInvoiceRepository _invoices;
    private readonly IElectronicDocumentRepository _edocRepo;
    private readonly ICurrentTenant _t;

    public GetSalesReturnListHandler(
        ISalesReturnRepository repo,
        ISalesInvoiceRepository invoices,
        IElectronicDocumentRepository edocRepo,
        ICurrentTenant t
    )
    {
        _repo = repo;
        _invoices = invoices;
        _edocRepo = edocRepo;
        _t = t;
    }

    public async Task<Result<SalesReturnListResponse>> Handle(
        GetSalesReturnListQuery q,
        CancellationToken ct
    )
    {
        var (items, total) = await _repo.GetPagedAsync(
            _t.TenantId,
            q.Search,
            q.Status,
            q.PageNumber,
            q.PageSize,
            ct
        );
        // ADR-053 — una lectura en lote por página para la factura de origen (número y cliente) y
        // otra para el estado electrónico de la NC (mismo origen "Sales" que la factura); nunca N+1.
        var invoices = await _invoices.GetReceivableSummariesByIdsAsync(
            _t.TenantId,
            items.Select(r => r.SalesInvoiceId).Distinct().ToList(),
            ct
        );
        var electronicStates = await _edocRepo.GetCurrentStatesBySourcesAsync(
            _t.TenantId,
            "Sales",
            items.Select(r => r.Id).ToList(),
            ct
        );
        var dtos = items
            .Select(r =>
            {
                // La factura de origen es obligatoria (FK); su ausencia en el alcance es un error.
                var invoice = invoices.TryGetValue(r.SalesInvoiceId, out var found)
                    ? found
                    : throw new InvalidOperationException(
                        $"Invariante violada: la devolución {r.ReturnNumber} no tiene factura de origen."
                    );
                return SalesReturnMapper.ToListDto(
                    r,
                    invoice.InvoiceNumber,
                    invoice.CustomerName,
                    invoice.CustomerTaxId,
                    electronicStates.TryGetValue(r.Id, out var state) ? state.ToString() : "None"
                );
            })
            .ToList();
        return Result<SalesReturnListResponse>.Success(
            new SalesReturnListResponse(dtos, total, q.PageNumber, q.PageSize)
        );
    }
}
