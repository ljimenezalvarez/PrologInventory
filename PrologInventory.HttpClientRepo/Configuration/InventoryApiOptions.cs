namespace PrologInventory.HttpClientRepo.Configuration;

public sealed class InventoryApiOptions
{
    public const string SectionName = "InventoryApi";

    public string BaseUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;

    public string ApiKeyHeader { get; set; } = "X-Api-Key";

    public int PageSize { get; set; } = 25;

    public int MaxRetries { get; set; } = 3;

    public int MaxConcurrentRequests { get; set; } = 4;
}
