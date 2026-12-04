using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PrologInventory.Core.Services;
using PrologInventory.HttpClientRepo.Configuration;

namespace PrologInventory.HttpClientRepo.Extensions;

public static class DependencyInjection
{
    public static IServiceCollection AddPrologInventory(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<InventoryApiOptions>()
            .Bind(configuration.GetSection(InventoryApiOptions.SectionName))
            .Validate(
                options => Uri.TryCreate(
                    options.BaseUrl,
                    UriKind.Absolute,
                    out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp ||
                     uri.Scheme == Uri.UriSchemeHttps),
                "Inventory API BaseUrl must be an absolute HTTP or HTTPS URL.")
            .Validate(
                options => options.PageSize is >= 1 and <= 25,
                "PageSize must be between 1 and 25.")
            .Validate(
                options => options.MaxRetries is >= 0 and <= 10,
                "MaxRetries must be between 0 and 10.")
            .Validate(
                options => options.MaxConcurrentRequests is >= 1 and <= 16,
                "MaxConcurrentRequests must be between 1 and 16.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.ApiKeyHeader),
                "Inventory API key header is required.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.ApiKey), "Inventory API key is required.")
            .ValidateOnStart();

        services
            .AddTransient<InventoryApiKeyHandler>()
            .AddHttpClient<IInventoryRepository, InventoryApiClient>((serviceProvider, client) =>
            {
                var options = serviceProvider
                    .GetRequiredService<IOptions<InventoryApiOptions>>()
                    .Value;

                client.BaseAddress = new Uri(options.BaseUrl);
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .AddHttpMessageHandler<InventoryApiKeyHandler>();

        services.AddScoped<IInventoryAggregationService, InventoryAggregationService>();

        return services;
    }
}
