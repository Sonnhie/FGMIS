namespace FGScanner.DTOs
{
    public sealed class InventoryCheckTagQuantityRow
    {
        // Null means the ledger has a balance but cannot establish its box contents.
        public int? QuantityPerBox { get; set; }
        public int Boxes { get; set; }
        public int TotalQuantity { get; set; }
    }
}
