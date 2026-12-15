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

using Newtonsoft.Json.Linq;
using NoMercy.Encoder.PostProcess;
using NoMercy.Tests.Common;
using NoMercy.Tests.Encoder.Storage;

namespace NoMercy.Tests.Encoder.PostProcess;

public class FontExtractorFamilyManifestTests : IDisposable
{
    private readonly string _outputDirectory;
    private readonly string _fontDirectory;

    public FontExtractorFamilyManifestTests()
    {
        _outputDirectory = Path.Combine(Path.GetTempPath(), $"nm-font-family-{Guid.NewGuid():N}");
        _fontDirectory = Path.Combine(_outputDirectory, "fonts");
        Directory.CreateDirectory(_fontDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_outputDirectory))
            Directory.Delete(_outputDirectory, true);
    }

    [Fact]
    public async Task WriteFontManifestAsync_FontWithNameTable_ListsFamilyNamesAndKeepsFileAndMimeType()
    {
        File.WriteAllBytes(
            Path.Combine(_fontDirectory, "Made_Up_Sans.ttf"),
            FontFixtures.Ttf(
                (3, 1, "Made Up Sans"),
                (3, 2, "Bold"),
                (3, 16, "Made Up Typographic"),
                (1, 1, "Made Up Sans")
            )
        );

        JArray manifest = await WriteAndReadManifestAsync();

        manifest.Should().HaveCount(1);
        manifest[0]!["file"]!.Value<string>().Should().Be("fonts/Made_Up_Sans.ttf");
        manifest[0]!["mime_type"]!.Value<string>().Should().NotBeNullOrEmpty();
        manifest[0]!["family"]!
            .Values<string>()
            .Should()
            .BeEquivalentTo("made up sans", "made up typographic");
    }

    [Fact]
    public async Task WriteFontManifestAsync_FontBytesUnreadable_ListsFileWithoutFamilyKey()
    {
        File.WriteAllBytes(Path.Combine(_fontDirectory, "Broken.ttf"), [0x00, 0x01]);

        JArray manifest = await WriteAndReadManifestAsync();

        manifest[0]!["file"]!.Value<string>().Should().Be("fonts/Broken.ttf");
        ((JObject)manifest[0]!).ContainsKey("family").Should().BeFalse();
    }

    [Fact]
    public async Task WriteFontManifestAsync_Collection_ListsNamesOfEveryFace()
    {
        File.WriteAllBytes(
            Path.Combine(_fontDirectory, "Pack.ttc"),
            FontFixtures.Collection(
                FontFixtures.Ttf((3, 1, "Face One")),
                FontFixtures.Ttf((3, 1, "Face Two"))
            )
        );

        JArray manifest = await WriteAndReadManifestAsync();

        manifest[0]!["family"]!.Values<string>().Should().BeEquivalentTo("face one", "face two");
    }

    private async Task<JArray> WriteAndReadManifestAsync()
    {
        FontExtractor extractor = new(TestStorageFactory.CreateLocal());

        int written = await extractor.WriteFontManifestAsync(
            _outputDirectory,
            CancellationToken.None
        );

        written.Should().Be(1);
        return JArray.Parse(File.ReadAllText(Path.Combine(_outputDirectory, "fonts.json")));
    }
}
