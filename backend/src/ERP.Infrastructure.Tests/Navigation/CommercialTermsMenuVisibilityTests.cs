using System.Reflection;
using ERP.Application.Navigation.DTOs;
using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Permissions;
using ERP.Domain.Kernel.Security;
using ERP.Domain.Navigation.Entities;
using ERP.Infrastructure.Persistence.Navigation;
using FluentAssertions;

namespace ERP.Infrastructure.Tests.Navigation;

public sealed class CommercialTermsMenuVisibilityTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Payment_terms_visibility_requires_only_its_read_permission(bool canView)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (canView) allowed.Add(MasterDataPermissions.PaymentTermsView);
        var items = KernelRegistry.Navigation.Where(n => n.GroupCode == "settings")
            .Select(n => UiNavItem.Create(n.Id, n.GroupId, n.RoutePath, n.LabelKey,
                n.SortOrder, n.GroupCode, n.PermissionKey, n.PermissionKeysAnyJson,
                rolesCsv: null, parentItemId: n.ParentItemId)).ToList();
        var buildTree = typeof(NavigationBuilder).GetMethod("BuildItemTree",
            BindingFlags.Static | BindingFlags.NonPublic)!;
        var menu = (IReadOnlyList<NavMenuItemDto>)buildTree.Invoke(null,
            new object?[] { items, null, SecurityRoles.User, allowed, false })!;
        if (!canView) { menu.Should().BeEmpty(); return; }
        var catalogs = menu.Should().ContainSingle().Which;
        catalogs.RoutePath.Should().Be("/settings/catalogs/group");
        var payment = catalogs.Children.Should().ContainSingle().Which;
        payment.RoutePath.Should().Be("/settings/catalogs/payment-terms");
        payment.Id.Should().Be(Guid.Parse("a1000000-0000-4000-9000-000000000103"));
    }
}
