using FGScanner.DTOs;
using FGScanner.Services;
using OfficeOpenXml;
using Xunit;

namespace FGScanner.Tests;

public class InventoryCheckTagExcelServiceTests
{
    [Fact]
    public async Task ExportAsync_CreatesAuditTableWithPhysicalCountAndVarianceColumns()
    {
        string outputPath = Path.Combine(
            Path.GetTempPath(),
            $"check-tags-{Guid.NewGuid():N}.xlsx");
        var tags = new List<InventoryCheckTagData>
        {
            CreateTag("26091001001", "PART-001", 200),
            CreateTag("26091001002", "PART-002", 12600),
            CreateTag("26091001003", "PART-003", 310)
        };
        tags[0].QuantityRows = new()
        {
            new() { QuantityPerBox = 80, Boxes = 1, TotalQuantity = 80 },
            new() { QuantityPerBox = 120, Boxes = 1, TotalQuantity = 120 }
        };
        tags[1].SystemBoxes = 19;
        tags[2].SystemBoxes = 4;
        tags[2].QuantityRows = new()
        {
            new() { QuantityPerBox = 80, Boxes = 2, TotalQuantity = 160 },
            new() { Boxes = 2, TotalQuantity = 150 }
        };

        try
        {
            var service = new InventoryCheckTagExcelService();
            var result = await service.ExportAsync(tags, outputPath);

            Assert.True(result.isSuccess, result.Message);
            Assert.True(File.Exists(outputPath));

            ExcelPackage.License.SetNonCommercialPersonal("NIDEC");
            using var package = new ExcelPackage(new FileInfo(outputPath));
            ExcelWorksheet sheet = package.Workbook.Worksheets["Inventory Count Tags"];

            Assert.NotNull(sheet);
            Assert.Equal("INVENTORY COUNT TAG EXPORT", sheet.Cells[1, 1].Text);
            Assert.Equal("Physical Count", sheet.Cells[5, 15].Text);
            Assert.Equal("Variance", sheet.Cells[5, 16].Text);
            Assert.Equal("26091001001", sheet.Cells[6, 1].Text);
            Assert.Equal("PART-001", sheet.Cells[6, 8].Text);
            Assert.Equal("A", sheet.Cells[6, 10].Text);
            Assert.Equal(200, sheet.Cells[6, 14].GetValue<int>());
            Assert.Null(sheet.Cells[6, 15].Value);
            Assert.Equal("IF(O6=\"\",\"\",O6-N6)", sheet.Cells[6, 16].Formula);
            Assert.Single(sheet.Tables);
            var details = package.Workbook.Worksheets["Box Quantity Details"];
            Assert.NotNull(details);
            Assert.Equal(120, details.Cells[2, 2].GetValue<int>());
            Assert.Equal(80, details.Cells[3, 2].GetValue<int>());
            Assert.Equal(200, details.Cells[2, 4].GetValue<int>() + details.Cells[3, 4].GetValue<int>());
            Assert.Equal("Qty / Box", details.Cells[1, 2].Text);
            Assert.Equal("Recorded box quantities", details.Cells[2, 5].Text);
            Assert.Equal("Verify", details.Cells[4, 2].Text);
            Assert.Equal(19, details.Cells[4, 3].GetValue<int>());
            Assert.Equal(12600, details.Cells[4, 4].GetValue<int>());
            Assert.Contains("Verify", details.Cells[4, 5].Text);
            Assert.Equal(80, details.Cells[5, 2].GetValue<int>());
            Assert.Equal("Verify", details.Cells[6, 2].Text);
            Assert.Equal(310, details.Cells[5, 4].GetValue<int>() + details.Cells[6, 4].GetValue<int>());
            Assert.Equal("Recorded box quantities", details.Cells[5, 5].Text);
            Assert.Contains("Verify", details.Cells[6, 5].Text);
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    private static InventoryCheckTagData CreateTag(
        string tagNumber,
        string partNumber,
        int quantity) => new()
    {
        TagNumber = tagNumber,
        BatchCode = "CT-20260930-WH1-B001-R01",
        CutoffDate = new DateOnly(2026, 9, 30),
        WarehouseId = "WH1",
        ErpLocation = "9151",
        RackLocation = "RACK-A",
        LocationDescription = "Exact PPS",
        PartNumber = partNumber,
        ProductionVersion = "A",
        MaterialName = "Finished Part",
        Unit = "PC",
        SystemBoxes = 2,
        SystemQuantity = quantity,
        GeneratedBy = "tester"
    };
}
