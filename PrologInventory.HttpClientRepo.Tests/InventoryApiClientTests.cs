using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PrologInventory.Core.Models;
using PrologInventory.HttpClientRepo;
using PrologInventory.HttpClientRepo.Configuration;
using Xunit;

namespace PrologInventory.HttpClientRepo.Tests;

public sealed class InventoryApiClientTests
{
    [Fact]
    public async Task Retries_transient_response_and_fetches_every_page()
    {
        var requests = new List<string>();
        var handler = new StubHandler((request, _) =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            if (requests.Count == 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

            var page = requests.Count == 2 ? 1 : 2;
            var records = page == 1
                ? new[] { new InventoryRecord(1, "One", "Tools", 2m, 1, DateTimeOffset.UtcNow) }
                : new[] { new InventoryRecord(2, "Two", "Tools", 3m, 2, DateTimeOffset.UtcNow) };

            return Task.FromResult(JsonResponse(new InventoryApiResponse
            {
                Records = records.ToList(),
                Page = page,
                PageSize = 1,
                TotalPages = 2,
                TotalRecords = 2
            }));
        });
        var client = CreateClient(handler, pageSize: 1, maxRetries: 1);

        var result = await client.GetAllRecordsAsync();

        Assert.True(result.IsSuccess);
        var records = result.Value!;
        Assert.Equal(2, records.Count);
        Assert.Equal(3, requests.Count);
        Assert.Contains("page=2&pageSize=1", requests[2]);
    }

