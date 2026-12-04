# Prolog Inventory Aggregation Service

A .NET 10 LTS HTTP service that retrieves all pages from the upstream Inventory API, checks the returned dataset, and exposes category totals at `GET /api/inventory/aggregation`.

## Configure and run

Install the .NET 10 SDK. The upstream base URL and request settings are in `PrologInventory.Api/appsettings.json`. Set the API key with .NET user secrets so it stays out of source control:

```powershell
dotnet user-secrets set "InventoryApi:ApiKey" "YOUR_API_KEY" --project PrologInventory.Api
dotnet run --project PrologInventory.Api
```

The key is sent in the `X-Api-Key` header by default. To use a different header, set `InventoryApi:ApiKeyHeader` in configuration. Environment variables can override configuration using double underscores, for example `InventoryApi__ApiKey` and `InventoryApi__BaseUrl`.

Call the service at the URL printed by `dotnet run`, for example:

```text
GET https://localhost:7000/api/inventory/aggregation
```

The HTTPS port can differ by machine. In development, the generated API description is available at `/openapi/v1.json`.

## Tests

Run the unit tests with:

```powershell
dotnet test PrologInventory.sln
```

The core tests cover filtering and aggregation. The HTTP client tests cover retries, fetching every page, upstream failures, and transport errors.

## Architecture

- `PrologInventory.Api` hosts the controller and translates expected upstream failure results to HTTP 502 responses. A global exception handler provides one last boundary for any exception that escapes normal handling, whether it is a recognized exception type or an unforeseen fault. It logs the details server-side and returns a consistent, non-sensitive HTTP 500 response. Client-request cancellations are treated separately and are not reported as server errors.
- `PrologInventory.Core` contains the repository and aggregation interfaces, response models, operation result, and aggregation rules. The aggregation service has no HTTP dependency and can be tested with an in-memory repository.
- `PrologInventory.HttpClientRepo` implements the repository using a typed `HttpClient` registered through `IHttpClientFactory`. It adds the configured API key, retries transient HTTP responses with bounded delays, validates page metadata, and keeps the latest `LastUpdated` record when an ID appears more than once. A mismatch between reported and received record totals is logged and returned as a successful partial result. `IInventoryRepository.GetAllRecordsInParallelAsync` is an alternate bounded-parallel fetch: it reads page 1 first, then fetches the remaining pages concurrently up to `InventoryApi:MaxConcurrentRequests` (default 4, maximum 16).
- The two test projects exercise the aggregation and upstream client independently.

## Assumptions and known limitations

- The API reports `totalPages` as at least one, including when there are no records, and reports a page count consistent with the requested page size. A response page may contain more than the requested page size. The client does not reject a mismatch between `totalRecords` and the number received; it logs the mismatch and returns the unique records it collected, retaining the newest update for each ID.
- Records with quantity less than or equal to zero do not contribute to available stock. Negative quantities are outside the stated API contract and are treated like unavailable stock.
- Categories are returned in ordinal order and items are returned by ascending ID for stable output. If the upstream API repeats an ID, the record with the newest `LastUpdated` timestamp is retained; an equal timestamp keeps the first occurrence. If records share the newest timestamp within a category, the record with the lower ID is selected as `mostRecentlyUpdated`.
- The upstream dataset is documented as static. If it changes during retrieval, inconsistent pagination totals are rejected; there is no snapshot or restart protocol.
- Retry delays for transient HTTP statuses are capped at 30 seconds and attempts are bounded by `MaxRetries` plus the first request. Non-transient responses, transport errors, and timeouts become failure results without retrying.
- The service currently loads the complete dataset into memory before aggregation, as required to produce totals and include every item in each category.
