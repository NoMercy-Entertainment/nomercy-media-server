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

using Newtonsoft.Json;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.Status;
using NoMercy.Storage.Drivers.Local;
using Serilog.Events;

namespace NoMercy.NmSystem.SystemCalls;

public interface IUpdateChecker
{
    /// <summary>Asks GitHub now and stores the answer in <see cref="IUpdateStatus"/>.</summary>
    Task<bool> IsUpdateAvailableAsync();

    /// <summary>
    /// A refresh someone asked for: asks GitHub only when the last check, scheduled or
    /// asked for, is at least <see cref="UpdateChecker.MinimumRefreshInterval"/> old, and
    /// otherwise returns the last known answer.
    /// </summary>
    Task<bool> RefreshAsync();
}

public class UpdateChecker : IUpdateChecker
{
    private const string GithubReleasesUrl =
        "https://api.github.com/repos/NoMercy-Entertainment/nomercy-media-server/releases/latest";

    // A release asset: GitHub's hourly limit on unsigned API requests does not count it.
    private const string LatestReleaseInfoUrl =
        "https://github.com/NoMercy-Entertainment/nomercy-media-server/releases/latest/download/release-info.json";

    /// <summary>The shortest time between two checks that someone asked for.</summary>
    public static readonly TimeSpan MinimumRefreshInterval = TimeSpan.FromMinutes(10);

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private readonly IUpdateStatus _updateStatus;
    private readonly RuntimeServerSettings _settings;
    private readonly HttpClient _httpClient;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    // UTC ticks of the last check, scheduled or asked for; 0 before the first one.
    private long _lastCheckStartedTicks;

    public UpdateChecker(IUpdateStatus updateStatus, RuntimeServerSettings settings)
        : this(updateStatus, settings, SharedHttpClient) { }

