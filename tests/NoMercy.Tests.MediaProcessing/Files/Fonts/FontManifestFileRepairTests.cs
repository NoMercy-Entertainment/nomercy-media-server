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

using System.Text;
using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Files.Fonts;

[Trait("Category", "Unit")]
public sealed class FontManifestFileRepairTests : IDisposable
{
    private const string OldManifest =
        "[{\"file\":\"fonts/One.ttf\",\"mime_type\":\"font/ttf\",\"extra\":7},"
        + "{\"file\":\"fonts/Broken.ttf\",\"mime_type\":\"font/ttf\"},"
        + "{\"file\":\"fonts/Gone.ttf\",\"mime_type\":\"font/ttf\"},"
        + "{\"file\":\"fonts/Two.ttf\",\"mime_type\":\"font/ttf\"}]";

    private readonly string _root;
    private readonly IStorage _storage;

    public FontManifestFileRepairTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"nm-font-repair-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_root, "fonts"));
        LocalStorageDriver driver = new();
        _storage = new LocalStorage(driver, new StoragePathGuard([_root], driver));
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string PathOf(string relative) => Path.Combine(_root, relative);

    private void WriteFont(string name, string family) =>
        File.WriteAllBytes(PathOf($"fonts/{name}"), FontFixtures.Ttf((3, 1, family)));

    private void WriteOldLibrary(string manifest = OldManifest)
    {
        WriteFont("One.ttf", "Made Up One");
        WriteFont("Two.ttf", "Made Up Two");
        File.WriteAllBytes(PathOf("fonts/Broken.ttf"), [1, 2, 3]);
        File.WriteAllText(PathOf("fonts.json"), manifest);
    }

    private JArray ReadManifest() => JArray.Parse(File.ReadAllText(PathOf("fonts.json")));

