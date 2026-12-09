using FGScanner.Models;
using FGScanner.Services;
using FGScanner.Util;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace FGScanner.Tests;

public class MonthEndCheckTagServiceTests
{
    [Fact]
    public async Task GenerateAsync_UsesBalanceAtCutoffAndDoesNotChangeTransactions()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 300, 3, new DateTime(2026, 9, 10), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 100, 1, new DateTime(2026, 9, 25), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 100, 1, new DateTime(2026, 10, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 500, 5, new DateTime(2026, 9, 15), "WH2", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        int transactionCount = await context.TransactionHistories.CountAsync();

        var service = new MonthEndCheckTagService(context);
        var tags = await service.GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", false, "tester");

        var tag = Assert.Single(tags);
        Assert.Equal(200, tag.SystemQuantity);
        Assert.Equal(2, tag.SystemBoxes);
        Assert.Equal("PART-001", tag.MaterialCode);
        Assert.Equal("Finished Part", tag.MaterialName);
        Assert.Equal("26091001", tag.TagNumber);
        Assert.False(tag.PrefillSystemCount);
        Assert.Equal(transactionCount, await context.TransactionHistories.CountAsync());
        Assert.False(context.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task GenerateAsync_AppliesOptionalRackAndPartFiltersAndOmitsZeroBalance()
    {
        await using var context = CreateContext();
        context.Products.AddRange(
            CreateProduct("PART-000", "Earlier Part", 25),
            CreateProduct("PART-001", "First Part", 100),
            CreateProduct("PART-002", "Second Part", 50));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 25, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151", "PART-000"),
            CreateHistory("IN", 100, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151", "PART-001"),
            CreateHistory("OUT", 100, 1, new DateTime(2026, 9, 2), "WH1", "RACK-A", "9151", "PART-001"),
            CreateHistory("IN", 150, 3, new DateTime(2026, 9, 3), "WH1", "RACK-B", "9152", "PART-002"),
            CreateHistory("IN", 50, 1, new DateTime(2026, 9, 3), "WH1", "RACK-B-OVERFLOW", "9152", "PART-002"));
        await context.SaveChangesAsync();

        var service = new MonthEndCheckTagService(context);
        var tags = await service.GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "rack-b", "002", true, "tester",
            exactRackMatch: true);

        var tag = Assert.Single(tags);
        Assert.Equal("PART-002", tag.PartNumber);
        Assert.Equal("RACK-B", tag.RackLocation);
        Assert.Equal(150, tag.SystemQuantity);
        Assert.Equal("26091002", tag.TagNumber);
        Assert.True(tag.PrefillSystemCount);
    }

    [Fact]
    public async Task GenerateAsync_TreatsScanBasedMovementsAsOneBoxLikeStockList()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        var incoming = CreateHistory("IN", 80, 12, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151");
        incoming.Remarks = "FG";
        context.TransactionHistories.Add(incoming);
        await context.SaveChangesAsync();

        var service = new MonthEndCheckTagService(context);
        var tags = await service.GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", false, "tester");

        var tag = Assert.Single(tags);
        Assert.Equal(1, tag.SystemBoxes);
        Assert.Equal("BPPS", tag.LocationDescription);
    }

    [Fact]
    public async Task Snapshot_ReprintKeepsOriginalTagAndQuantityAfterBackdatedStockChange()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.Add(
            CreateHistory("IN", 200, 2, new DateTime(2026, 9, 10), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);

        var firstBatch = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", false, "", false, "counter-one");
        var firstTag = Assert.Single(firstBatch.Tags);

        context.TransactionHistories.Add(
            CreateHistory("OUT", 100, 1, new DateTime(2026, 9, 20), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var secondBatch = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", false, "", false, "counter-two");
        var reprintedFirstBatch = await service.LoadBatchAsync(firstBatch.BatchId);
        var savedFirstTag = Assert.Single(reprintedFirstBatch.Tags);
        var secondTag = Assert.Single(secondBatch.Tags);

        Assert.Equal(1, firstBatch.Revision);
        Assert.Equal(2, secondBatch.Revision);
        Assert.Equal(200, savedFirstTag.SystemQuantity);
        var savedRow = Assert.Single(savedFirstTag.QuantityRows);
        Assert.Equal(100, savedRow.QuantityPerBox);
        Assert.Equal(2, savedRow.Boxes);
        Assert.Equal(200, savedRow.TotalQuantity);
        Assert.Equal(firstTag.TagNumber, savedFirstTag.TagNumber);
        Assert.Equal(firstBatch.BatchCode, savedFirstTag.BatchCode);
        Assert.Equal(100, secondTag.SystemQuantity);
        var revisedRow = Assert.Single(CheckTagQuantityUtility.GetRows(secondTag));
        Assert.Equal(100, revisedRow.QuantityPerBox);
        Assert.Equal(1, revisedRow.Boxes);
        Assert.Equal("260910001", firstTag.TagNumber);
        Assert.Equal("260910002", secondTag.TagNumber);
        Assert.Equal(9, firstTag.TagNumber.Length);
        Assert.Equal(9, secondTag.TagNumber.Length);
        Assert.NotEqual(firstTag.TagNumber, secondTag.TagNumber);
        Assert.Equal(2, await context.InventoryCountBatches.CountAsync());
        Assert.Equal(2, await context.InventoryCountTagSnapshots.CountAsync());
    }

    [Fact]
    public async Task FindLatestBatch_ReturnsNewestRevisionForExactScope()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.Add(
            CreateHistory("IN", 100, 1, new DateTime(2026, 9, 10), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);

        await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", true, "RACK-A", false, "first");
        var second = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", true, "RACK-A", false, "second");

        var latest = await service.FindLatestBatchAsync(
            new DateOnly(2026, 9, 30), "WH1", true, "rack-a");

        Assert.NotNull(latest);
        Assert.Equal(second.BatchId, latest.BatchId);
        Assert.Equal(2, latest.Revision);
        Assert.Equal("Rack: RACK-A", latest.Scope);
    }

    [Fact]
    public async Task GenerateAsync_MixedScannedBoxesPreserveWholeQuantitiesAndScreenshotTotal()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 630));
        for (int index = 0; index < 19; index++)
        {
            var incoming = CreateHistory("IN", index == 18 ? 1260 : 630, 12,
                new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151");
            incoming.Remarks = "FG";
            context.TransactionHistories.Add(incoming);
        }
        await context.SaveChangesAsync();

        var tags = await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester");

        var tag = Assert.Single(tags);
        Assert.Equal(12600, tag.SystemQuantity);
        Assert.Equal(19, tag.SystemBoxes);
        Assert.Collection(tag.QuantityRows,
            row => { Assert.Equal(1260, row.QuantityPerBox); Assert.Equal(1, row.Boxes); },
            row => { Assert.Equal(630, row.QuantityPerBox); Assert.Equal(18, row.Boxes); });
        Assert.Equal(tag.SystemQuantity, tag.QuantityRows.Sum(row => row.TotalQuantity));
        Assert.All(tag.QuantityRows, row => Assert.Equal(row.TotalQuantity, row.QuantityPerBox * row.Boxes));
        Assert.False(context.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task GenerateAsync_WholeAverageDoesNotHideMixedBoxContents()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 80, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 120, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        Assert.Equal(new int?[] { 120, 80 }, tag.QuantityRows.Select(row => row.QuantityPerBox));
        Assert.Equal(200, tag.QuantityRows.Sum(row => row.TotalQuantity));
    }

    [Theory]
    [InlineData(12600, 19)]
    [InlineData(200, 2)]
    [InlineData(75, 0)]
    public async Task GenerateAsync_UnknownBulkContentsFlaggedWithoutChangingStock(int quantity, int boxes)
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 630));
        context.TransactionHistories.Add(CreateHistory("IN", quantity, boxes,
            new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        var row = Assert.Single(CheckTagQuantityUtility.GetRows(tag));
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(boxes, row.Boxes);
        Assert.Equal(quantity, row.TotalQuantity);
        Assert.Equal(quantity, tag.SystemQuantity);
    }

    [Fact]
    public async Task GenerateAsync_ExactPpsBulkMovementPreservesRecordedMixedBoxes()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 200, 2, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 120, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 80, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        var rows = CheckTagQuantityUtility.GetRows(tag);
        Assert.Equal(new int?[] { 120, 100, 80 }, rows.Select(row => row.QuantityPerBox));
        Assert.Equal(new[] { 1, 2, 1 }, rows.Select(row => row.Boxes));
        Assert.Equal(400, tag.SystemQuantity);
        Assert.Equal(4, tag.SystemBoxes);
    }

