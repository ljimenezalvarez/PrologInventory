using PrologInventory.Core.Models;

namespace PrologInventory.Core.Services;

public interface IInventoryAggregationService
{
    Task<OperationResult<InventoryAggregationResponse>> GetAggregationAsync(CancellationToken cancellationToken = default);
}
