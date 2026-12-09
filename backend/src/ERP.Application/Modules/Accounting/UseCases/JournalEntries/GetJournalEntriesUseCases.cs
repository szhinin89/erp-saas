using ERP.Application.Common;
using ERP.Application.Modules.Accounting.DTOs;
using ERP.Application.Modules.Accounting.Queries;
using ERP.Domain.Modules.Accounting.Entities;
using ERP.Domain.Modules.Accounting.Enums;
using ERP.Domain.Modules.Accounting.Interfaces;
using FluentValidation;
using MediatR;

namespace ERP.Application.Modules.Accounting.UseCases.JournalEntries;

// ── Queries ─────────────────────────────────────────────────────────────

/// <summary>
/// ACCOUNTING-LEDGER-VISIBILITY-01: listado paginado de asientos contables, solo lectura — no
/// modifica el motor de contabilización (JournalFactory/PostingPipeline) ni las reglas de
/// contabilización (PostingRule). CompanyId-scoped vía ICompanyScopedRequest, igual que el resto
/// de queries de Accounting (GetAccountsQuery, GetPostingRulesQuery).
/// </summary>
public sealed record GetJournalEntriesQuery(
    int PageNumber = 1,
    int PageSize = 20,
    JournalEntryStatus? Status = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    string? SourceModule = null,
    bool? Manual = null
) : IRequest<Result<GetJournalEntriesResponse>>, ICompanyScopedRequest;

public sealed record GetJournalEntryByIdQuery(Guid Id)
    : IRequest<Result<JournalEntryDetailDto>>,
        ICompanyScopedRequest;

/// <summary>
/// ACCOUNTING-LEDGER-VISIBILITY-01: asientos originados por un documento externo específico
/// (p. ej. una SalesInvoice o PurchaseInvoice ya contabilizada). `sourceModule`/`sourceEventId`
/// son los únicos campos de origen que JournalEntry expone hoy — no existe un
/// SourceDocumentNumber legible independiente (ver brecha reportada en el entregable).
/// </summary>
public sealed record GetJournalEntriesBySourceQuery(string SourceModule, Guid SourceEventId)
    : IRequest<Result<IReadOnlyList<JournalEntryListItemDto>>>,
        ICompanyScopedRequest;

// ── Validators ──────────────────────────────────────────────────────────

