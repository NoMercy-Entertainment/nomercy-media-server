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
using Moq;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.Providers.AcoustId;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// An album without tags is identified by fingerprint. A server stop there is not "no release
/// found": that would leave a failure on the dashboard for an album nobody looked at.
/// </summary>
[Trait("Category", "Unit")]
public sealed class AudioImportHostStopTests
{
    private static readonly MediaFile UntaggedFile = new()
    {
        Name = "01 - A Track.flac",
        Path = "/srv/Music/An Album/01 - A Track.flac",
    };

    private static AudioImportJob JobWith(Func<Task<AudioFingerprint?>> fingerprint)
    {
        Mock<IAudioFingerprinter> fingerprinter = new();
        fingerprinter
            .Setup(tool => tool.FingerprintAsync(UntaggedFile.Path, It.IsAny<CancellationToken>()))
            .Returns(fingerprint);

        return new(
            new Mock<IStorageFactory>().Object,
            new Mock<IStorageDriver>().Object,
            fingerprinter.Object,
            NullLoggerFactory.Instance
        );
    }

    [Fact]
    public async Task A_server_stop_during_fingerprinting_ends_the_import()
    {
        BackgroundPause pause = new();
        pause.Pause();
        BackgroundWork.MarkFlow(pause, new CancellationToken(canceled: true));
        AudioImportJob job = JobWith(async () =>
        {
            await BackgroundWork.WaitWhilePausedAsync();
            return null;
        });

        Func<Task> resolve = () => job.ResolveReleaseIdAsync(UntaggedFile, new());

        await resolve.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task A_fingerprint_that_fails_skips_only_that_file()
    {
        AudioImportJob job = JobWith(() => throw new InvalidOperationException("no decoder"));

        Guid? releaseId = await job.ResolveReleaseIdAsync(UntaggedFile, new());

        releaseId.Should().BeNull();
    }
}
