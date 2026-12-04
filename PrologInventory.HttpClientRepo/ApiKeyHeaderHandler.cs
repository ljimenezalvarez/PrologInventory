using Microsoft.Extensions.Options;
using PrologInventory.HttpClientRepo.Configuration;

namespace PrologInventory.HttpClientRepo;

public sealed class InventoryApiKeyHandler(IOptionsMonitor<InventoryApiOptions> optionsMonitor)
    : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var options = optionsMonitor.CurrentValue;

        if (!string.IsNullOrWhiteSpace(options.ApiKey) &&
            !string.IsNullOrWhiteSpace(options.ApiKeyHeader) &&
            !request.Headers.Contains(options.ApiKeyHeader))
        {
            request.Headers.TryAddWithoutValidation(options.ApiKeyHeader, options.ApiKey);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
