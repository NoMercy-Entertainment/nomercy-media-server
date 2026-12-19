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

using FluentAssertions;
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.Security;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Security;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Specials;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardMediaWritesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private static SecurityWrites Security(
        Mock<IAbuseGuard> guard,
        Mock<IAbuseGuardSettings>? settings = null
    ) =>
        new(
            guard.Object,
            (settings ?? new Mock<IAbuseGuardSettings>()).Object,
            new Mock<IBlocklistFeedSettings>().Object
        );

    [Fact]
    public async Task Ban_NotAnAddress_IsBadRequestWithTheOldMessage()
    {
        Mock<IAbuseGuard> guard = new();

        WriteResult<IpBan> result = await Security(guard)
            .Ban("not-an-address", null, 30, CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        result.Message.Should().Be("Not a valid IP address.");
    }

    [Fact]
    public async Task Ban_PrivateAddress_IsRefusedAndNothingIsBanned()
    {
        Mock<IAbuseGuard> guard = new();

        WriteResult<IpBan> result = await Security(guard)
            .Ban("10.0.0.5", null, 30, CancellationToken.None);

        result.Message.Should().Be("Refusing to ban an address on your own network.");
        guard.Verify(
            value =>
                value.BanAsync(
                    It.IsAny<System.Net.IPAddress>(),
                    It.IsAny<string>(),
                    It.IsAny<TimeSpan>(),
                    It.IsAny<bool>(),
                    Any
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Ban_PublicAddressWithNoMinutes_BansForSixtyMinutesAsManual()
    {
        Mock<IAbuseGuard> guard = new();
        IpBan ban = new() { Address = "192.0.2.44" };
        guard
            .Setup(value =>
                value.BanAsync(
                    It.IsAny<System.Net.IPAddress>(),
                    "Manual",
                    TimeSpan.FromMinutes(60),
                    true,
                    Any
                )
            )
            .ReturnsAsync(ban);

        WriteResult<IpBan> result = await Security(guard)
            .Ban("192.0.2.44", null, 0, CancellationToken.None);

        result.Data.Should().BeSameAs(ban);
    }

    [Fact]
    public async Task Unban_UnknownAddress_IsNotFoundWithTheOldMessage()
    {
        Mock<IAbuseGuard> guard = new();
        guard.Setup(value => value.UnbanAsync("192.0.2.44", Any)).ReturnsAsync(false);

        WriteResult<string> result = await Security(guard)
            .Unban("192.0.2.44", CancellationToken.None);

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be("No ban found for that address.");
    }

    [Fact]
    public async Task UpdateSettings_ThresholdBelowOne_IsBadRequestAndStoresNothing()
    {
        Mock<IAbuseGuardSettings> settings = new();

        WriteResult<SecuritySettings> result = await Security(new Mock<IAbuseGuard>(), settings)
            .UpdateSettings(new(null, 0, null, null, null, null), CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
        settings.Verify(
            value => value.SetAsync(It.IsAny<string>(), It.IsAny<string>(), Any),
            Times.Never
        );
    }

    [Fact]
    public async Task UpdateSettings_OnlyTheGivenFields_StoresOnlyThose()
    {
        Mock<IAbuseGuardSettings> settings = new();
        settings.SetupGet(value => value.AllowlistText).Returns(string.Empty);

        await Security(new Mock<IAbuseGuard>(), settings)
            .UpdateSettings(new(false, null, null, null, null, null), CancellationToken.None);

        settings.Verify(
            value => value.SetAsync(AbuseGuardSettings.EnabledKey, "False", Any),
            Times.Once
        );
        settings.Verify(
            value => value.SetAsync(AbuseGuardSettings.MaxScoreKey, It.IsAny<string>(), Any),
            Times.Never
        );
    }

    [Fact]
    public async Task Update_UnknownSpecial_IsNotFoundWithTheOldMessage()
    {
        SpecialWrites writes = SpecialWritesOver(new InMemoryMedia());

        WriteResult<string> result = await writes.Update(
            Ulid.NewUlid(),
            new("Alpha", null, null, null, null),
            CancellationToken.None
        );

        result.Status.Should().Be(WriteStatus.NotFound);
        result.Message.Should().Be("Special not found");
    }

    [Fact]
    public async Task Update_KnownSpecial_AnswersTheTitleForTheOldMessage()
    {
        Ulid id = Ulid.NewUlid();
        SpecialWrites writes = SpecialWritesOver(
            new InMemoryMedia(new Special { Id = id, Title = "Old" })
        );

        WriteResult<string> result = await writes.Update(
            id,
            new("Alpha", null, null, null, null),
            CancellationToken.None
        );

        result.Message.Should().Be("Successfully updated {0} special.");
        result.Args.Should().Equal("Alpha");
    }

    [Fact]
    public async Task ReplaceItems_UnknownSpecial_IsNotFoundNamingTheId()
    {
        Ulid id = Ulid.NewUlid();
        SpecialWrites writes = SpecialWritesOver(new InMemoryMedia());

        WriteResult<bool> result = await writes.ReplaceItems(
            id,
            [new("movie", 603, 1)],
            CancellationToken.None
        );

        result.Message.Should().Be($"Special {id} does not exist.");
    }

    [Fact]
    public async Task ReplaceItems_KnownSpecial_PassesTheTitlesInGivenOrder()
    {
        Ulid id = Ulid.NewUlid();
        InMemoryMedia media = new(new Special { Id = id, Title = "Extras" });
        SpecialWrites writes = SpecialWritesOver(media);

        WriteResult<bool> result = await writes.ReplaceItems(
            id,
            [new("movie", 603, 1), new("episode", 1396, 2)],
            CancellationToken.None
        );

        result.Message.Should().Be("Successfully updated special items.");
        using MediaContext context = media.CreateDbContext();
        List<SpecialItem> stored = context
            .SpecialItems.Where(item => item.SpecialId == id)
            .OrderBy(item => item.Order)
            .ToList();
        stored
            .Select(item => (item.MovieId, item.EpisodeId))
            .Should()
            .Equal((603, (int?)null), ((int?)null, 1396));
    }

    private static SpecialWrites SpecialWritesOver(InMemoryMedia media)
    {
        SpecialEdits edits = new(media);
        return new(new(media), edits, new(edits), new Mock<IJobDispatcher>().Object);
    }
}
