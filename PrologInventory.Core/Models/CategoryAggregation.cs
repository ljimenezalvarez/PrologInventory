namespace PrologInventory.Core.Models;

public sealed class CategoryAggregation
{
    public required string Category { get; init; }

    public decimal TotalInventoryValue { get; init; }

    public int AvailableRecordCount { get; init; }

    public required InventoryRecord MostRecentlyUpdated { get; init; }

    public required IReadOnlyList<InventoryRecord> Items { get; init; }
}