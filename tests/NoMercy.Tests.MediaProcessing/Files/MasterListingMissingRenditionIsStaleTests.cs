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

using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// A master that still lists a rendition folder removed from disk advertises a
/// track that returns 404, so it must count as stale and be rebuilt (#720).
/// </summary>
[Trait("Category", "Unit")]
public sealed class MasterListingMissingRenditionIsStaleTests : IDisposable
{
    private const string MasterTitle = "Made.Up.Feature.(2001).NoMercy";
    private const string VideoDir = "video_1920x1080_SDR";

    private readonly string _hostDir;
    private readonly IStorage _storage;

    public MasterListingMissingRenditionIsStaleTests()
    {
        _hostDir = Path.Combine(Path.GetTempPath(), $"nm-stale-master-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_hostDir);
        LocalStorageDriver driver = new();
        _storage = new LocalStorage(driver, new StoragePathGuard([], driver));
    }

    public void Dispose()
    {
        if (Directory.Exists(_hostDir))
            Directory.Delete(_hostDir, recursive: true);
    }

    private void WriteRenditionDir(string dirName)
    {
        Directory.CreateDirectory(Path.Combine(_hostDir, dirName));
        File.WriteAllText(Path.Combine(_hostDir, dirName, $"{dirName}.m3u8"), "#EXTM3U\n");
    }

    private void WriteMaster(params string[] audioDirs)
    {
        List<string> lines = ["#EXTM3U"];
        foreach (string audioDir in audioDirs)
            lines.Add(
                $"#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_aac\",NAME=\"{audioDir}\",URI=\"{audioDir}/{audioDir}.m3u8\""
            );
        lines.Add("#EXT-X-STREAM-INF:BANDWIDTH=4000000,RESOLUTION=1920x1080,AUDIO=\"audio_aac\"");
        lines.Add($"{VideoDir}/{VideoDir}.m3u8");
        File.WriteAllText(Path.Combine(_hostDir, MasterTitle + ".m3u8"), string.Join('\n', lines));
    }

    private static List<IVideo> VideoOnDisk() =>
        [new() { FileName = $"/{VideoDir}/{VideoDir}.m3u8", Width = 1920 }];

    [Fact]
    public void MasterCoversDiskOutput_MasterListsAudioFolderNotOnDisk_ReturnsFalse()
    {
        WriteRenditionDir(VideoDir);
        WriteRenditionDir("audio_eng_aac");
        WriteMaster("audio_eng_aac", "audio_rus_aac");

        bool covered = FileManager.MasterCoversDiskOutput(
            _storage,
            _hostDir,
            MasterTitle,
            VideoOnDisk()
        );

        covered.Should().BeFalse("the master advertises audio_rus_aac/, which is gone from disk");
    }

    [Fact]
    public void MasterCoversDiskOutput_MasterListsVideoFolderNotOnDisk_ReturnsFalse()
    {
        WriteRenditionDir(VideoDir);
        WriteRenditionDir("audio_eng_aac");
        WriteMaster("audio_eng_aac");
        File.AppendAllText(
            Path.Combine(_hostDir, MasterTitle + ".m3u8"),
            "\n#EXT-X-STREAM-INF:BANDWIDTH=2000000,RESOLUTION=1280x720,AUDIO=\"audio_aac\"\nvideo_1280x720_SDR/video_1280x720_SDR.m3u8"
        );

        bool covered = FileManager.MasterCoversDiskOutput(
            _storage,
            _hostDir,
            MasterTitle,
            VideoOnDisk()
        );

        covered
            .Should()
            .BeFalse("the master advertises video_1280x720_SDR/, which is gone from disk");
    }

    [Fact]
    public void MasterCoversDiskOutput_MasterMatchesDiskBothWays_ReturnsTrue()
    {
        WriteRenditionDir(VideoDir);
        WriteRenditionDir("audio_eng_aac");
        WriteMaster("audio_eng_aac");

        bool covered = FileManager.MasterCoversDiskOutput(
            _storage,
            _hostDir,
            MasterTitle,
            VideoOnDisk()
        );

        covered.Should().BeTrue("every folder the master lists is on disk and the reverse");
    }
}
