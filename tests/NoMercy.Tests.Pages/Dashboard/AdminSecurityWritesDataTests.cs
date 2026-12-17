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
using Microsoft.AspNetCore.Http;
using NoMercy.Authorization;
using NoMercy.Database.Models.Security;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class AdminSecurityWritesDataTests
{
    private const string Address = "203.0.113.9";
    private const int OldScore = 10;
    private const int NewScore = 25;

    private sealed class StoredSecurity : ISecurityWrites
    {
        private SecuritySettings _settings = new(true, OldScore, 5, 60, 600, "");
        private int _rotations;
        private readonly List<IpBan> _bans = [];

        public Task<IReadOnlyList<IpBan>> Bans(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<IpBan>>([.. _bans]);

        public Task<WriteResult<IpBan>> Ban(
            string address,
            string? reason,
            int minutes,
            CancellationToken cancellationToken
        )
        {
            IpBan ban = new()
            {
                Address = address,
                Reason = reason ?? string.Empty,
                Manual = true,
                BannedAt = DateTime.UnixEpoch,
                ExpiresAt = DateTime.UnixEpoch.AddMinutes(minutes),
            };
            _bans.Add(ban);
            return Task.FromResult(WriteResult<IpBan>.Done(ban, "Banned"));
        }

        public Task<WriteResult<string>> Unban(
            string address,
            CancellationToken cancellationToken
        ) => throw new NotSupportedException();

        public SecuritySettings Settings() => _settings;

        public Task<WriteResult<SecuritySettings>> UpdateSettings(
            SecuritySettingsChange change,
            CancellationToken cancellationToken
        )
        {
            _settings = _settings with { MaxScore = change.MaxScore ?? _settings.MaxScore };
            return Task.FromResult(WriteResult<SecuritySettings>.Done(_settings, "Saved"));
        }

        public Task<string> BlocklistToken(CancellationToken cancellationToken) =>
            Task.FromResult($"token{_rotations}");

        public Task<string> RotateBlocklistToken(CancellationToken cancellationToken)
        {
            _rotations++;
            return Task.FromResult($"token{_rotations}");
        }
    }

    private static SecurityPageController Page(StoredSecurity security, IChangePublisher publisher)
    {
        SecurityPageController page = new(security, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.SecurityManage),
        };
        page.ControllerContext.HttpContext.Request.Scheme = "https";
        page.ControllerContext.HttpContext.Request.Host = new("server.test");

        return page;
    }

    [Fact]
    public async Task Ban_AnAddressByHand_TheBansSlotListsItAndIpBanChangeGoesOut()
    {
        RecordingPublisher publisher = new();
        SecurityPageController page = Page(new(), publisher);

        await page.Ban(
            new()
            {
                Address = Address,
                Minutes = 30,
                Reason = "Scanner",
            }
        );

        NMDataTable? bans = await page.Bans(null);
        DashboardPages.Column(bans, "address").Should().Equal(Address);
        DashboardPages.Column(bans, "reason").Should().Equal("Scanner");
        publisher.Sent<IpBan>().Should().BeTrue(nameof(IpBan));
    }

    [Fact]
    public async Task UpdateSettings_ANewThreshold_TheThresholdsSlotShowsItAndSecuritySettingsGoesOut()
    {
        RecordingPublisher publisher = new();
        SecurityPageController page = Page(new(), publisher);

        await page.UpdateSettings(new() { MaxScore = NewScore });

        DashboardSlotReads
            .ById(await page.Thresholds(null), "value")["fact_max_score"]
            .Should()
            .Be(NewScore.ToString());
        publisher.Sent<SecuritySettings>().Should().BeTrue(nameof(SecuritySettings));
    }

    [Fact]
    public async Task RotateBlocklistUrl_AfterARotation_TheAnswerCarriesTheFeedAddressOfTheNewTokenAndSecuritySettingsGoesOut()
    {
        StoredSecurity security = new();
        RecordingPublisher publisher = new();
        SecurityPageController page = Page(security, publisher);
        string before = await security.BlocklistToken(default);

        WriteAnswer answer = await page.RotateBlocklistUrl();

        string after = await security.BlocklistToken(default);
        after.Should().NotBe(before);
        answer
            .Message!.Key.Should()
            .Be($"https://server.test{SecurityPageController.FeedPath}{after}");
        DashboardSlotReads
            .ById(await page.Thresholds(null), "value")["fact_max_score"]
            .Should()
            .Be(OldScore.ToString());
        publisher.Sent<SecuritySettings>().Should().BeTrue(nameof(SecuritySettings));
    }
}