    [Fact]
    public async Task GenerateAsync_NetExactPpsWithUnmatchedMovementsStillRequiresVerification()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 400, 4, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 80, 1, new DateTime(2026, 9, 2), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 120, 1, new DateTime(2026, 9, 2), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        var row = Assert.Single(CheckTagQuantityUtility.GetRows(tag));
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(2, row.Boxes);
        Assert.Equal(200, row.TotalQuantity);
    }

    [Fact]
    public async Task GenerateAsync_MatchingShipmentRemovesRecordedBoxQuantity()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 80, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 90, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 80, 1, new DateTime(2026, 9, 5), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 90, 1, new DateTime(2026, 10, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        var row = Assert.Single(tag.QuantityRows);
        Assert.Equal(90, row.QuantityPerBox);
        Assert.Equal(1, row.Boxes);
        Assert.Equal(90, row.TotalQuantity);
    }

    [Fact]
    public async Task GenerateAsync_UnmatchedShipmentDoesNotInventRemainingContents()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 200, 2, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("OUT", 60, 1, new DateTime(2026, 9, 5), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        var row = Assert.Single(tag.QuantityRows);
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(1, row.Boxes);
        Assert.Equal(140, row.TotalQuantity);
    }

    [Fact]
    public async Task GenerateAsync_KeepsKnownLotsWhenAnotherLotHasMissingDetails()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        var known = CreateHistory("IN", 80, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151");
        var unknown = CreateHistory("IN", 150, 2, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151");
        unknown.ProdDate = new DateOnly(2026, 9, 2);
        context.TransactionHistories.AddRange(known, unknown);
        await context.SaveChangesAsync();

        var tag = Assert.Single(await new MonthEndCheckTagService(context).GenerateAsync(
            new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester"));

        Assert.Collection(tag.QuantityRows,
            row => { Assert.Equal(80, row.QuantityPerBox); Assert.Equal(1, row.Boxes); },
            row => { Assert.Null(row.QuantityPerBox); Assert.Equal(2, row.Boxes); Assert.Equal(150, row.TotalQuantity); });
        Assert.Equal(230, tag.QuantityRows.Sum(row => row.TotalQuantity));
        Assert.Equal(3, tag.QuantityRows.Sum(row => row.Boxes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-json")]
    public async Task LoadBatchAsync_LegacyOrDamagedDetailsKeepSavedTotalsAndRequireVerification(string? json)
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.Add(CreateHistory("IN", 200, 2,
            new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);
        var batch = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", false, "", true, "tester");
        var snapshot = Assert.Single(context.InventoryCountTagSnapshots);
        snapshot.QuantityRowsJson = json!;
        await context.SaveChangesAsync();

        var loaded = await service.LoadBatchAsync(batch.BatchId);
        var row = Assert.Single(CheckTagQuantityUtility.GetRows(Assert.Single(loaded.Tags)));
        Assert.Null(row.QuantityPerBox);
        Assert.Equal(200, row.TotalQuantity);
        Assert.Equal(2, row.Boxes);
    }

    [Fact]
    public async Task Snapshot_ReprintRetainsMixedBoxContentsAfterBackdatedShipment()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        context.TransactionHistories.AddRange(
            CreateHistory("IN", 80, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"),
            CreateHistory("IN", 120, 1, new DateTime(2026, 9, 1), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);
        var original = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", false, "", true, "tester");

        context.TransactionHistories.Add(CreateHistory("OUT", 80, 1,
            new DateTime(2026, 9, 5), "WH1", "RACK-A", "9151"));
        await context.SaveChangesAsync();
        var revised = await service.CreateSnapshotAsync(
            new DateOnly(2026, 9, 30), "WH1", false, "", true, "tester");
        var reprint = await service.LoadBatchAsync(original.BatchId);

        var savedTag = Assert.Single(reprint.Tags);
        Assert.Equal(200, savedTag.SystemQuantity);
        Assert.Equal(new int?[] { 120, 80 }, savedTag.QuantityRows.Select(row => row.QuantityPerBox));
        Assert.Equal(120, Assert.Single(Assert.Single(revised.Tags).QuantityRows).QuantityPerBox);
        Assert.Equal(200, savedTag.QuantityRows.Sum(row => row.TotalQuantity));
    }

    [Fact]
    public async Task GenerateAsync_RackRangePreservesStockAndIncludesBothEndpoints()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        foreach (string rack in new[] { "R1-00", "R1-01", "R1-05", "R1-10", "R1-11", "R1-010", "R2-05" })
            context.TransactionHistories.Add(CreateHistory("IN", 100, 1,
                new DateTime(2026, 9, 1), "WH1", rack, "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);
        var all = await service.GenerateAsync(new DateOnly(2026, 9, 30), "WH1", "", "", true, "tester");

        var selected = await service.GenerateAsync(new DateOnly(2026, 9, 30),
            "WH1", "R1-01", "", true, "tester", rackEndFilter: "R1-10");

        Assert.Equal(new[] { "R1-01", "R1-05", "R1-10" }, selected.Select(tag => tag.RackLocation));
        Assert.Equal(300, selected.Sum(tag => tag.SystemQuantity));
        Assert.All(selected, tag =>
        {
            var original = all.Single(item => item.RackLocation == tag.RackLocation);
            Assert.Equal(original.TagNumber, tag.TagNumber);
            Assert.Equal(original.SystemQuantity, tag.SystemQuantity);
            Assert.Equal(original.SystemBoxes, tag.SystemBoxes);
        });
        Assert.False(context.ChangeTracker.HasChanges());
    }

    [Fact]
    public async Task Snapshot_RackRangesHaveIndependentScopesAndReprintSavedBalances()
    {
        await using var context = CreateContext();
        context.Products.Add(CreateProduct("PART-001", "Finished Part", 100));
        foreach (string rack in new[] { "R1-01", "R1-05", "R1-10", "R2-01" })
            context.TransactionHistories.Add(CreateHistory("IN", 100, 1,
                new DateTime(2026, 9, 1), "WH1", rack, "9151"));
        await context.SaveChangesAsync();
        var service = new MonthEndCheckTagService(context);
        var cutoff = new DateOnly(2026, 9, 30);
        await service.CreateSnapshotAsync(cutoff, "WH1", false, "", true, "tester");
        await service.CreateSnapshotAsync(cutoff, "WH1", true, "R1-01", true, "tester");
        var batch = await service.CreateSnapshotAsync(cutoff, "WH1", true,
            "R1-01", true, "tester", rackEndLocation: "R1-10");

        var latest = await service.FindLatestBatchAsync(cutoff, "WH1", true,
            " r1-01 ", rackEndLocation: "r1-10");
        Assert.NotNull(latest);
        Assert.Equal(batch.BatchId, latest.BatchId);
        Assert.Equal(1, latest.Revision);
        Assert.Equal("Racks: R1-01 to R1-10", latest.Scope);
        Assert.Null(await service.FindLatestBatchAsync(cutoff, "WH1", true,
            "R1-01", rackEndLocation: "R1-05"));

        context.TransactionHistories.Add(CreateHistory("OUT", 100, 1,
            new DateTime(2026, 9, 2), "WH1", "R1-05", "9151"));
        await context.SaveChangesAsync();
        var reprint = await service.LoadBatchAsync(batch.BatchId);
        Assert.Equal(new[] { "R1-01", "R1-05", "R1-10" }, reprint.Tags.Select(tag => tag.RackLocation));
        Assert.Equal(300, reprint.Tags.Sum(tag => tag.SystemQuantity));
        Assert.Equal(batch.Tags.Select(tag => tag.TagNumber), reprint.Tags.Select(tag => tag.TagNumber));
    }

    private static InventoryDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new InventoryDbContext(options);
    }

    private static Product CreateProduct(string partNumber, string partName, int pps) => new()
    {
        Partnumber = partNumber,
        Partname = partName,
        CustomerId = "CUSTOMER",
        Pps = pps
    };

    private static TransactionHistory CreateHistory(
        string transactionType,
        int quantity,
        int boxes,
        DateTime entryDate,
        string warehouse,
        string rack,
        string erpLocation,
        string partNumber = "PART-001") => new()
    {
        TransactionId = Guid.NewGuid(),
        ControlNumber = Guid.NewGuid().ToString("N"),
        Partnumber = partNumber,
        ProdDate = new DateOnly(2026, 9, 1),
        ProdVer = "",
        CustomerId = "CUSTOMER",
        Quantity = quantity,
        Box = boxes,
        EntryDate = entryDate,
        TransactionType = transactionType,
        Location = rack,
        StorageLocation = erpLocation,
        WhId = warehouse,
        Remarks = "Manual",
        Status = "Active",
        InCharge = "tester"
    };
}
