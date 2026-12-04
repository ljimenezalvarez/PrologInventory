using PrologInventory.Core.Models;

namespace PrologInventory.Core.Services;

public sealed class InventoryAggregationService(IInventoryRepository client)
        : IInventoryAggregationService
{
    private readonly IInventoryRepository _client = client ?? throw new ArgumentNullException(nameof(client));

    public async Task<OperationResult<InventoryAggregationResponse>> GetAggregationAsync(CancellationToken cancellationToken = default)
    {
        //var recordsResult = await _client.GetAllRecordsInParallelAsync(cancellationToken);
        var recordsResult = await _client.GetAllRecordsAsync(cancellationToken);
        if (!recordsResult.IsSuccess)
            return OperationResult<InventoryAggregationResponse>.Failure(
                recordsResult.ErrorMessage ?? "Unable to retrieve inventory records.");

        var records = recordsResult.Value!;

        var categories = records
            .Where(record => record.Quantity > 0)
            .GroupBy(record => record.Category)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                var items = group
                    .OrderBy(record => record.Id)
                    .ToList();

                var mostRecentlyUpdated = items
                    .OrderByDescending(record => record.LastUpdated)
                    .ThenBy(record => record.Id)
                    .First();

                return new CategoryAggregation
                {
                    Category = group.Key,

                    TotalInventoryValue = items.Sum(
                        record => record.Price * record.Quantity),

                    AvailableRecordCount = items.Count,

                    MostRecentlyUpdated = mostRecentlyUpdated,

                    Items = items
                };
            })
            .ToList();

        return OperationResult<InventoryAggregationResponse>.Success(new InventoryAggregationResponse { Categories = categories });
    }
}
