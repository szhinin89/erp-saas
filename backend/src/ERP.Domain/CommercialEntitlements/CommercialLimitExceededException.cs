using ERP.Domain.Exceptions;

namespace ERP.Domain.CommercialEntitlements;

/// <summary>
/// ZH-PLATFORM-F4-A — la operación incrementaría el consumo de un recurso con límite comercial y el
/// tenant no tiene cupo disponible (<see cref="LimitExceededCode"/>) o no tiene derechos comerciales
/// que autoricen incrementos: proyección ausente, restringida, suspendida o vencida
/// (<see cref="UnavailableCode"/>). Se lanza dentro de la transacción que habría confirmado la escritura,
/// de modo que la propagación la revierte completa (incluido el aprovisionamiento y el First Run).
/// <c>DomainRuleBehavior</c> la convierte en <c>Result</c> con su código; fuera de MediatR la clasifica
/// <c>ExceptionMiddleware</c> (<see cref="IApiCodedDomainRule"/>).
/// </summary>
public sealed class CommercialLimitExceededException : DomainRuleViolationException, IApiCodedDomainRule
{
    public const string LimitExceededCode = "COMMERCIAL_LIMIT_EXCEEDED";
    public const string UnavailableCode = "COMMERCIAL_LIMIT_UNAVAILABLE";

    private CommercialLimitExceededException(string message, string code, CommercialResource resource)
        : base(message)
    {
        ApiCode = code;
        Resource = resource;
    }

    public string ApiCode { get; }
    public CommercialResource Resource { get; }

    public static CommercialLimitExceededException Exceeded(CommercialResource resource, int limit) =>
        new(
            $"Se alcanzó el límite contratado de {Label(resource)} ({limit}).",
            LimitExceededCode,
            resource
        );

    public static CommercialLimitExceededException Unavailable(CommercialResource resource) =>
        new(
            $"Los servicios contratados no permiten agregar {Label(resource)} en este momento.",
            UnavailableCode,
            resource
        );

    private static string Label(CommercialResource resource) =>
        resource switch
        {
            CommercialResource.Companies => "empresas",
            CommercialResource.Users => "usuarios",
            CommercialResource.Branches => "sucursales",
            CommercialResource.Warehouses => "bodegas",
            _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, null),
        };
}
