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
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// The texts under Media/WatchAnswers come from the server of before the offer existed.
/// An older client reads exactly these, so a difference here is a broken client.
/// </summary>
[Trait("Category", "Media")]
public sealed class WatchAnswerSnapshotTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>,
        IDisposable
{
    private const string MadeUpDeviceId = "00000000-0000-4000-8000-000000000001";

    private readonly HttpClient _viewer = factory.CreateClient().AsAuthenticated();
    private readonly WatchTitles _titles = new();

    public void Dispose() => _titles.Dispose();

    /// <summary>The kept text names a made-up server; the answer names the one that runs the test.</summary>
    public static string ReadSnapshot(string name) =>
        File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Media", "WatchAnswers", $"{name}.json")
            )
            .Replace(MadeUpDeviceId, Info.DeviceId.ToString());

    /// <summary>ASS and SSA tracks got this field later; an older client skips it.</summary>
    public static string WithoutSubtitleWindows(string answer)
    {
        string stripped = answer;
        foreach (JToken track in JArray.Parse(answer).SelectTokens("[*].tracks[?(@.windows)]"))
        {
            string? windows = track.Value<string>("windows");
            windows.Should().Be($"{track.Value<string>("file")}/parts");
            stripped = stripped.Replace($",\"windows\":{JsonConvert.ToString(windows)}", "");
        }

        return stripped;
    }

    [Theory]
    [MemberData(nameof(WatchTitles.Answers), MemberType = typeof(WatchTitles))]
    public async Task Watch_WithoutAnOffer_IsTheTextOfBeforeTheOfferExisted(string name, string url)
    {
        string answer = await _viewer.GetStringAsync(url);

        WithoutSubtitleWindows(answer).Should().Be(ReadSnapshot(name));
    }
}
