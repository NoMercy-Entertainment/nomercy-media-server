// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Dto;
using NoMercy.Setup.Server;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Server;

/// <summary>
/// Requirement: callers that ask for keys at the same moment (bootstrapper, boot
/// orchestrator, host start) share one fetch; a caller's own token ends its wait without
/// cancelling the others; keys that came only from the cache are reported stale until a
/// fetch from the API replaces them.
/// </summary>
[Trait("Category", "Unit")]
[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class ApiKeyLoaderSingleFlightTests : IDisposable
{
    private readonly LocalStorageDriver _driver = new();
    private readonly ApiKeyStore _apiKeyStore = new();
    private readonly AuthTokenStore _authTokenStore = new();
    private readonly CancellationTokenSource _stop = new();

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();

        if (_driver.FileExists(AppFiles.ApiKeysFile))
            _driver.DeleteFile(AppFiles.ApiKeysFile);
    }

    private ApiKeyLoader BuildLoader() =>
        new(
            _authTokenStore,
            NullLogger<ApiKeyLoader>.Instance,
            _apiKeyStore,
            _driver,
            delay: (_, _) => Task.CompletedTask
        );

    private static string ApiInfoJson(string tmdbToken, string? cachedAt = null) =>
        JsonConvert.SerializeObject(
            new ApiInfoResponse
            {
                Status = "ok",
                CachedAt = cachedAt,
                Data = new()
                {
                    Keys = new() { TmdbToken = tmdbToken, TmdbKey = "tmdb-key-1" },
                    Quote = "test quote",
                    Colors = ["#111111"],
                },
            }
        );

    [Fact]
    public async Task LoadKeys_ConcurrentCallers_ShareOneFetch()
    {
        using LoopbackHttpServer server = new();
        server.Handler = _ =>
        {
            Thread.Sleep(400);
            return new(200, ApiInfoJson("shared-token"));
        };
        using ExternalServicesConfigScope scope = new(apiBaseUrl: server.BaseUrl);
        ApiKeyLoader loader = BuildLoader();

        await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => Task.Run(() => loader.LoadKeys(_stop.Token)))
        );

        Assert.Equal(1, server.RequestCount);
        Assert.Equal("shared-token", _apiKeyStore.TmdbToken);
    }

    [Fact]
    public async Task LoadKeys_CallerTokenCancelled_ReturnsWhileFetchStillRuns()
    {
        using LoopbackHttpServer server = new();
        server.Handler = _ =>
        {
            Thread.Sleep(3000);
            return new(200, ApiInfoJson("slow-token"));
        };
        using ExternalServicesConfigScope scope = new(apiBaseUrl: server.BaseUrl);
        ApiKeyLoader loader = BuildLoader();

        using CancellationTokenSource caller = new(TimeSpan.FromMilliseconds(200));
        Task load = loader.LoadKeys(caller.Token);
        Task finished = await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(2)));

        Assert.Same(load, finished);
    }

    [Fact]
    public async Task KeysStale_KeysOnlyFromCache_IsTrueUntilTheNetworkReplacesThem()
    {
        Assert.False(_apiKeyStore.KeysStale);

        string directory = Path.GetDirectoryName(AppFiles.ApiKeysFile)!;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            AppFiles.ApiKeysFile,
            ApiInfoJson("cached-token", DateTime.UtcNow.ToString("O"))
        );

        using LoopbackHttpServer server = new();
        server.Handler = _ => new(400, "bad request");
        using ExternalServicesConfigScope scope = new(apiBaseUrl: server.BaseUrl);
        ApiKeyLoader loader = BuildLoader();

        await loader.LoadKeys(_stop.Token);
        Assert.True(_apiKeyStore.KeysStale);

        server.Handler = _ => new(200, ApiInfoJson("fresh-token"));
        await loader.DisposeAsync();
        ApiKeyLoader second = BuildLoader();
        await second.LoadKeys(_stop.Token);
        await Task.Delay(500);

        Assert.False(_apiKeyStore.KeysStale);
    }
}
