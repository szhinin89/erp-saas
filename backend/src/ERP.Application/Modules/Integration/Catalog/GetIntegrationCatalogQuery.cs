using ERP.Application.Common;
using ERP.Domain.Kernel;
using MediatR;

namespace ERP.Application.Modules.Integration.Catalog;

/// <summary>
/// ZH-PLATFORM-F1 — consulta de solo lectura del catálogo funcional (contrato v1). Es de sistema
/// (<see cref="IPlatformScopedRequest"/>): no usa ni valida contexto de tenant/empresa porque no
/// lee datos de ninguno; el catálogo es el mismo para toda instalación con el mismo código.
/// </summary>
public sealed record GetIntegrationCatalogQuery
    : IRequest<Result<IntegrationCatalogDto>>,
        IPlatformScopedRequest;

/// <summary>
/// Deriva el catálogo de <see cref="KernelRegistry"/> y de las operaciones HTTP reales. Sin
/// repositorios, sin escrituras y sin llamadas externas.
/// </summary>
public sealed class GetIntegrationCatalogQueryHandler
    : IRequestHandler<GetIntegrationCatalogQuery, Result<IntegrationCatalogDto>>
{
    private readonly IIntegrationOperationSource _operations;

    public GetIntegrationCatalogQueryHandler(IIntegrationOperationSource operations) =>
        _operations = operations;

    public Task<Result<IntegrationCatalogDto>> Handle(
        GetIntegrationCatalogQuery request,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult(
            Result<IntegrationCatalogDto>.Success(
                IntegrationCatalogBuilder.Build(
                    KernelRegistry.Modules,
                    KernelRegistry.Navigation,
                    KernelRegistry.Capabilities,
                    _operations.GetOperations()
                )
            )
        );
}
