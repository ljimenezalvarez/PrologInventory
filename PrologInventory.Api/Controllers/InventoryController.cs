using Microsoft.AspNetCore.Mvc;
using PrologInventory.Core.Services;

namespace PrologInventory.Api.Controllers;

[ApiController]
[Route("api/inventory")]
public sealed class InventoryController(
    IInventoryAggregationService service,
    ILogger<InventoryController> logger) : ControllerBase
{
    private readonly IInventoryAggregationService _service = service ?? throw new ArgumentNullException(nameof(service));
    private readonly ILogger<InventoryController> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    [HttpGet("aggregation")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetAggregation(CancellationToken cancellationToken)
    {
        var result = await _service.GetAggregationAsync(cancellationToken);

        if (!result.IsSuccess)
        {
            _logger.LogError(
                "Unable to retrieve inventory aggregation: {ErrorMessage}",
                result.ErrorMessage);

            return StatusCode(
                StatusCodes.Status502BadGateway,
                new
                {
                    error = "Inventory service is currently unavailable.",
                    details = result.ErrorMessage
                });
        }

        return Ok(result.Value);
    }
}
