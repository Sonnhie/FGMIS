using FGScanner.Models;
using FGScanner.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FGScanner.Tests;

public class InventoryCardQueryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cards_OmitFullyRemovedPartsDespiteDifferentHistoricalCategoryOrErp(bool differentErp)
    {
        await using var context = CreateContext();
        context.Products.Add(Product("MOVED"));
        context.ActualInventories.AddRange(
            Stock("MOVED", 0, 0),
            Stock("MOVED", 100, 1, location: "B1-01"));
        context.TransactionHistories.AddRange(
            History("IN", differentErp ? "FG" : "BPPS", "9151"),
            History("OUT", "Transfer to B1-01", differentErp ? "9152" : "9151"));
        await context.SaveChangesAsync();
        int numberCalls = 0;
        var queries = new Queries(context, () => { numberCalls++; return "CONTROL"; });

        var cards = await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester");
        var viewerRows = await queries.GetItemByLocation("A1-01", "WH1");

        Assert.Empty(cards);
        Assert.Empty(viewerRows);
        Assert.Equal(0, numberCalls);
        Assert.Equal(2, await context.TransactionHistories.CountAsync());
        Assert.False(context.ChangeTracker.HasChanges());
    }

    [Theory]
    [InlineData("WH1", 125)]
    [InlineData("WH2", 250)]
    public async Task Cards_MatchViewerRackAndWarehouseUsingCurrentSnapshot(string warehouse, int expectedQuantity)
    {
        await using var context = CreateContext();
        context.Products.Add(Product("CURRENT"));
        context.ActualInventories.AddRange(
            Stock("CURRENT", 125, 2, location: " a1-01 ", warehouse: "WH1"),
            Stock("CURRENT", 250, 3, location: "A1-01", warehouse: "WH2"),
            Stock("NEIGHBOR", 100, 1, location: "A1-010", warehouse: warehouse),
            Stock("OTHER-RACK", 100, 1, location: "B1-01", warehouse: warehouse),
            Stock("ZERO", 0, 0, warehouse: warehouse),
            Stock("NEGATIVE", -100, -1, warehouse: warehouse),
            Stock("NO-RACK", 100, 1, location: null, warehouse: warehouse));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var queries = new Queries(context, () => "CONTROL");

        var cards = await queries.GetInventoryCardDataByLocation(" a1-01 ", warehouse, "tester");
        var viewerRows = await queries.GetItemByLocation(" a1-01 ", warehouse);
        int rackQuantity = await queries.GetRackQty(" a1-01 ", warehouse);

        var card = Assert.Single(cards);
        var viewerRow = Assert.Single(viewerRows);
        Assert.Equal("CURRENT", card.PartNo);
        Assert.Equal("A1-01", card.location);
        Assert.Equal(expectedQuantity, card.GrandTotalQuantity);
        Assert.Equal(viewerRow.Quantity, card.GrandTotalQuantity);
        Assert.Equal(viewerRow.TotalBox, card.GrandTotalBoxes);
        Assert.Equal(rackQuantity, card.GrandTotalQuantity);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task Cards_DoNotAddHistoricalOnlyPartsToAnOccupiedRack()
    {
        await using var context = CreateContext();
        context.Products.AddRange(Product("CURRENT"), Product("MOVED"));
        context.ActualInventories.Add(Stock("CURRENT", 70, 1));
        context.TransactionHistories.Add(History("IN", "FG", "9151"));
        await context.SaveChangesAsync();
        var queries = new Queries(context, () => "CONTROL");

        var card = Assert.Single(await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester"));

        Assert.Equal("CURRENT", card.PartNo);
        Assert.Equal(70, card.GrandTotalQuantity);
    }

    [Fact]
    public async Task Cards_KeepErpLocationsSeparateAndPreserveMetadata()
    {
        await using var context = CreateContext();
        var product = Product("CURRENT");
        context.Products.Add(product);
        context.ActualInventories.AddRange(
            Stock("CURRENT", 100, 1, erp: "9151"),
            Stock("CURRENT", 200, 2, erp: "9152"));
        await context.SaveChangesAsync();
        int numberCalls = 0;
        var queries = new Queries(context, () => { numberCalls++; return "EXISTING-FORMAT"; });

        var cards = await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester");

        Assert.Equal(2, cards.Count);
        Assert.Equal(100, cards.Single(card => card.ErpLocation == "9151").GrandTotalQuantity);
        Assert.Equal(200, cards.Single(card => card.ErpLocation == "9152").GrandTotalQuantity);
        Assert.Equal(1, numberCalls);
        Assert.All(cards, card =>
        {
            Assert.Equal("CURRENT", card.PartNo);
            Assert.Equal(product.Id, card.id);
            Assert.Equal(100, card.PPS);
            Assert.Equal("Exact PPS", card.Category);
            Assert.Equal("tester", card.PreparedBy);
            Assert.Equal("EXISTING-FORMAT", card.ControlNumber);
            Assert.Equal(card.GrandTotalQuantity, card.Rows.Sum(row => row.TotalQty));
        });
    }

    [Fact]
    public async Task Cards_KeepProductionDatesVersionsAndCustomersAsSeparateRows()
    {
        await using var context = CreateContext();
        context.Products.Add(Product("CURRENT"));
        var otherVersion = Stock("CURRENT", 200, 2);
        otherVersion.ProdVer = "B";
        var otherDate = Stock("CURRENT", 300, 3);
        otherDate.ProdDate = new DateOnly(2026, 10, 2);
        var otherCustomer = Stock("CURRENT", 400, 4);
        otherCustomer.Customer = "OTHER";
        context.ActualInventories.AddRange(Stock("CURRENT", 100, 1), otherVersion, otherDate, otherCustomer);
        await context.SaveChangesAsync();
        var queries = new Queries(context, () => "CONTROL");

        var card = Assert.Single(await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester"));

        Assert.Equal(4, card.Rows.Count);
        Assert.Equal(new[] { "10-01-26", "10-01-26", "10-01-26", "10-02-26" }, card.Rows.Select(row => row.LotNo));
        Assert.Equal(new[] { 100, 200, 300, 400 }, card.Rows.Select(row => row.TotalQty).OrderBy(qty => qty));
        Assert.Equal(1000, card.GrandTotalQuantity);
        Assert.Equal(10, card.GrandTotalBoxes);
    }

    [Fact]
    public async Task Cards_ClassifyRemainingStockAndPreservePartialBoxQuantities()
    {
        await using var context = CreateContext();
        context.Products.Add(Product("CURRENT"));
        var explicitBpps = Stock("CURRENT", 100, 1);
        explicitBpps.Remarks = "BPPS";
        var partialBoxes = Stock("CURRENT", 241, 3);
        partialBoxes.ProdDate = new DateOnly(2026, 10, 2);
        var exact = Stock("CURRENT", 200, 2);
        exact.ProdDate = new DateOnly(2026, 10, 3);
        context.ActualInventories.AddRange(explicitBpps, partialBoxes, exact);
        await context.SaveChangesAsync();
        var queries = new Queries(context, () => "CONTROL");

        var cards = await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester");
        var viewerRows = await queries.GetItemByLocation("A1-01", "WH1");

        Assert.Equal(2, cards.Count);
        var bpps = cards.Single(card => card.Category == "BPPS");
        Assert.Equal(341, bpps.GrandTotalQuantity);
        Assert.Equal(4, bpps.GrandTotalBoxes);
        Assert.Equal(241, bpps.Rows.Single(row => row.LotNo == "10-02-26").TotalQty);
        Assert.Equal(200, cards.Single(card => card.Category == "Exact PPS").GrandTotalQuantity);
        Assert.Equal(viewerRows.Sum(row => row.Quantity), cards.Sum(card => card.GrandTotalQuantity));
        Assert.Equal(viewerRows.Sum(row => row.TotalBox), cards.Sum(card => card.GrandTotalBoxes));
    }

    [Fact]
    public async Task Cards_PreservePositiveQuantityWhenProductOrBoxesAreUnavailable()
    {
        await using var context = CreateContext();
        context.ActualInventories.Add(Stock("LEGACY", 17, 0));
        await context.SaveChangesAsync();
        var queries = new Queries(context, () => "CONTROL");

        var card = Assert.Single(await queries.GetInventoryCardDataByLocation("A1-01", "WH1", "tester"));

        Assert.Equal("BPPS", card.Category);
        Assert.Equal(0, card.PPS);
        Assert.Equal(0, card.GrandTotalBoxes);
        Assert.Equal(17, card.GrandTotalQuantity);
        Assert.Equal(17, Assert.Single(card.Rows).TotalQty);
    }

    [Theory]
    [InlineData(null, "WH1")]
    [InlineData(" ", "WH1")]
    [InlineData("A1-01", null)]
    [InlineData("A1-01", " ")]
    public async Task Cards_InvalidLocationOrWarehouse_ReturnNoCards(string? rack, string? warehouse)
    {
        await using var context = CreateContext();
        var queries = new Queries(context, () => throw new InvalidOperationException("No number should be allocated."));

        Assert.Empty(await queries.GetInventoryCardDataByLocation(rack!, warehouse!, "tester"));
    }

    private static CardTestContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return new CardTestContext(options);
    }

    private sealed class CardTestContext(DbContextOptions<InventoryDbContext> options) : InventoryDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            // The production snapshot is keyless/read-only. A test-only key allows seeding it in memory.
            modelBuilder.Entity<ActualInventory>().HasKey(item => item.Id);
        }
    }

    private static Product Product(string part) => new()
    {
        Partnumber = part, Partname = "Test product", CustomerId = "CUSTOMER", Pps = 100
    };

    private static ActualInventory Stock(string part, int quantity, int boxes,
        string? location = "A1-01", string warehouse = "WH1", string erp = "9151") => new()
    {
        Partnumber = part, Quantity = quantity, TotalBox = boxes, Location = location!,
        WhId = warehouse, StorageLocation = erp, ProdDate = new DateOnly(2026, 10, 1),
        ProdVer = "A", Customer = "CUSTOMER", Remarks = "FG"
    };

    private static TransactionHistory History(string direction, string remarks, string erp) => new()
    {
        Partnumber = "MOVED", Quantity = 100, Box = 1, Location = "A1-01", WhId = "WH1",
        StorageLocation = erp, ProdDate = new DateOnly(2026, 10, 1), ProdVer = "A",
        CustomerId = "CUSTOMER", TransactionType = direction, Remarks = remarks,
        EntryDate = new DateTime(2026, 10, 1), TransactionId = Guid.NewGuid(), Status = "Active"
    };
}
