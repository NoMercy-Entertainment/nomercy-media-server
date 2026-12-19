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

using NoMercy.Data.Services;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Encoder;

[Trait("Category", "Characterization")]
public class EncodingPresetQueriesTests : IDisposable
{
    private readonly InMemoryMedia _media = new();
    private readonly EncodingPresetQueries _queries;
    private readonly EncodingPresetEdits _edits;

    public EncodingPresetQueriesTests()
    {
        _queries = new(_media);
        _edits = new(_media);
    }

    private async Task<List<EncodingPreset>> Page(
        string? tagFilter = null,
        int pageSize = 100,
        int pageIndex = 0
    ) => EncodingPresetListing.Page(await _queries.Matching(tagFilter), pageSize, pageIndex);

    [Fact]
    public async Task CreateAsync_PersistsPresetAndAssignsTimestamps()
    {
        EncodingPreset preset = Build(name: "General 1080p");

        EncodingPreset saved = await _edits.CreateAsync(preset);

        Assert.NotEqual(default, saved.CreatedAt);
        Assert.Equal(saved.CreatedAt, saved.UpdatedAt);

        EncodingPreset? loaded = await _queries.GetByIdAsync(saved.Id);
        Assert.NotNull(loaded);
        Assert.Equal("General 1080p", loaded!.Name);
    }

    [Fact]
    public async Task GetByNameAsync_ReturnsExactMatch()
    {
        await _edits.CreateAsync(Build(name: "Anime"));
        await _edits.CreateAsync(Build(name: "Archive"));

        EncodingPreset? anime = await _queries.GetByNameAsync("Anime");

        Assert.NotNull(anime);
        Assert.Equal("Anime", anime!.Name);
    }

    [Fact]
    public async Task Page_OrdersDefaultThenUserThenBuiltInsInPickOrderThenMusic()
    {
        string[] shuffled =
        [
            "Music MP3 320k",
            "DASH Streaming (Universal)",
            "HEVC Space Saver",
            "Remux (Lossless MKV)",
            "H.264 Streaming (Universal)",
            "Music FLAC Lossless",
            "AV1 Archive (Maximum Compression)",
        ];
        foreach (string name in shuffled)
            await _edits.CreateAsync(Build(name: name, isBuiltIn: true));
        await _edits.CreateAsync(Build(name: "zzz-user", isBuiltIn: false));
        await _edits.CreateAsync(Build(name: "aaa-user", isBuiltIn: false));

        List<EncodingPreset> page = await Page();

        Assert.Equal(
            [
                "Remux (Lossless MKV)",
                "aaa-user",
                "zzz-user",
                "H.264 Streaming (Universal)",
                "HEVC Space Saver",
                "AV1 Archive (Maximum Compression)",
                "DASH Streaming (Universal)",
                "Music FLAC Lossless",
                "Music MP3 320k",
            ],
            page.Select(p => p.Name).ToArray()
        );
    }

    [Fact]
    public async Task Page_PagesFollowPickOrder()
    {
        await _edits.CreateAsync(Build(name: "HEVC Space Saver", isBuiltIn: true));
        await _edits.CreateAsync(Build(name: "Remux (Lossless MKV)", isBuiltIn: true));
        await _edits.CreateAsync(Build(name: "my-own", isBuiltIn: false));

        List<EncodingPreset> second = await Page(pageSize: 2, pageIndex: 1);

        Assert.Equal(["HEVC Space Saver"], second.Select(p => p.Name).ToArray());
    }

    [Fact]
    public async Task UpdateAsync_AppliesChanges_AndRefreshesTimestamp()
    {
        EncodingPreset original = await _edits.CreateAsync(
            Build(name: "V1", description: "before")
        );

        await Task.Delay(5); // Ensure UtcNow moves forward.
        EncodingPreset? updated = await _edits.UpdateAsync(original.Id, p =>
            p.Description = "after"
        );

        Assert.NotNull(updated);
        Assert.Equal("after", updated!.Description);
        Assert.True(updated.UpdatedAt >= original.UpdatedAt);
    }