    private List<string> TempFiles() =>
        [.. Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories)];

    [Fact]
    public void Repair_OldManifest_AddsFamilyAndKeepsEveryOtherFieldAndTheOrder()
    {
        WriteOldLibrary();

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeTrue();
        JArray manifest = ReadManifest();
        manifest
            .Select(entry => (string?)entry["file"])
            .Should()
            .Equal("fonts/One.ttf", "fonts/Broken.ttf", "fonts/Gone.ttf", "fonts/Two.ttf");
        manifest[0]["family"]!.Values<string>().Should().Equal("made up one");
        manifest[0]["extra"]!.Value<int>().Should().Be(7);
        manifest[0]["mime_type"]!.Value<string>().Should().Be("font/ttf");
        manifest[3]["family"]!.Values<string>().Should().Equal("made up two");
        TempFiles().Should().BeEmpty();
    }

    [Fact]
    public void Repair_BrokenOrMissingFont_LeavesThatEntryAsItWasAndRepairsTheRest()
    {
        WriteOldLibrary();

        FontManifestFileRepair.Repair(_storage, "fonts.json");

        JArray manifest = ReadManifest();
        manifest[1]
            .ToString(Formatting.None)
            .Should()
            .Be("{\"file\":\"fonts/Broken.ttf\",\"mime_type\":\"font/ttf\"}");
        manifest[2]
            .ToString(Formatting.None)
            .Should()
            .Be("{\"file\":\"fonts/Gone.ttf\",\"mime_type\":\"font/ttf\"}");
        manifest[3]["family"]!.Values<string>().Should().Equal("made up two");
    }

    [Fact]
    public void Repair_EveryEntryHasFamily_WritesNothingAndKeepsBytesAndWriteTime()
    {
        string complete = "[{\"file\":\"fonts/One.ttf\",\"family\":\"Made Up One\"}]";
        WriteOldLibrary(complete);
        DateTime stamp = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(PathOf("fonts.json"), stamp);

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeFalse();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(complete);
        File.GetLastWriteTimeUtc(PathOf("fonts.json")).Should().Be(stamp);
    }

    [Fact]
    public void Repair_SecondRun_WritesNothing()
    {
        WriteOldLibrary();
        FontManifestFileRepair.Repair(_storage, "fonts.json");
        string afterFirst = File.ReadAllText(PathOf("fonts.json"));
        DateTime writeTime = File.GetLastWriteTimeUtc(PathOf("fonts.json"));

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeFalse();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(afterFirst);
        File.GetLastWriteTimeUtc(PathOf("fonts.json")).Should().Be(writeTime);
    }

    [Theory]
    [InlineData("{\"file\":\"fonts/One.ttf\"}")]
    [InlineData("not json at all")]
    public void Repair_FileThatIsNotAJsonList_IsLeftAlone(string content)
    {
        WriteOldLibrary(content);

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeFalse();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(content);
    }

    [Fact]
    public void Repair_ManifestLargerThanTheLimit_IsLeftAlone()
    {
        string padding = new('x', 300 * 1024);
        string big = "[{\"file\":\"fonts/One.ttf\",\"note\":\"" + padding + "\"}]";
        WriteOldLibrary(big);

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeFalse();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(big);
    }

    [Fact]
    public void Repair_MissingManifest_ReturnsFalse()
    {
        FontManifestFileRepair.Repair(_storage, "fonts.json").Should().BeFalse();
    }

    [Fact]
    public void Repair_ReplaceFails_KeepsTheOriginalWholeAndRemovesTheTempFile()
    {
        WriteOldLibrary();
        Mock<IStorage> failing = new();
        failing.Setup(s => s.Exists(It.IsAny<string>())).Returns<string>(p => _storage.Exists(p));
        failing.Setup(s => s.Size(It.IsAny<string>())).Returns<string>(p => _storage.Size(p));
        failing
            .Setup(s => s.LastModified(It.IsAny<string>()))
            .Returns<string>(p => _storage.LastModified(p));
        failing
            .Setup(s => s.OpenRead(It.IsAny<string>()))
            .Returns<string>(p => _storage.OpenRead(p));
        failing
            .Setup(s => s.Write(It.IsAny<string>(), It.IsAny<byte[]>()))
            .Callback<string, byte[]>((p, b) => _storage.Write(p, b));
        failing.Setup(s => s.Delete(It.IsAny<string>())).Callback<string>(p => _storage.Delete(p));
        failing
            .Setup(s => s.Replace(It.IsAny<string>(), It.IsAny<string>()))
            .Throws(new IOException("disk full"));

        Action act = () => FontManifestFileRepair.Repair(failing.Object, "fonts.json");

        act.Should().Throw<IOException>();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(OldManifest);
        TempFiles().Should().BeEmpty();
    }

    [Fact]
    public void Repair_ManifestChangesWhileTheJobWorks_IsLeftAloneAndTheTempFileRemoved()
    {
        WriteOldLibrary();
        string changed = "[{\"file\":\"fonts/Two.ttf\"}]";
        Mock<IStorage> racing = new();
        racing.Setup(s => s.Exists(It.IsAny<string>())).Returns<string>(p => _storage.Exists(p));
        racing.Setup(s => s.Size(It.IsAny<string>())).Returns<string>(p => _storage.Size(p));
        racing
            .Setup(s => s.LastModified(It.IsAny<string>()))
            .Returns<string>(p => _storage.LastModified(p));
        racing
            .Setup(s => s.OpenRead(It.IsAny<string>()))
            .Returns<string>(p => _storage.OpenRead(p));
        racing.Setup(s => s.Delete(It.IsAny<string>())).Callback<string>(p => _storage.Delete(p));
        racing
            .Setup(s => s.Write(It.IsAny<string>(), It.IsAny<byte[]>()))
            .Callback<string, byte[]>(
                (p, b) =>
                {
                    _storage.Write(p, b);
                    File.WriteAllText(PathOf("fonts.json"), changed);
                }
            );

        bool repaired = FontManifestFileRepair.Repair(racing.Object, "fonts.json");

        repaired.Should().BeFalse();
        File.ReadAllText(PathOf("fonts.json")).Should().Be(changed);
        TempFiles().Should().BeEmpty();
    }

    [Fact]
    public void Repair_ManifestWithoutFamilyAndNoReadableFont_WritesNothing()
    {
        File.WriteAllText(PathOf("fonts.json"), "[{\"file\":\"fonts/Gone.ttf\"}]");

        bool repaired = FontManifestFileRepair.Repair(_storage, "fonts.json");

        repaired.Should().BeFalse();
        Encoding
            .UTF8.GetString(File.ReadAllBytes(PathOf("fonts.json")))
            .Should()
            .Be("[{\"file\":\"fonts/Gone.ttf\"}]");
    }
}
