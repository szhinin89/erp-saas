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
        var category = KernelRegistry.Navigation.Single(n => n.RoutePath == "/settings/system-group");
        entry.Id.Should().Be(Guid.Parse("a54b1836-976a-40ef-a69f-997cc92792d4"));
        entry.ParentItemId.Should().Be(category.Id);
        category.GroupCode.Should().Be("settings");
        category.ParentItemId.Should().BeNull();
        category.PermissionKey.Should().BeNull();
        System.Text.Json.JsonSerializer.Deserialize<string[]>(category.PermissionKeysAnyJson!)
            .Should().Contain(LabelsPermissions.Manage);
        entry.GroupCode.Should().Be("settings");
        entry.PermissionKey.Should().Be(LabelsPermissions.Manage);
        entry.PermissionKey.Should().NotBe(LabelsPermissions.Generate);
        KernelRegistry.Permissions.Should().Contain(LabelsPermissions.Manage);
        KernelRegistry.Navigation.Select(n => n.Id).Should().OnlyHaveUniqueItems();
        KernelRegistry.Navigation.Select(n => n.RoutePath).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Labels_operational_printing_is_a_single_screen_under_system_with_generate_permission()
    {
        var entry = KernelRegistry.Navigation.Single(n => n.RoutePath == "/labels/print");
        var category = KernelRegistry.Navigation.Single(n => n.RoutePath == "/settings/system-group");
        entry.Id.Should().Be(Guid.Parse("6f1d2c8e-4b7a-4e39-9a51-0c3b7d2e8f41"));
        entry.ParentItemId.Should().Be(category.Id);
        entry.GroupCode.Should().Be("settings");
        entry.PermissionKey.Should().Be(LabelsPermissions.Generate);
        entry.FeatureKey.Should().Be(ERP.Domain.Kernel.Capabilities.ErpCapabilities.SettingsSystem);
        entry.RequiresExternalEntitlement.Should().BeFalse();
        System.Text.Json.JsonSerializer.Deserialize<string[]>(category.PermissionKeysAnyJson!)
            .Should().Contain([LabelsPermissions.Manage, LabelsPermissions.Generate]);
        KernelRegistry.Navigation.Count(n => n.PermissionKey == LabelsPermissions.Generate).Should().Be(1);
    }
}
