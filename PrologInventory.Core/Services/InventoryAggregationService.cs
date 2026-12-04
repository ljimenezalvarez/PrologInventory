using PrologInventory.Core.Models;

namespace PrologInventory.Core.Services;

public sealed class InventoryAggregationService(IInventoryRepository client)
        : IInventoryAggregationService
{
    private readonly IInventoryRepository _client = client ?? throw new ArgumentNullException(nameof(client));

    public async Task<OperationResult<InventoryAggregationResponse>> GetAggregationAsync(CancellationToken cancellationToken = default)
    {
        var recordsResult = await _client.GetAllRecordsAsync(cancellationToken);
        if (!recordsResult.IsSuccess)
            return OperationResult<InventoryAggregationResponse>.Failure(
                recordsResult.ErrorMessage ?? "Unable to retrieve inventory records.");

        var records = recordsResult.Value!;

        var categories = records
            .Where(record => record.Quantity > 0)
            .GroupBy(record => NormalizeCategory(record.Category), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var items = group
                    .OrderBy(record => record.Id)
                    .ToList();
                var categoryName = group
                    .Select(record => NormalizeCategory(record.Category))
                    .OrderBy(category => category, StringComparer.Ordinal)
                    .First();

                var mostRecentlyUpdated = items
                    .OrderByDescending(record => record.LastUpdated)
                    .ThenBy(record => record.Id)
                    .First();

                return new CategoryAggregation
                {
                    Category = categoryName,

                    TotalInventoryValue = items.Sum(
                        record => record.Price * record.Quantity),

                    AvailableRecordCount = items.Count,

                    MostRecentlyUpdated = mostRecentlyUpdated,

                    Items = items
                };
            })
            .OrderBy(category => category.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(category => category.Category, StringComparer.Ordinal)
            .ToList();

        return OperationResult<InventoryAggregationResponse>.Success(new InventoryAggregationResponse { Categories = categories });
    }

    private static string NormalizeCategory(string category)
    {
        var normalized = System.Net.WebUtility.HtmlDecode(category).Trim();
        var headingMarkerLength = normalized.TakeWhile(character => character == '#').Count();

        if (headingMarkerLength > 0 &&
            headingMarkerLength < normalized.Length &&
            char.IsWhiteSpace(normalized[headingMarkerLength]))
        {
            normalized = normalized[(headingMarkerLength + 1)..].TrimStart().TrimEnd();
        }

        return normalized;
    }
}
