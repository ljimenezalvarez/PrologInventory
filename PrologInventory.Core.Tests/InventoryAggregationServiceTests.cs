using PrologInventory.Core.Models;
using PrologInventory.Core.Services;
using Xunit;

namespace PrologInventory.Core.Tests;

public sealed class InventoryAggregationServiceTests
{
    [Fact]
    public async Task Aggregates_available_records_and_ignores_zero_quantity()
    {
        var repository = new StubInventoryRepository(
        [
            new InventoryRecord(2, "Second", "Tools", 2.50m, 4, DateTimeOffset.Parse("2026-10-02T00:00:00Z")),
            new InventoryRecord(1, "First", "Tools", 10m, 1, DateTimeOffset.Parse("2026-10-01T00:00:00Z")),
            new InventoryRecord(3, "Empty", "Tools", 999m, 0, DateTimeOffset.Parse("2026-10-03T00:00:00Z")),
            new InventoryRecord(4, "Cable", "Electronics", 5m, 2, DateTimeOffset.Parse("2026-10-04T00:00:00Z"))
        ]);

        var result = await new InventoryAggregationService(repository).GetAggregationAsync();

        Assert.True(result.IsSuccess);
        var aggregation = result.Value!;
        Assert.Equal(new[] { "Electronics", "Tools" }, aggregation.Categories.Select(category => category.Category));

        var tools = aggregation.Categories[1];
        Assert.Equal(20m, tools.TotalInventoryValue);
        Assert.Equal(2, tools.AvailableRecordCount);
        Assert.Equal(2, tools.MostRecentlyUpdated.Id);
        Assert.Equal(new[] { 1, 2 }, tools.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task Returns_empty_categories_when_no_stock_is_available()
    {
        var repository = new StubInventoryRepository(
        [new InventoryRecord(1, "Empty", "Tools", 1m, 0, DateTimeOffset.UtcNow)]);

        var result = await new InventoryAggregationService(repository).GetAggregationAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Categories);
    }

    private sealed class StubInventoryRepository(IReadOnlyList<InventoryRecord> records) : IInventoryRepository
    {
        public Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsAsync(
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(OperationResult<IReadOnlyList<InventoryRecord>>.Success(records));
        }

        public Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsInParallelAsync(
            CancellationToken cancellationToken = default) => GetAllRecordsAsync(cancellationToken);
    }
}
