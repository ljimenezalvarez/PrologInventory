namespace PrologInventory.Core.Models;

public sealed class InventoryAggregationResponse
{
    public required IReadOnlyList<CategoryAggregation> Categories
    { get; init; }
}