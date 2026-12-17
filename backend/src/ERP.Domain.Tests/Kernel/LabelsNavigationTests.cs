using ERP.Domain.Kernel;
using ERP.Domain.Kernel.Permissions;
using FluentAssertions;

namespace ERP.Domain.Tests.Kernel;

public sealed class LabelsNavigationTests
{
    [Fact]
    public void Labels_administration_is_registered_under_settings_with_manage_permission()
    {
        var entry = KernelRegistry.Navigation.Single(n => n.RoutePath == "/settings/labels");
        entry.GroupCode.Should().Be("settings");
        entry.PermissionKey.Should().Be(LabelsPermissions.Manage);
        entry.PermissionKey.Should().NotBe(LabelsPermissions.Generate);
        KernelRegistry.Permissions.Should().Contain(LabelsPermissions.Manage);
        KernelRegistry.Navigation.Select(n => n.Id).Should().OnlyHaveUniqueItems();
        KernelRegistry.Navigation.Select(n => n.RoutePath).Should().OnlyHaveUniqueItems();
    }
}
