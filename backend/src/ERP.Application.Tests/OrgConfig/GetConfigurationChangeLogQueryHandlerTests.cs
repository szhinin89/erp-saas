using ERP.Application.Common;
using ERP.Application.Modules.Configuration.DTOs;
using ERP.Application.Modules.Configuration.UseCases.GetConfigurationChangeLog;
using ERP.Domain.Configuration.Entities;
using ERP.Domain.Configuration.Enums;
using ERP.Domain.Configuration.Interfaces;
using FluentAssertions;
using Moq;
using Xunit;

namespace ERP.Application.Tests.OrgConfig;

/// <summary>API-DOC-F-30: los metadatos de paginación devueltos son los aplicados en la consulta.</summary>
public sealed class GetConfigurationChangeLogQueryHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CompanyId = Guid.NewGuid();

    [Theory]
    [InlineData(0, 0, 1, 1)]
    [InlineData(-5, -10, 1, 1)]
    [InlineData(2, 201, 2, 200)]
    [InlineData(1, int.MaxValue, 1, 200)]
    [InlineData(1, 1, 1, 1)]
    [InlineData(3, 25, 3, 25)]
    [InlineData(7, 200, 7, 200)]
    public async Task Handle_UsesAndReturnsTheSameEffectivePagination(
        int page,
        int pageSize,
        int expectedPage,
        int expectedPageSize
    )
    {
        var (sent, result) = await ExecuteAsync(
            new GetConfigurationChangeLogQuery(Page: page, PageSize: pageSize)
        );

        sent.Page.Should().Be(expectedPage);
        sent.PageSize.Should().Be(expectedPageSize);
        result.Page.Should().Be(sent.Page);
        result.PageSize.Should().Be(sent.PageSize);
        result.TotalCount.Should().Be(321);
    }

    [Fact]
    public async Task Handle_PreservesDefaultsFiltersAndAuthenticatedScope()
    {
        var entityId = Guid.NewGuid();
        var from = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddDays(1);

        var (sent, result) = await ExecuteAsync(
            new GetConfigurationChangeLogQuery(
                "CompanyPrecisionPolicy",
                entityId,
                "some.key",
                OrgScope.Company,
                from,
                to
            )
        );

        sent.Should()
            .Be(
                new ConfigurationChangeLogQuery(
                    TenantId,
                    CompanyId,
                    "CompanyPrecisionPolicy",
                    entityId,
                    "some.key",
                    OrgScope.Company,
                    from,
                    to,
                    1,
                    50
                )
            );
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(50);
    }

    private static async Task<(
        ConfigurationChangeLogQuery Sent,
        ConfigurationChangeLogPageDto Result
    )> ExecuteAsync(GetConfigurationChangeLogQuery request)
    {
        ConfigurationChangeLogQuery? sent = null;
        var repo = new Mock<IConfigurationChangeLogQueryRepository>();
        repo.Setup(r =>
                r.GetAsync(It.IsAny<ConfigurationChangeLogQuery>(), It.IsAny<CancellationToken>())
            )
            .Callback<ConfigurationChangeLogQuery, CancellationToken>((q, _) => sent = q)
            .ReturnsAsync((Array.Empty<ConfigurationChangeLog>(), 321));
        var tenant = new Mock<ICurrentTenant>();
        tenant.SetupGet(t => t.TenantId).Returns(TenantId);
        var company = new Mock<ICurrentCompany>();
        company.SetupGet(c => c.CompanyId).Returns(CompanyId);

        var result = await new GetConfigurationChangeLogQueryHandler(
            repo.Object,
            tenant.Object,
            company.Object
        ).Handle(request, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        sent.Should().NotBeNull();
        return (sent!, result.Value!);
    }
}