    [Fact]
    public async Task UpdateAsync_BuiltInPreset_Throws()
    {
        EncodingPreset builtin = await _edits.CreateAsync(Build(isBuiltIn: true));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _edits.UpdateAsync(builtin.Id, p => p.Description = "nope")
        );
    }

    [Fact]
    public async Task DeleteAsync_BuiltInPreset_Throws()
    {
        EncodingPreset builtin = await _edits.CreateAsync(Build(isBuiltIn: true));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _edits.DeleteAsync(builtin.Id));
    }

    [Fact]
    public async Task DeleteAsync_UserPreset_Removes()
    {
        EncodingPreset user = await _edits.CreateAsync(Build(isBuiltIn: false));

        bool removed = await _edits.DeleteAsync(user.Id);

        Assert.True(removed);
        Assert.Null(await _queries.GetByIdAsync(user.Id));
    }

    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        bool removed = await _edits.DeleteAsync(Ulid.NewUlid());
        Assert.False(removed);
    }

    [Fact]
    public async Task UpdateAsync_UnknownId_ReturnsNull()
    {
        EncodingPreset? updated = await _edits.UpdateAsync(Ulid.NewUlid(), _ => { });
        Assert.Null(updated);
    }

    [Fact]
    public async Task GetTotalCountAsync_CountsEveryRow()
    {
        int before = await _queries.GetTotalCountAsync();

        await _edits.CreateAsync(Build(name: "a"));
        await _edits.CreateAsync(Build(name: "b"));
        await _edits.CreateAsync(Build(name: "c"));

        int count = await _queries.GetTotalCountAsync();

        Assert.Equal(before + 3, count);
    }

    [Fact]
    public async Task GetTotalCountAsync_WithTagFilter_CountsOnlyMatchingRows()
    {
        await _edits.CreateAsync(Build(name: "a", tags: "anime,1080p"));
        await _edits.CreateAsync(Build(name: "b", tags: "archival"));
        await _edits.CreateAsync(Build(name: "c"));

        int count = await _queries.GetTotalCountAsync("anime");

        Assert.Equal(1, count);
    }

    public void Dispose()
    {
        _media.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Matching_TagFilter_ReturnsOnlyMatches()
    {
        await _edits.CreateAsync(Build(name: "Anime 1080p", tags: "anime,1080p,h264"));
        await _edits.CreateAsync(Build(name: "Archive", tags: "archival,h265"));
        await _edits.CreateAsync(Build(name: "Web", tags: "web,720p"));

        List<EncodingPreset> animeMatches = await Page(tagFilter: "anime");
        List<EncodingPreset> hevcMatches = await Page(tagFilter: "h265");

        Assert.Single(animeMatches);
        Assert.Equal("Anime 1080p", animeMatches[0].Name);
        Assert.Single(hevcMatches);
        Assert.Equal("Archive", hevcMatches[0].Name);
    }

    [Fact]
    public async Task Matching_TagFilter_IsCaseInsensitive()
    {
        await _edits.CreateAsync(Build(name: "a", tags: "Anime,Drama"));

        List<EncodingPreset> lower = await Page(tagFilter: "anime");
        List<EncodingPreset> upper = await Page(tagFilter: "ANIME");

        Assert.Single(lower);
        Assert.Single(upper);
    }

    [Fact]
    public async Task Matching_TagFilter_UnknownTagReturnsEmpty()
    {
        await _edits.CreateAsync(Build(tags: "anime"));

        List<EncodingPreset> matches = await Page(tagFilter: "nonexistent");

        Assert.Empty(matches);
    }

    [Fact]
    public async Task GetAllTagsAsync_ReturnsDistinctSortedTags()
    {
        await _edits.CreateAsync(Build(name: "a", tags: "anime,1080p"));
        await _edits.CreateAsync(Build(name: "b", tags: "anime,archival"));
        await _edits.CreateAsync(Build(name: "c", tags: null));

        IReadOnlyList<string> tags = await _queries.GetAllTagsAsync();

        Assert.Equal(["1080p", "anime", "archival"], tags);
    }

    [Fact]
    public async Task HasChildrenAsync_IsTrueOnlyForAPresetSomethingInheritsFrom()
    {
        EncodingPreset parent = await _edits.CreateAsync(Build(name: "Parent"));
        EncodingPreset child = Build(name: "Child");
        child.ParentPresetId = parent.Id;
        await _edits.CreateAsync(child);

        Assert.True(await _queries.HasChildrenAsync(parent.Id));
        Assert.False(await _queries.HasChildrenAsync(child.Id));
    }

    private static EncodingPreset Build(
        string name = "Sample",
        string? description = null,
        string? tags = null,
        bool isBuiltIn = false
    ) =>
        new()
        {
            Name = name,
            Description = description,
            Tags = tags,
            ProfileJson =
                "{\"Name\":\"sample\",\"Format\":\"Hls\",\"VideoOutputs\":[],\"AudioOutputs\":[],\"SubtitleOutputs\":[]}",
            IsBuiltIn = isBuiltIn,
        };
}