    [Fact]
    public async Task Returns_failure_result_when_retry_budget_is_exhausted()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)));
        var client = CreateClient(handler, pageSize: 25, maxRetries: 0);

        var result = await client.GetAllRecordsAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("HTTP 503", result.ErrorMessage);
    }

    [Fact]
    public async Task Accepts_more_records_than_requested_page_size_when_dataset_is_complete_and_unique()
    {
        var page = 0;
        var handler = new StubHandler((_, _) =>
        {
            page++;
            var records = page == 1
                ? new[]
                {
                    new InventoryRecord(1, "One", "Tools", 2m, 1, DateTimeOffset.UtcNow),
                    new InventoryRecord(2, "Two", "Tools", 3m, 1, DateTimeOffset.UtcNow)
                }
                : Array.Empty<InventoryRecord>();

            return Task.FromResult(JsonResponse(new InventoryApiResponse
            {
                Records = records.ToList(),
                Page = page,
                PageSize = 1,
                TotalPages = 2,
                TotalRecords = 2
            }));
        });
        var client = CreateClient(handler, pageSize: 1, maxRetries: 0);

        var result = await client.GetAllRecordsAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { 1, 2 }, result.Value!.Select(record => record.Id));
    }

    [Fact]
    public async Task Keeps_the_most_recent_record_when_an_id_is_duplicated()
    {
        var page = 0;
        var handler = new StubHandler((_, _) =>
        {
            page++;
            var oldUpdatedAt = DateTimeOffset.Parse("2026-10-01T00:00:00Z");
            var newUpdatedAt = DateTimeOffset.Parse("2026-10-02T00:00:00Z");
            var records = page switch
            {
                1 => new[]
                {
                    new InventoryRecord(1, "One", "Tools", 2m, 1, oldUpdatedAt),
                    new InventoryRecord(2, "Old Two", "Tools", 3m, 1, oldUpdatedAt)
                },
                2 => new[]
                {
                    new InventoryRecord(2, "Updated Two", "Tools", 4m, 2, newUpdatedAt)
                },
                _ => Array.Empty<InventoryRecord>()
            };

            return Task.FromResult(JsonResponse(new InventoryApiResponse
            {
                Records = records.ToList(),
                Page = page,
                PageSize = 1,
                TotalPages = 3,
                TotalRecords = 3
            }));
        });
        var client = CreateClient(handler, pageSize: 1, maxRetries: 0);

        var result = await client.GetAllRecordsAsync();

        Assert.True(result.IsSuccess);
        var recordsById = result.Value!.ToDictionary(record => record.Id);
        Assert.Equal(2, recordsById.Count);
        Assert.Equal("Updated Two", recordsById[2].Name);
        Assert.Equal(DateTimeOffset.Parse("2026-10-02T00:00:00Z"), recordsById[2].LastUpdated);
    }

    [Fact]
    public async Task Returns_received_records_when_count_differs_from_total_records()
    {
        var page = 0;
        var handler = new StubHandler((_, _) =>
        {
            page++;
            var records = page switch
            {
                1 => new[] { new InventoryRecord(1, "One", "Tools", 2m, 1, DateTimeOffset.UtcNow) },
                2 => new[] { new InventoryRecord(2, "Two", "Tools", 3m, 1, DateTimeOffset.UtcNow) },
                _ => Array.Empty<InventoryRecord>()
            };

            return Task.FromResult(JsonResponse(new InventoryApiResponse
            {
                Records = records.ToList(),
                Page = page,
                PageSize = 1,
                TotalPages = 3,
                TotalRecords = 3
            }));
        });
        var client = CreateClient(handler, pageSize: 1, maxRetries: 0);

        var result = await client.GetAllRecordsAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { 1, 2 }, result.Value!.Select(record => record.Id));
    }

    [Fact]
    public async Task Fetches_remaining_pages_in_parallel_with_a_concurrency_limit()
    {
        var activeRequests = 0;
        var peakConcurrentRequests = 0;
        var handler = new StubHandler(async (request, cancellationToken) =>
        {
            var page = int.Parse(request.RequestUri!.Query.Split('&')[0]["?page=".Length..]);
            var active = Interlocked.Increment(ref activeRequests);

            while (true)
            {
                var peak = Volatile.Read(ref peakConcurrentRequests);
                if (active <= peak ||
                    Interlocked.CompareExchange(ref peakConcurrentRequests, active, peak) == peak)
                {
                    break;
                }
            }

            try
            {
                if (page > 1)
                    await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);

                return JsonResponse(new InventoryApiResponse
                {
                    Records = [new InventoryRecord(page, $"Item {page}", "Tools", 1m, 1, DateTimeOffset.UtcNow)],
                    Page = page,
                    PageSize = 1,
                    TotalPages = 4,
                    TotalRecords = 4
                });
            }
            finally
            {
                Interlocked.Decrement(ref activeRequests);
            }
        });
        var client = CreateClient(handler, pageSize: 1, maxRetries: 0, maxConcurrentRequests: 2);

        var result = await client.GetAllRecordsInParallelAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { 1, 2, 3, 4 }, result.Value!.Select(record => record.Id));
        Assert.Equal(2, peakConcurrentRequests);
    }

    [Fact]
    public async Task Returns_failure_result_after_final_transport_failure()
    {
        var handler = new StubHandler((_, _) => Task.FromException<HttpResponseMessage>(
            new HttpRequestException("Connection refused.")));
        var client = CreateClient(handler, pageSize: 25, maxRetries: 0);

        var result = await client.GetAllRecordsAsync();

        Assert.False(result.IsSuccess);
        Assert.Contains("Unable to retrieve inventory page 1", result.ErrorMessage);
    }

    private static InventoryApiClient CreateClient(
        HttpMessageHandler handler,
        int pageSize,
        int maxRetries,
        int maxConcurrentRequests = 4)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://inventory.example/") };
        var options = Options.Create(new InventoryApiOptions
        {
            BaseUrl = "https://inventory.example/",
            PageSize = pageSize,
            MaxRetries = maxRetries,
            MaxConcurrentRequests = maxConcurrentRequests,
            ApiKey = "test-key"
        });

        return new InventoryApiClient(httpClient, options, NullLogger<InventoryApiClient>.Instance);
    }

    private static HttpResponseMessage JsonResponse(InventoryApiResponse value) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(value)
    };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => send(request, cancellationToken);
    }
}
