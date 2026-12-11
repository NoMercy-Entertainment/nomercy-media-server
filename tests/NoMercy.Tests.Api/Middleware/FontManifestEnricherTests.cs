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

using System.Buffers.Binary;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Middleware;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Middleware;

[Trait("Category", "Middleware")]
public sealed class FontManifestEnricherTests
{
    private sealed class FakeLibrary
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, DateTimeOffset> Modified { get; } = [];
        public Mock<IStorage> Storage { get; } = new();

        public FakeLibrary()
        {
            Storage.Setup(s => s.Exists(It.IsAny<string>())).Returns<string>(Files.ContainsKey);
            Storage.Setup(s => s.Size(It.IsAny<string>())).Returns<string>(p => Files[p].Length);
            Storage
                .Setup(s => s.LastModified(It.IsAny<string>()))
                .Returns<string>(p =>
                    Modified.TryGetValue(p, out DateTimeOffset when) switch
                    {
                        true => when,
                        false => DateTimeOffset.UnixEpoch,
                    }
                );
            Storage
                .Setup(s => s.OpenRead(It.IsAny<string>()))
                .Returns<string>(p => new MemoryStream(Files[p]));
        }

        public void Add(string path, byte[] bytes) => Files[path] = bytes;

        public void Add(string path, string text) => Files[path] = Encoding.UTF8.GetBytes(text);
    }

    private static byte[] Ttf(string family)
    {
        byte[] name = Encoding.BigEndianUnicode.GetBytes(family);
        byte[] table = new byte[18 + name.Length];
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), 18);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), 3);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(14), (ushort)name.Length);
        name.CopyTo(table, 18);

        byte[] file = new byte[28 + table.Length];
        BinaryPrimitives.WriteUInt32BigEndian(file, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(file.AsSpan(4), 1);
        Encoding.ASCII.GetBytes("name").CopyTo(file, 12);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(20), 28);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(24), (uint)table.Length);
        table.CopyTo(file, 28);
        return file;
    }

    private const string OldManifest =
        "[{\"file\":\"fonts/One.ttf\",\"mime_type\":\"font/ttf\"},"
        + "{\"file\":\"fonts/Broken.ttf\",\"mime_type\":\"font/ttf\"},"
        + "{\"file\":\"fonts/Gone.ttf\",\"mime_type\":\"font/ttf\"}]";

    [Fact]
    public void Load_OldManifestWithoutFamily_FillsFamilyFromTheSiblingFont()
    {
        FakeLibrary library = new();
        library.Add("Show/fonts.json", OldManifest);
        library.Add("Show/fonts/One.ttf", Ttf("Made Up One"));
        library.Add("Show/fonts/Broken.ttf", [0x00, 0x01]);

        byte[]? served = new FontManifestEnricher().Load(
            library.Storage.Object,
            Ulid.NewUlid(),
            "Show/fonts.json"
        );

        JArray manifest = JArray.Parse(Encoding.UTF8.GetString(served!));
        manifest.Should().HaveCount(3);
        manifest[0]!["file"]!.Value<string>().Should().Be("fonts/One.ttf");
        manifest[0]!["mime_type"]!.Value<string>().Should().Be("font/ttf");
        manifest[0]!["family"]!.Values<string>().Should().Equal("made up one");
        ((JObject)manifest[1]!).ContainsKey("family").Should().BeFalse();
        ((JObject)manifest[2]!).ContainsKey("family").Should().BeFalse();
    }

    [Fact]
    public void Load_Enriching_NeverWritesToTheLibrary()
    {
        FakeLibrary library = new();
        library.Add("fonts.json", OldManifest);
        library.Add("fonts/One.ttf", Ttf("Made Up One"));
        byte[] before = [.. library.Files["fonts.json"]];

        new FontManifestEnricher().Load(library.Storage.Object, Ulid.NewUlid(), "fonts.json");

        library.Files["fonts.json"].Should().Equal(before);
        library.Storage.Verify(s => s.Write(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
        library.Storage.Verify(s => s.OpenWrite(It.IsAny<string>(), It.IsAny<bool>()), Times.Never);
        library.Storage.Verify(s => s.Delete(It.IsAny<string>()), Times.Never);
        library.Storage.Verify(
            s =>
                s.WriteAllTextAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Never
        );
    }

    [Fact]
    public void Load_EntryAlreadyHasFamily_KeepsItAndDoesNotReadTheFont()
    {
        FakeLibrary library = new();
        library.Add(
            "fonts.json",
            "[{\"file\":\"fonts/One.ttf\",\"mime_type\":\"font/ttf\",\"family\":[\"kept name\"]}]"
        );
        library.Add("fonts/One.ttf", Ttf("Other Name"));

        byte[]? served = new FontManifestEnricher().Load(
            library.Storage.Object,
            Ulid.NewUlid(),
            "fonts.json"
        );

        served.Should().BeNull();
        library.Storage.Verify(s => s.OpenRead("fonts/One.ttf"), Times.Never);
    }

    [Fact]
    public void Load_SecondCallWithSameModifiedTime_ReadsTheFontsOnce()
    {
        FakeLibrary library = new();
        library.Add("fonts.json", OldManifest);
        library.Add("fonts/One.ttf", Ttf("Made Up One"));
        FontManifestEnricher enricher = new();
        Ulid folder = Ulid.NewUlid();

        byte[]? first = enricher.Load(library.Storage.Object, folder, "fonts.json");
        byte[]? second = enricher.Load(library.Storage.Object, folder, "fonts.json");

        second.Should().Equal(first);
        library.Storage.Verify(s => s.OpenRead("fonts/One.ttf"), Times.Once);
    }

    [Fact]
    public void Load_ManifestRewritten_ServesTheNewEnrichment()
    {
        FakeLibrary library = new();
        library.Add("fonts.json", OldManifest);
        library.Add("fonts/One.ttf", Ttf("Made Up One"));
        FontManifestEnricher enricher = new();
        Ulid folder = Ulid.NewUlid();
        enricher.Load(library.Storage.Object, folder, "fonts.json");

        library.Add("fonts/Two.ttf", Ttf("Made Up Two"));
        library.Add("fonts.json", "[{\"file\":\"fonts/Two.ttf\",\"mime_type\":\"font/ttf\"}]");
        library.Modified["fonts.json"] = DateTimeOffset.UnixEpoch.AddMinutes(5);

        byte[]? served = enricher.Load(library.Storage.Object, folder, "fonts.json");

        JArray manifest = JArray.Parse(Encoding.UTF8.GetString(served!));
        manifest[0]!["family"]!.Values<string>().Should().Equal("made up two");
    }

    [Fact]
    public void Load_EntryPathLeavesTheFolder_IsLeftWithoutFamily()
    {
        FakeLibrary library = new();
        library.Add(
            "Show/fonts.json",
            "[{\"file\":\"../Other/fonts/Secret.ttf\",\"mime_type\":\"font/ttf\"}]"
        );
        library.Add("Other/fonts/Secret.ttf", Ttf("Not Yours"));

        byte[]? served = new FontManifestEnricher().Load(
            library.Storage.Object,
            Ulid.NewUlid(),
            "Show/fonts.json"
        );

        served.Should().BeNull();
        library.Storage.Verify(s => s.OpenRead("Other/fonts/Secret.ttf"), Times.Never);
    }

    [Fact]
    public void Load_ManifestIsNotAnArray_ReturnsNull()
    {
        FakeLibrary library = new();
        library.Add("fonts.json", "{\"oops\":true}");

        new FontManifestEnricher()
            .Load(library.Storage.Object, Ulid.NewUlid(), "fonts.json")
            .Should()
            .BeNull();
    }

    [Theory]
    [InlineData("fonts.json", true)]
    [InlineData("Show/fonts.json", true)]
    [InlineData("Show/FONTS.JSON", true)]
    [InlineData("Show/fonts.json.bak", false)]
    [InlineData("Show/video_base.m3u8", false)]
    public void IsFontManifest_MatchesOnlyTheFileName(string path, bool expected)
    {
        FontManifestEnricher.IsFontManifest(path).Should().Be(expected);
    }

    [Fact]
    public async Task Middleware_RangeRequestOnOldFontsJson_ServesEnrichedBytesWithMatchingContentRange()
    {
        FakeLibrary library = new();
        library.Add("fonts.json", OldManifest);
        library.Add("fonts/One.ttf", Ttf("Made Up One"));
        byte[] enriched = new FontManifestEnricher().Load(
            library.Storage.Object,
            Ulid.NewUlid(),
            "fonts.json"
        )!;

        ServedFolderRegistry registry = new();
        Ulid folderId = Ulid.NewUlid();
        registry.Add(folderId, Ulid.NewUlid(), "");
        DynamicStaticFilesMiddleware middleware = new(
            _ => Task.CompletedTask,
            registry,
            NullLogger<DynamicStaticFilesMiddleware>.Instance
        );
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(library.Storage.Object);
        DefaultHttpContext context = new();
        context.Request.Path = $"/{folderId}/fonts.json";
        context.Request.Headers.Range = "bytes=0-9";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(
            context,
            factory.Object,
            new NoMercy.NmSystem.Monitoring.MediaActivityMonitor()
        );

        context.Response.StatusCode.Should().Be(206);
        context
            .Response.Headers.ContentRange.ToString()
            .Should()
            .Be($"bytes 0-9/{enriched.Length}");
        ((MemoryStream)context.Response.Body).ToArray().Should().Equal(enriched[..10]);
    }
}
