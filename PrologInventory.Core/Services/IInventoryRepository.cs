using PrologInventory.Core.Models;

namespace PrologInventory.Core.Services;

public interface IInventoryRepository
{
    Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsInParallelAsync(CancellationToken cancellationToken = default);
}
