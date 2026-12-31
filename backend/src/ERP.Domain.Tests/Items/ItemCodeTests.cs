using ERP.Domain.Modules.Items.ValueObjects;
using FluentAssertions;

namespace ERP.Domain.Tests.Items;

public sealed class ItemCodeTests
{
    [Theory]
    [InlineData(50)]
    [InlineData(51)]
    [InlineData(300)]
    public void Create_conserva_integro_un_nombre_de_hasta_300(int length)
    {
        var name = new string('N', length);
        var code = ItemCode.Create("SKU-1", name, name);
        (code.ShortName, code.Description).Should().Be((name, name));
    }

    [Theory]
    [InlineData(301)]
    [InlineData(0)]
    public void Create_rechaza_un_nombre_vacio_o_de_mas_de_300(int length)
    {
        var act = () => ItemCode.Create("SKU-1", new string('N', length), "Descripción");
        act.Should().Throw<ArgumentException>().WithParameterName("shortName");
    }
}
