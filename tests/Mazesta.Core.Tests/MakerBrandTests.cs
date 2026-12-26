using Mazesta.Core.Inventory; using Xunit;
namespace Mazesta.Core.Tests;

public class MakerBrandTests
{
    [Theory]
    [InlineData("ASUSTeK COMPUTER INC.", "ASUS")] [InlineData("LENOVO", "Lenovo")] [InlineData("Hewlett-Packard", "HP")] [InlineData("HP", "HP")] [InlineData("Dell Inc.", "DELL")]
    [InlineData("Micro-Star International Co., Ltd.", "MSI")] [InlineData("Acer", "acer")] [InlineData("SAMSUNG ELECTRONICS CO., LTD.", "SAMSUNG")] [InlineData("LG Electronics", "LG")] [InlineData("Microsoft Corporation", "Microsoft")]
    [InlineData("TIMI", "Xiaomi")] [InlineData("Positivo Technology Co., Ltd.", "Positivo")] [InlineData("Schenker GmbH", "Schenker")]
    [InlineData("Notebook", null)] [InlineData("System manufacturer", null)] [InlineData("To Be Filled By O.E.M.", null)] [InlineData("", null)] [InlineData(null, null)]
    public void The_company_name_becomes_the_name_on_the_lid(string? maker, string? brand) => Assert.Equal(brand, MakerBrand.Of(maker));
}
