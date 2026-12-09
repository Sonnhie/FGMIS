using FGScanner.DTOs;
using System.Collections.Generic;
using System.Linq;

namespace FGScanner.Util
{
    public static class CheckTagQuantityUtility
    {
        public static List<InventoryCheckTagQuantityRow> MissingDetails(int quantity, int boxes) => new()
        {
            new() { Boxes = boxes, TotalQuantity = quantity }
        };

        public static List<InventoryCheckTagQuantityRow> GroupRows(
            IEnumerable<InventoryCheckTagQuantityRow> rows) => rows
            .GroupBy(row => row.QuantityPerBox)
            .Select(group => new InventoryCheckTagQuantityRow
            {
                QuantityPerBox = group.Key,
                Boxes = group.Sum(row => row.Boxes),
                TotalQuantity = group.Sum(row => row.TotalQuantity)
            })
            .OrderBy(row => row.QuantityPerBox.HasValue ? 0 : 1)
            .ThenByDescending(row => row.QuantityPerBox)
            .ToList();

        public static List<InventoryCheckTagQuantityRow> GetRows(InventoryCheckTagData tag)
        {
            if (tag.SystemBoxes == 1 && tag.SystemQuantity > 0)
            {
                return new()
                {
                    new() { QuantityPerBox = tag.SystemQuantity, Boxes = 1, TotalQuantity = tag.SystemQuantity }
                };
            }

            var rows = tag.QuantityRows;
            // A whole-number average can hide mixed contents when there are multiple boxes.
            if (rows == null || rows.Count == 0 || rows.Any(row => row == null ||
                row.Boxes < 0 || row.TotalQuantity <= 0 ||
                (row.QuantityPerBox.HasValue && (row.QuantityPerBox <= 0 || row.Boxes <= 0 ||
                    (long)row.QuantityPerBox.Value * row.Boxes != row.TotalQuantity))) ||
                rows.Sum(row => (long)row.TotalQuantity) != tag.SystemQuantity ||
                rows.Sum(row => (long)row.Boxes) != tag.SystemBoxes)
            {
                return MissingDetails(tag.SystemQuantity, tag.SystemBoxes);
            }

            return GroupRows(rows);
        }
    }
}