    /// <summary>
    /// Testing constructor, so a test can answer GitHub's API with a fake handler and
    /// move the clock.
    /// </summary>
    internal UpdateChecker(
        IUpdateStatus updateStatus,
        RuntimeServerSettings settings,
        HttpClient httpClient,
        TimeProvider? timeProvider = null
    )
    {
        _updateStatus = updateStatus;
        _settings = settings;
        _httpClient = httpClient;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<bool> IsUpdateAvailableAsync()
    {
        Interlocked.Exchange(ref _lastCheckStartedTicks, _timeProvider.GetUtcNow().UtcTicks);

        try
        {
            LatestReleaseInfo? release = await FetchChannelReleaseAsync();

            if (release is null || string.IsNullOrEmpty(release.TagName))
                return false;

            string latestVersion = release.TagName.StartsWith("v") switch
            {
                true => release.TagName[1..],
                false => release.TagName,
            };

            string currentVersion = Software.GetReleaseVersion();

            _updateStatus.LatestVersion = latestVersion;

            if (string.Equals(latestVersion, currentVersion, StringComparison.OrdinalIgnoreCase))
            {
                _updateStatus.RestartNeeded = false;
                _updateStatus.UpdateAvailable = false;

                return false;
            }

            // LOCAL-ONLY: UpdateChecker lives in NmSystem; no reference to NoMercy.Providers.
            string? onDiskVersion = Software.GetFileVersion(
                new LocalStorageDriver(),
                AppFiles.ServerExePath
            );

            // Also check the installed binary (e.g. Program Files) if available
            if (
                onDiskVersion is null
                || !string.Equals(latestVersion, onDiskVersion, StringComparison.OrdinalIgnoreCase)
            )
            {
                string? installDir = Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR");

                if (!string.IsNullOrEmpty(installDir))
                {
                    string installedExe = Path.Combine(
                        installDir,
                        "NoMercyMediaServer" + Info.ExecSuffix
                    );

                    string? installedVersion = Software.GetFileVersion(
                        new LocalStorageDriver(),
                        installedExe
                    );

                    if (
                        installedVersion is not null
                        && string.Equals(
                            latestVersion,
                            installedVersion,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        onDiskVersion = installedVersion;
                    }
                }
            }

            _updateStatus.RestartNeeded =
                onDiskVersion is not null
                && string.Equals(latestVersion, onDiskVersion, StringComparison.OrdinalIgnoreCase);

            bool updateAvailable;

            if (
                Version.TryParse(latestVersion, out Version? latest)
                && Version.TryParse(currentVersion, out Version? current)
            )
            {
                updateAvailable = latest > current;
            }
            else
            {
                updateAvailable = !string.Equals(
                    latestVersion,
                    currentVersion,
                    StringComparison.OrdinalIgnoreCase
                );
            }

            _updateStatus.UpdateAvailable = updateAvailable;

            return updateAvailable;
        }
        catch (Exception e)
        {
            Logger.Setup($"Update check failed: {e.Message}", LogEventLevel.Warning);

            return false;
        }
    }

    /// <summary>
    /// Stable reads GitHub's latest release: its release-info.json first, then the API.
    /// Beta and nightly read the release list, because GitHub's latest release
    /// never includes a prerelease.
    /// </summary>
    private async Task<LatestReleaseInfo?> FetchChannelReleaseAsync()
    {
        if (_settings.UpdateChannel == ReleaseChannel.Stable)
            return await ReadLatestReleaseInfoAsync()
                ?? JsonConvert.DeserializeObject<LatestReleaseInfo>(
                    await GetJsonAsync(GithubReleasesUrl)
                );

        return await GithubReleaseList.FindAsync(
            _httpClient,
            ReleaseChannelSelector.MediaServerReleaseListUrl,
            json => JsonConvert.DeserializeObject<LatestReleaseInfo[]>(json) ?? [],
            releases =>
                ReleaseChannelSelector.Select(
                    releases,
                    r => new(r.TagName, r.Draft, r.Prerelease, r.Body),
                    _settings.UpdateChannel
                )
        );
    }

    /// <summary>Null when the asset gives no version, so the caller asks the API.</summary>
    private async Task<LatestReleaseInfo?> ReadLatestReleaseInfoAsync()
    {
        try
        {
            ReleaseInfoAsset? asset = JsonConvert.DeserializeObject<ReleaseInfoAsset>(
                await GetJsonAsync(LatestReleaseInfoUrl)
            );

            return string.IsNullOrEmpty(asset?.Version) switch
            {
                true => null,
                false => new() { TagName = asset.Version },
            };
        }
        catch (Exception e)
            when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            Logger.Setup($"release-info.json not read: {e.Message}", LogEventLevel.Debug);

            return null;
        }
    }

    private async Task<string> GetJsonAsync(string url)
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    public async Task<bool> RefreshAsync()
    {
        // One refresh at a time, so callers arriving together share one GitHub request.
        await _refreshGate.WaitAsync();
        try
        {
            long last = Interlocked.Read(ref _lastCheckStartedTicks);
            if (
                last != 0
                && _timeProvider.GetUtcNow().UtcTicks - last < MinimumRefreshInterval.Ticks
            )
                return _updateStatus.UpdateAvailable;

            return await IsUpdateAvailableAsync();
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private static HttpClient CreateHttpClient()
    {
        HttpClient client = new();
        client.DefaultRequestHeaders.Add("User-Agent", ExternalServicesConfig.Current.UserAgent);
        return client;
    }

    private class ReleaseInfoAsset
    {
        [JsonProperty("version")]
        public string Version { get; set; } = string.Empty;
    }

    private class LatestReleaseInfo
    {
        [JsonProperty("tag_name")]
        public string TagName { get; set; } = string.Empty;

        [JsonProperty("draft")]
        public bool Draft { get; set; }

        [JsonProperty("prerelease")]
        public bool Prerelease { get; set; }

        [JsonProperty("body")]
        public string Body { get; set; } = string.Empty;
    }
}
