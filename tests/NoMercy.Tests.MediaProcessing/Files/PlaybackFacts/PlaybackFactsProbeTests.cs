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

using NoMercy.Authorization.LiveIngest;
using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Files.PlaybackFacts;

namespace NoMercy.Tests.MediaProcessing.Files.PlaybackFacts;

public sealed class PlaybackFactsProbeTests : IDisposable
{
    private const long TooLargeToCopy = 600L * 1024 * 1024;

    private readonly ProbeLibrary _library = new(remoteFileSize: TooLargeToCopy);

    public void Dispose() => _library.Dispose();

    private async Task<PlaybackFactsFile> AddFileAsync(string ffprobeAnswer)
    {
        _library.WriteFile("film plus #1/film #1.mkv", ffprobeAnswer);
        Ulid row = _library.AddRow("film plus #1", "/film #1.mkv", videos: [], sounds: []);
        return await _library.Store.FindAsync(row, CancellationToken.None)
            ?? throw new InvalidOperationException("The row was not found");
    }

    private bool IsAlive(string key, PlaybackFactsFile file) =>
        _library.IngestKeys.TryValidate(key, file.ServedPath ?? "");

    [Fact]
    public async Task LargeRemoteFile_IsProbedOnTheServersOwnFileRoute()
    {
        PlaybackFactsFile file = await AddFileAsync(ProbeLibrary.MovieFile);

        ProbedFacts? facts = await _library.Probe.ProbeAsync(file, CancellationToken.None);

        StoredVideo? video = facts?.Videos.Should().ContainSingle().Subject;
        (video?.Container, video?.FileSize, video?.Facts?.Codec, video?.Facts?.Range)
            .Should()
            .Be(("mkv", TooLargeToCopy, "H265", "hdr10plus"));
        facts?.Sounds.Should().ContainSingle().Which.Facts?.Codec.Should().Be("Dts");
        _library
            .ProbedInputs.Should()
            .Equal(
                $"http://127.0.0.1:{LiveIngestInput.Port}/{file.FolderId}/film%20plus%20%231/film%20%231.mkv"
            );
    }

    [Theory]
    [InlineData(ProbeLibrary.MovieFile, false)]
    [InlineData("this is no answer of ffprobe", true)]
    public async Task KeyOfAProbe_EndsWithTheProbe(string ffprobeAnswer, bool fails)
    {
        PlaybackFactsFile file = await AddFileAsync(ffprobeAnswer);

        Func<Task> probe = () => _library.Probe.ProbeAsync(file, CancellationToken.None);

        if (fails)
            await probe.Should().ThrowAsync<Exception>();
        else
            await probe();
        _library.ProbeKeys.Should().NotBeEmpty().And.NotContain(key => IsAlive(key, file));
    }

    [Fact]
    public async Task LargeRemoteFileThatIsNotServed_HasNoFacts()
    {
        PlaybackFactsFile file = await AddFileAsync(ProbeLibrary.MovieFile);

        ProbedFacts? facts = await _library.Probe.ProbeAsync(
            file with
            {
                ServedPath = null,
            },
            CancellationToken.None
        );

        facts.Should().BeNull();
        _library.ProbedInputs.Should().BeEmpty();
    }
}