public sealed class GetJournalEntriesQueryValidator : AbstractValidator<GetJournalEntriesQuery>
{
    public GetJournalEntriesQueryValidator()
    {
        RuleFor(x => x.PageNumber).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class GetJournalEntryByIdQueryValidator : AbstractValidator<GetJournalEntryByIdQuery>
{
    public GetJournalEntryByIdQueryValidator() => RuleFor(x => x.Id).NotEmpty();
}

public sealed class GetJournalEntriesBySourceQueryValidator
    : AbstractValidator<GetJournalEntriesBySourceQuery>
{
    public GetJournalEntriesBySourceQueryValidator()
    {
        RuleFor(x => x.SourceModule).NotEmpty();
        RuleFor(x => x.SourceEventId).NotEmpty();
    }
}

// ── Query Handlers ──────────────────────────────────────────────────────

public sealed class GetJournalEntriesHandler
    : IRequestHandler<GetJournalEntriesQuery, Result<GetJournalEntriesResponse>>
{
    private readonly IJournalEntryRepository _repo;
    private readonly IJournalEntrySourceResolver _sourceResolver;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;

    public GetJournalEntriesHandler(
        IJournalEntryRepository repo,
        IJournalEntrySourceResolver sourceResolver,
        ICurrentTenant t,
        ICurrentCompany c
    )
    {
        _repo = repo;
        _sourceResolver = sourceResolver;
        _t = t;
        _c = c;
    }

    public async Task<Result<GetJournalEntriesResponse>> Handle(
        GetJournalEntriesQuery q,
        CancellationToken ct
    )
    {
        var filter = new JournalEntryListFilter(q.Status, q.FromDate, q.ToDate, q.SourceModule, q.Manual);
        var (items, totalCount) = await _repo.GetPageAsync(
            _t.TenantId,
            _c.CompanyId,
            filter,
            q.PageNumber,
            q.PageSize,
            ct
        );

        var sources = await _sourceResolver.ResolveManyAsync(
            _t.TenantId,
            _c.CompanyId,
            items.Select(Map.ToSourceRequest).ToList(),
            ct
        );

        var response = new GetJournalEntriesResponse(
            items.Select(e => Map.ToListItemDto(e, sources)).ToList(),
            q.PageNumber,
            q.PageSize,
            totalCount
        );
        return Result<GetJournalEntriesResponse>.Success(response);
    }
}

public sealed class GetJournalEntryByIdHandler
    : IRequestHandler<GetJournalEntryByIdQuery, Result<JournalEntryDetailDto>>
{
    private readonly IJournalEntryRepository _repo;
    private readonly IAccountRepository _accountRepo;
    private readonly IJournalEntrySourceResolver _sourceResolver;
    private readonly IManualJournalRepository? _manual;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;

    public GetJournalEntryByIdHandler(
        IJournalEntryRepository repo,
        IAccountRepository accountRepo,
        IJournalEntrySourceResolver sourceResolver,
        ICurrentTenant t,
        ICurrentCompany c,
        IManualJournalRepository? manual = null
    )
    {
        _manual = manual;
        _repo = repo;
        _accountRepo = accountRepo;
        _sourceResolver = sourceResolver;
        _t = t;
        _c = c;
    }

    public async Task<Result<JournalEntryDetailDto>> Handle(
        GetJournalEntryByIdQuery q,
        CancellationToken ct
    )
    {
        var tenantId = _t.TenantId;
        var companyId = _c.CompanyId;

        var entry = await _repo.GetByIdAsync(tenantId, companyId, q.Id, ct);
        if (entry is null)
            return Result<JournalEntryDetailDto>.NotFound("Asiento contable no encontrado.");

        var accounts = await _accountRepo.GetByCompanyAsync(tenantId, companyId, ct);
        var accountsById = accounts.ToDictionary(a => a.Id);

        // ACCOUNTING-REVERSALS-05: resuelve el par de reverso (Original/Reverse) para que el
        // detalle pueda mostrar número/fecha del asiento vinculado sin una segunda llamada del
        // frontend — 0 a 2 lookups por Id adicionales, aceptables en una vista de detalle.
        var originalEntry = entry.OriginalJournalEntryId is { } originalId
            ? await _repo.GetByIdAsync(tenantId, companyId, originalId, ct)
            : null;
        // ACCOUNTING-FINAL-FIX: el reverso se resuelve por la relación persistida OriginalJournalEntryId,
        // única referencia del par (el original no guarda referencia inversa).
        var reverseEntry = await _repo.FindReversalOfAsync(tenantId, companyId, entry.Id, ct);

        var sourceRequests = new List<JournalEntrySourceRequest> { Map.ToSourceRequest(entry) };
        if (originalEntry is not null)
            sourceRequests.Add(Map.ToSourceRequest(originalEntry));
        var sources = await _sourceResolver.ResolveManyAsync(
            tenantId,
            companyId,
            sourceRequests,
            ct
        );

        sources.TryGetValue(entry.Id, out var ownSource);
        // Un asiento de reverso lleva SourceModule="Accounting"/SourceEventType="Reversal" (ver
        // JournalEntry.Reverse()) — nunca resuelve a un documento humano por sí mismo. El origen
        // documental real sigue siendo el del asiento original: si el propio origen no resolvió y
        // hay un original, se hereda el suyo (ACCOUNTING-REVERSALS-05 §8 — "mismo origen
        // documental o una referencia clara").
        var source =
            ownSource
            ?? (
                originalEntry is not null
                && sources.TryGetValue(originalEntry.Id, out var inherited)
                    ? WithReversalPrefix(inherited, entry)
                    : null
            );

        if (source is null && originalEntry?.IsUserPublished == true)
            source = new JournalEntrySourceInfo(
                originalEntry.IsFiscalYearClosing ? "Reverso de asiento de cierre anual" : "Reverso de asiento manual",
                originalEntry.EntryNumber?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "Sin numerar",
                originalEntry.EntryDate, null, originalEntry.Status.ToString(),
                $"/accounting/journal-entries/{originalEntry.Id}");

        var dto = Map.ToDetailDto(entry, accountsById, source, originalEntry, reverseEntry);
        if (entry.IsUserPublished)
            dto = dto with { Manual = new ManualJournalInfoDto(entry.Reference, entry.Version, entry.CreatedBy,
                entry.UpdatedBy, entry.DiscardedAtUtc, entry.DiscardedBy, entry.DiscardReason,
                _manual is null ? [] : (await _manual.ListAttemptsAsync(tenantId, companyId, entry.Id, ct))
                    .Select(ManualJournalAttemptDto.From).ToList()) };
        return Result<JournalEntryDetailDto>.Success(dto);
    }

    /// <summary>
    /// ACCOUNTING-JOURNAL-SOURCE-DOCUMENT-RESOLUTION-EXPENSES-PAYABLES-01 — cuando el propio
    /// asiento es un reverso (SourceModule="Accounting"/SourceEventType="Reversal", ver
    /// JournalEntry.Reverse()) y hereda el origen ya resuelto del asiento original, se antepone
    /// "Reverso de " al tipo de documento humano para que la tarjeta diga "Reverso de Gasto ..."
    /// en vez de repetir el mismo texto que el asiento original — el resto de la info (número,
    /// proveedor/cliente, fecha, ruta) se mantiene igual para conservar el link al documento real.
    /// </summary>
    private static JournalEntrySourceInfo WithReversalPrefix(
        JournalEntrySourceInfo inherited,
        JournalEntry entry
    ) =>
        entry.SourceModule == "Accounting" && entry.SourceEventType == "Reversal"
            ? inherited with
            {
                SourceDocumentType = $"Reverso de {inherited.SourceDocumentType}",
            }
            : inherited;
}

public sealed class GetJournalEntriesBySourceHandler
    : IRequestHandler<
        GetJournalEntriesBySourceQuery,
        Result<IReadOnlyList<JournalEntryListItemDto>>
    >
{
    private readonly IJournalEntryRepository _repo;
    private readonly IJournalEntrySourceResolver _sourceResolver;
    private readonly ICurrentTenant _t;
    private readonly ICurrentCompany _c;

    public GetJournalEntriesBySourceHandler(
        IJournalEntryRepository repo,
        IJournalEntrySourceResolver sourceResolver,
        ICurrentTenant t,
        ICurrentCompany c
    )
    {
        _repo = repo;
        _sourceResolver = sourceResolver;
        _t = t;
        _c = c;
    }

    public async Task<Result<IReadOnlyList<JournalEntryListItemDto>>> Handle(
        GetJournalEntriesBySourceQuery q,
        CancellationToken ct
    )
    {
        var entries = await _repo.GetBySourceAsync(
            _t.TenantId,
            _c.CompanyId,
            q.SourceModule,
            q.SourceEventId,
            ct
        );

        var sources = await _sourceResolver.ResolveManyAsync(
            _t.TenantId,
            _c.CompanyId,
            entries.Select(Map.ToSourceRequest).ToList(),
            ct
        );

        return Result<IReadOnlyList<JournalEntryListItemDto>>.Success(
            entries.Select(e => Map.ToListItemDto(e, sources)).ToList()
        );
    }
}

// ── Mapping ─────────────────────────────────────────────────────────────

file static class Map
{
    public static JournalEntrySourceRequest ToSourceRequest(JournalEntry e) =>
        new(e.Id, e.SourceModule, e.SourceEventType, e.SourceEventId);

    public static JournalEntryListItemDto ToListItemDto(
        JournalEntry e,
        IReadOnlyDictionary<Guid, JournalEntrySourceInfo> sources
    )
    {
        sources.TryGetValue(e.Id, out var source);
        return new(
            e.Id,
            e.EntryNumber,
            e.EntryDate,
            e.SourceModule,
            e.SourceEventType,
            e.SourceEventId,
            e.Description,
            e.Lines.Sum(l => l.Debit),
            e.Lines.Sum(l => l.Credit),
            e.Status.ToString(),
            e.CreatedAt,
            source?.SourceDocumentType,
            source?.SourceDocumentNumber,
            source?.SourceDocumentDate,
            source?.SourcePartyName,
            source?.SourceStatus,
            source?.SourceRoute
        );
    }

    /// <summary>
    /// ACCOUNTING-JOURNAL-LINE-DESCRIPTIONS-EXPENSES-PAYABLES-01 — módulos cuyas líneas
    /// automáticas reciben descripción legible en lugar del texto técnico de <c>JournalFactory</c>.
    /// Alcance deliberadamente acotado a Expenses/Payables (mismo alcance que el ticket que lo
    /// pidió); Sales/Purchases quedan fuera por ahora — extenderlo es aditivo (agregar el módulo
    /// aquí), nunca requiere tocar JournalFactory ni el posting.
    /// </summary>
    private static readonly HashSet<string> LineDisplayDescriptionModules = new(
        StringComparer.Ordinal
    )
    {
        "Expenses",
        "Payables",
    };

    public static JournalEntryDetailDto ToDetailDto(
        JournalEntry e,
        IReadOnlyDictionary<Guid, Account> accountsById,
        JournalEntrySourceInfo? source,
        JournalEntry? originalEntry,
        JournalEntry? reverseEntry
    )
    {
        var isReversalEntry = e.SourceModule == "Accounting" && e.SourceEventType == "Reversal";

        // JournalEntry.Reverse() copia el Description de cada línea del asiento original tal cual
        // (ver JournalEntry.cs), así que el texto técnico que una línea de reverso puede llevar es
        // el del ORIGINAL (SourceModule/SourceEventType/SourceEventId), nunca "Accounting"/
        // "Reversal" — mismo criterio ya usado por GetJournalEntryByIdHandler.WithReversalPrefix
        // para el origen documental heredado.
        var technicalDescriptionSourceEntry = isReversalEntry ? originalEntry : e;
        var technicalLineDescription = technicalDescriptionSourceEntry is null
            ? null
            : $"{technicalDescriptionSourceEntry.SourceModule} — {technicalDescriptionSourceEntry.SourceEventType} — {technicalDescriptionSourceEntry.SourceEventId}";
        var appliesLineDisplayOverride =
            source is not null
            && technicalDescriptionSourceEntry is not null
            && LineDisplayDescriptionModules.Contains(technicalDescriptionSourceEntry.SourceModule);

        var lines = e
            .Lines.OrderBy(l => l.SortOrder)
            .Select(l =>
            {
                accountsById.TryGetValue(l.AccountId, out var account);
                // Solo la línea automática que aún lleva el texto técnico se reemplaza — una
                // descripción propia de negocio (p.ej. "serv nube") nunca se toca.
                var displayDescription =
                    appliesLineDisplayOverride && l.Description == technicalLineDescription
                        ? BuildLineDisplayDescription(source!)
                        : null;
                return new JournalEntryLineDto(
                    l.Id,
                    l.AccountId,
                    account?.Code.Value ?? "—",
                    account?.Name ?? "(cuenta no encontrada)",
                    l.Description,
                    l.Debit,
                    l.Credit,
                    l.SortOrder,
                    displayDescription,
                    l.AmountKind?.ToString()
                );
            })
            .ToList();

        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);

        return new JournalEntryDetailDto(
            e.Id,
            e.EntryNumber,
            e.EntryDate,
            e.AccountingPeriodId,
            e.FiscalYear,
            e.SourceModule,
            e.SourceEventType,
            e.SourceEventId,
            e.Description,
            e.Status.ToString(),
            e.PostedAtUtc,
            e.OriginalJournalEntryId,
            originalEntry?.EntryNumber,
            originalEntry?.EntryDate,
            reverseEntry?.Id,
            reverseEntry?.EntryNumber,
            reverseEntry?.EntryDate,
            reverseEntry?.ReversedAtUtc ?? e.ReversedAtUtc,
            reverseEntry?.ReverseReason ?? e.ReverseReason,
            lines,
            totalDebit,
            totalCredit,
            totalDebit == totalCredit,
            e.CreatedAt,
            source?.SourceDocumentType,
            source?.SourceDocumentNumber,
            source?.SourceDocumentDate,
            source?.SourcePartyName,
            source?.SourceStatus,
            source?.SourceRoute
        );
    }

    /// <summary>
    /// ACCOUNTING-JOURNAL-LINE-DESCRIPTIONS-EXPENSES-PAYABLES-01 — mismo texto que la tarjeta
    /// "Documento origen" ya muestra por separado (Tipo + Número + Proveedor/Cliente), compactado
    /// en una sola línea para la columna Descripción: "Gasto 001-500-000007861 — Proveedor S.A."
    /// (o "Reverso de Gasto ..." cuando <paramref name="source"/> ya viene con ese prefijo desde
    /// <c>GetJournalEntryByIdHandler.WithReversalPrefix</c>).
    /// </summary>
    private static string BuildLineDisplayDescription(JournalEntrySourceInfo source) =>
        string.IsNullOrWhiteSpace(source.SourcePartyName)
            ? $"{source.SourceDocumentType} {source.SourceDocumentNumber}"
            : $"{source.SourceDocumentType} {source.SourceDocumentNumber} — {source.SourcePartyName}";
}
