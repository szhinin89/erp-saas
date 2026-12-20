using ERP.Domain.Access.Entities;
using FluentAssertions;

namespace ERP.Domain.Tests.Access;

/// <summary>
/// ZH-PLATFORM-F5-B1 — clasificación de identidades: las humanas conservan su comportamiento; la de servicio
/// no tiene correo ni contraseña utilizable, no exige cambio de contraseña y rechaza toda mutación de
/// contraseña (invariante de dominio, última línea tras la exclusión en búsquedas y emisión).
/// </summary>
public sealed class IdentityUserKindTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    [Fact]
    public void Create_conserva_la_identidad_humana()
    {
        var user = IdentityUser.Create("ana.perez", "Ana", "Pérez", "ana@example.com", "hash", Actor);

        user.Kind.Should().Be(IdentityUserKind.Human);
        user.IsService.Should().BeFalse();
        user.SetPasswordHash("hash-2", Actor);
        user.MarkRequirePasswordReset(Actor);
        user.ClearRequirePasswordReset(Actor);
        user.PasswordHash.Should().Be("hash-2");
    }

    [Fact]
    public void CreateService_crea_una_identidad_persistente_activa_y_sin_credenciales_interactivas()
    {
        var service = IdentityUser.CreateService("Svc-Billing", "Servicio", "Facturación", Actor);

        service.Kind.Should().Be(IdentityUserKind.Service);
        service.IsService.Should().BeTrue();
        service.Id.Should().NotBe(Guid.Empty);
        service.IsActive.Should().BeTrue();
        service.Username.Should().Be("svc-billing");
        service.Email.Should().BeNull();
        service.RequirePasswordReset.Should().BeFalse();
        service.PasswordHash.Should().Be(IdentityUser.ServicePasswordHashMarker);
        service.CreatedBy.Should().Be(Actor);
    }

    [Fact]
    public void CreateService_exige_un_actor_explicito()
    {
        ((Action)(() => IdentityUser.CreateService("svc-x", "S", "X", Guid.Empty)))
            .Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Una_identidad_de_servicio_no_admite_contrasenas_y_se_puede_revocar()
    {
        var service = IdentityUser.CreateService("svc-billing", "Servicio", "Facturación", Actor);
        var stamp = service.SecurityStamp;

        ((Action)(() => service.SetPasswordHash("hash", Actor))).Should().Throw<InvalidOperationException>();
        ((Action)(() => service.MarkRequirePasswordReset(Actor))).Should().Throw<InvalidOperationException>();
        ((Action)(() => service.ClearRequirePasswordReset(Actor))).Should().Throw<InvalidOperationException>();
        service.PasswordHash.Should().Be(IdentityUser.ServicePasswordHashMarker);

        service.Deactivate(Actor);
        service.IsActive.Should().BeFalse();
        service.SecurityStamp.Should().NotBe(stamp);
        service.Kind.Should().Be(IdentityUserKind.Service);
    }
}
