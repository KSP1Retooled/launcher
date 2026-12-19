# Octokit.NET Rewrite Plan

## Overview
We will replace the current manual GitHub HTTP plumbing with Octokit.NET. The new source will be **OctokitReleaseSource**, which uses an `IGitHubClient` to retrieve releases, map them to our domain objects, and optionally support pagination.

## High‑Level Steps
1. **Create `OctokitReleaseSource`**
   * Implement `IReleaseSource`.
   * Use `IGitHubClient.Repository.Release.GetAll` to fetch releases (first page only, `Page = 1`, `PageSize = 100`).
   * Map `Octokit.Release` → `Release` and `Octokit.ReleaseAsset` → `ReleaseAsset`.
2. **Add optional pagination method**
   * Add `Task<IReadOnlyList<Release>> GetMoreReleasesAsync(string repository, int page)` to the interface.
   * Implement by calling `GetAll` with the requested page.
3. **Simplify the cache**
   * Keep a single `Dictionary<string, GitHubMetadata>` where `GitHubMetadata` holds `List<Release> Items` and `DateTimeOffset CheckedAt`.
   * Remove ETag, per‑page structures, and `Next` handling.
4. **Wire it up**
   * In `Services`, register `IGitHubClient` (already present) and register `OctokitReleaseSource` as `IReleaseSource`.
5. **Update UI logic**
   * Modify `MainViewModel` to call `GetReleasesAsync` for the first page and expose a “Load more” action that calls `GetMoreReleasesAsync`.
6. **Remove old helpers**
   * Delete `ObserveRateLimit`, `Request`, `AssetRequest`, and all code that manually handles pagination.
7. **Update tests**
   * Replace mocks of `HttpClient` with mocks or stubs of `IGitHubClient`.
   * Verify that `GetReleasesAsync` returns the correct list and that pagination works.
8. **Cleanup**
   * Remove any unused classes (`GitHubMetadataPage`, etc.) and references.
   * Run `dotnet test` to ensure no regressions.

## Deliverables
- `OctokitReleaseSource.cs` (new implementation)
- Updated `IReleaseSource` interface
- Simplified `GitHubMetadataCache.cs` and `GitHubMetadata.cs`
- Updated `Services.cs` registration
- Updated `MainViewModel.cs` with load‑more logic
- Updated unit tests
- Documentation (this file)

---

*Author: Claude Code*
