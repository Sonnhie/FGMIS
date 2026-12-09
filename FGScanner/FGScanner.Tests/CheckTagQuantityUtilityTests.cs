using FGScanner.DTOs;
using FGScanner.Util;
using Xunit;

namespace FGScanner.Tests;

public class CheckTagQuantityUtilityTests
{
    [Theory]
    [InlineData(12600, 19)]
    [InlineData(26460, 42)]
    [InlineData(75, 0)]
    public void GetRows_LegacySnapshotFlagsMissingDetailsInsteadOfCalculatingAverage(int quantity, int boxes)
    {
        var tag = new InventoryCheckTagData { SystemQuantity = quantity, SystemBoxes = boxes };
        var row = Assert.Single(CheckTagQuantityUtility.GetRows(tag));
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(boxes, row.Boxes);
        Assert.Equal(quantity, row.TotalQuantity);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetRows_OneBoxUsesTheSavedTotalAsQuantityPerBox(bool hasSavedVerifyRow)
    {
        var tag = new InventoryCheckTagData { SystemQuantity = 1260, SystemBoxes = 1 };
        if (hasSavedVerifyRow)
        {
            tag.QuantityRows = CheckTagQuantityUtility.MissingDetails(1260, 1);
        }

        var row = Assert.Single(CheckTagQuantityUtility.GetRows(tag));
        Assert.Equal(1260, row.QuantityPerBox);
        Assert.Equal(1, row.Boxes);
        Assert.Equal(1260, row.TotalQuantity);
    }

    [Theory]
    [InlineData(663, 19, 12597)]
    [InlineData(663, 19, 12600)]
    [InlineData(630, 20, 12600)]
    public void GetRows_InconsistentDetailsFallBackToExactSavedTotals(int perBox, int boxes, int quantity)
    {
        var tag = new InventoryCheckTagData
        {
            SystemQuantity = 12600, SystemBoxes = 19,
            QuantityRows = new() { new() { QuantityPerBox = perBox, Boxes = boxes, TotalQuantity = quantity } }
        };

        var row = Assert.Single(CheckTagQuantityUtility.GetRows(tag));
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(12600, row.TotalQuantity);
        Assert.Equal(19, row.Boxes);
    }
}
