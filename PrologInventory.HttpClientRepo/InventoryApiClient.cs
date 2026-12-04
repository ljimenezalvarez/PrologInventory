using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PrologInventory.Core.Models;
using PrologInventory.Core.Services;
using PrologInventory.HttpClientRepo.Configuration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PrologInventory.HttpClientRepo;

public sealed class InventoryApiClient(
    HttpClient httpClient,
    IOptions<InventoryApiOptions> options,
    ILogger<InventoryApiClient> logger) : IInventoryRepository
{
    private readonly HttpClient _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    private readonly InventoryApiOptions _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    private readonly ILogger<InventoryApiClient> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsAsync(
        CancellationToken cancellationToken = default)
    {
        var records = new List<InventoryRecord>();
        var recordsRetrieved = 0;
        var expectedTotalPages = 0;
        var expectedTotalRecords = 0;

        for (var page = 1; ; page++)
        {
            var pageResult = await GetPageWithRetryAsync(page, cancellationToken);
            if (!pageResult.IsSuccess)
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(
                    pageResult.ErrorMessage ?? $"Unable to retrieve inventory page {page}.");

            var response = pageResult.Value!;
            var validationError = ValidatePage(response, page);
            if (validationError is not null)
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(validationError);

            if (page == 1)
            {
                expectedTotalPages = response.TotalPages;
                expectedTotalRecords = response.TotalRecords;
            }
            else if (response.TotalPages != expectedTotalPages ||
                     response.TotalRecords != expectedTotalRecords)
            {
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(
                    "Pagination metadata changed during retrieval.");
            }

            foreach (var record in response.Records!)
            {
                recordsRetrieved++;
                records.Add(record);
            }

            _logger.LogInformation("Retrieved page {Page} of {TotalPages}.", page, expectedTotalPages);

            if (page == expectedTotalPages)
                break;
        }

        return CreateRecordResult(records, recordsRetrieved, expectedTotalRecords);
    }

    public async Task<OperationResult<IReadOnlyList<InventoryRecord>>> GetAllRecordsInParallelAsync(
        CancellationToken cancellationToken = default)
    {
        var firstPageResult = await GetPageWithRetryAsync(1, cancellationToken);
        if (!firstPageResult.IsSuccess)
            return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(
                firstPageResult.ErrorMessage ?? "Unable to retrieve inventory page 1.");

        var firstPage = firstPageResult.Value!;
        var firstPageError = ValidatePage(firstPage, 1);
        if (firstPageError is not null)
            return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(firstPageError);

        if (firstPage.TotalPages == 1)
            return CreateRecordResult(
                firstPage.Records!,
                firstPage.Records!.Count,
                firstPage.TotalRecords);

        using var concurrencyLimit = new SemaphoreSlim(_options.MaxConcurrentRequests);
        var pageTasks = Enumerable.Range(2, firstPage.TotalPages - 1)
            .Select(page => GetPageWithConcurrencyLimitAsync(page, concurrencyLimit, cancellationToken))
            .ToArray();

        var pageResults = await Task.WhenAll(pageTasks);
        var allRecords = new List<InventoryRecord>(firstPage.Records!);

        for (var index = 0; index < pageResults.Length; index++)
        {
            var page = index + 2;
            var pageResult = pageResults[index];
            if (!pageResult.IsSuccess)
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(
                    pageResult.ErrorMessage ?? $"Unable to retrieve inventory page {page}.");

            var response = pageResult.Value!;
            var validationError = ValidatePage(response, page);
            if (validationError is not null)
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(validationError);

            if (response.TotalPages != firstPage.TotalPages ||
                response.TotalRecords != firstPage.TotalRecords)
            {
                return OperationResult<IReadOnlyList<InventoryRecord>>.Failure(
                    "Pagination metadata changed during retrieval.");
            }

            allRecords.AddRange(response.Records!);
            _logger.LogInformation("Retrieved page {Page} of {TotalPages}.", page, firstPage.TotalPages);
        }

        return CreateRecordResult(allRecords, allRecords.Count, firstPage.TotalRecords);
    }

    private async Task<OperationResult<InventoryApiResponse>> GetPageWithConcurrencyLimitAsync(
        int page,
        SemaphoreSlim concurrencyLimit,
        CancellationToken cancellationToken)
    {
        await concurrencyLimit.WaitAsync(cancellationToken);
        try
        {
            return await GetPageWithRetryAsync(page, cancellationToken);
        }
        finally
        {
            concurrencyLimit.Release();
        }
    }

    private OperationResult<IReadOnlyList<InventoryRecord>> CreateRecordResult(
        IEnumerable<InventoryRecord> records,
        int recordsRetrieved,
        int expectedTotalRecords)
    {
        var recordsById = new Dictionary<int, InventoryRecord>();
        foreach (var record in records)
        {
            if (!recordsById.TryGetValue(record.Id, out var existingRecord) ||
                record.LastUpdated > existingRecord.LastUpdated)
            {
                recordsById[record.Id] = record;
            }
        }

        if (recordsRetrieved != expectedTotalRecords)
        {
            _logger.LogWarning(
                "Inventory API reported {ExpectedTotalRecords} records, but {RecordsRetrieved} were received.",
                expectedTotalRecords,
                recordsRetrieved);
        }

        return OperationResult<IReadOnlyList<InventoryRecord>>.Success(recordsById.Values.ToList());
    }

    private async Task<OperationResult<InventoryApiResponse>> GetPageWithRetryAsync(
        int page,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"/api/records?page={page}&pageSize={_options.PageSize}");

                response = await _httpClient.SendAsync(
                    request,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Network error retrieving page {Page}.", page);
                return OperationResult<InventoryApiResponse>.Failure(
                    $"Unable to retrieve inventory page {page}: {ex.Message}");
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "HTTP timeout retrieving page {Page}.", page);
                return OperationResult<InventoryApiResponse>.Failure(
                    $"Timed out retrieving inventory page {page}: {ex.Message}");
            }

            using (response)
            {
                if (IsTransient(response.StatusCode))
                {
                    if (attempt == _options.MaxRetries)
                        return OperationResult<InventoryApiResponse>.Failure(
                            $"Inventory API returned HTTP {(int)response.StatusCode} after {attempt + 1} attempt(s).");

                    _logger.LogWarning(
                        "Transient HTTP status {Status}. Retrying page {Page}.",
                        response.StatusCode,
                        page);
                    await Task.Delay(GetRetryDelay(attempt, response.Headers.RetryAfter), cancellationToken);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    return OperationResult<InventoryApiResponse>.Failure(
                        $"Inventory API returned HTTP {(int)response.StatusCode}.");

                try
                {
                    var result = await response.Content.ReadFromJsonAsync<InventoryApiResponse>(
                        cancellationToken: cancellationToken);

                    return result is null
                        ? OperationResult<InventoryApiResponse>.Failure(
                            $"Inventory API returned an empty response for page {page}.")
                        : OperationResult<InventoryApiResponse>.Success(result);
                }
                catch (JsonException ex)
                {
                    return OperationResult<InventoryApiResponse>.Failure(
                        $"Inventory API returned invalid JSON for page {page}: {ex.Message}");
                }
            }
        }

        return OperationResult<InventoryApiResponse>.Failure(
            $"Unable to retrieve inventory page {page}.");
    }

    private static bool IsTransient(HttpStatusCode statusCode) =>
        statusCode == HttpStatusCode.RequestTimeout ||
        statusCode == HttpStatusCode.TooManyRequests ||
        ((int)statusCode >= 500 && (int)statusCode < 600);

    private static TimeSpan GetRetryDelay(int attempt, RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter?.Delta is { } delta)
            return ClampRetryDelay(delta);

        if (retryAfter?.Date is { } date)
            return ClampRetryDelay(date - DateTimeOffset.UtcNow);

        return TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), 10));
    }

    private static TimeSpan ClampRetryDelay(TimeSpan delay) =>
        delay < TimeSpan.Zero
            ? TimeSpan.Zero
            : delay > TimeSpan.FromSeconds(30)
                ? TimeSpan.FromSeconds(30)
                : delay;

    private string? ValidatePage(InventoryApiResponse response, int requestedPage)
    {
        if (response.Page != requestedPage)
            return $"Requested page {requestedPage}, received {response.Page}.";

        if (response.PageSize != _options.PageSize)
            return "Unexpected page size returned by Inventory API.";

        if (response.TotalRecords < 0)
            return "Invalid pagination metadata: totalRecords cannot be negative.";

        var expectedPages = Math.Max(1, (int)Math.Ceiling(
            response.TotalRecords / (double)_options.PageSize));

        if (response.TotalPages != expectedPages || response.TotalPages < requestedPage)
            return "Invalid pagination metadata.";

        if (response.Records is null)
            return "Inventory API returned a null records collection.";

        return null;
    }
}
