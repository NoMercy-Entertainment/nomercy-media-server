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

using System.Text.Json;
using FluentAssertions;
using Moq;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Telemetry;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// Three rules and no fourth. Refusal counts always leave, counters leave only
/// on the owner's yes, and only a marketplace plugin is mentioned at all.
/// </summary>
public class PluginTelemetryReporterTests
{
    private static readonly Ulid Marketplace = Ulid.Parse("01J9ZK5V8Y0000000000000009");
    private static readonly Ulid Sideloaded = Ulid.Parse("01J9ZK5V8Y000000000000000A");
    private static readonly Ulid OtherRepository = Ulid.Parse("01J9ZK5V8Y000000000000000B");
    private static readonly Guid Server = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset Noon = new(2026, 9, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 9, 20);

    private readonly StubPlugins _plugins = new(Marketplace, Sideloaded, OtherRepository);
    private readonly StubRefusals _refusals = new();
    private readonly PluginCrashCounter _crashes = new();
    private readonly RecordingSink _sink = new();
    private readonly MovableClock _clock = new(Noon);
    private readonly PluginTelemetryReporter _reporter;
    private bool _optedIn;

    public PluginTelemetryReporterTests()
    {
        _crashes.RecordCrash(Marketplace);
        _crashes.RecordCrash(Marketplace);
        _crashes.RecordCeilingHit(Marketplace, PluginCeiling.Cpu);
        _refusals.Add(Marketplace, PluginRefusalCodes.CapabilityNotDeclared, 3);

        Mock<IPluginInstallSourceStore> sources = new();
        sources
            .Setup(store => store.Find(Marketplace))
            .Returns(new PluginInstallSource { FromOfficialMarketplace = true });
        sources
            .Setup(store => store.Find(OtherRepository))
            .Returns(
                new PluginInstallSource { RepositoryUrl = "https://plugins.example/index.json" }
            );

        _reporter = new(
            _plugins,
            _refusals,
            _crashes,
            new StubFacts(Sideloaded),
            sources.Object,
            _sink,
            () => new(_optedIn),
            _clock,
            Server
        );
    }

    private Task SendHour() => _reporter.SendAsync(_clock.Now.AddHours(-1));

    [Fact]
    public async Task Refusal_counts_are_sent_without_any_opt_in()
    {
        await SendHour();

        _sink
            .Refusals.Should()
            .ContainSingle()
            .Which.Entries.Should()
            .Equal(
                new PluginRefusalEntry(
                    Marketplace,
                    Today,
                    "1.0.0",
                    PluginRefusalCodes.CapabilityNotDeclared,
                    3
                )
            );
    }

    [Fact]
    public async Task Only_refusals_since_the_last_report_are_sent()
    {
        await SendHour();
        await SendHour();
        _refusals.Add(Marketplace, PluginRefusalCodes.CapabilityNotDeclared, 2);
        await SendHour();

        // nomercy.tv adds them up, so a total sent twice would count twice.
        SentRefusalCounts().Should().Equal(3, 2);
    }

    [Fact]
    public async Task A_refused_report_is_sent_again()
    {
        _sink.AcceptsRefusals = false;
        await SendHour();
        _sink.AcceptsRefusals = true;
        await SendHour();

        SentRefusalCounts().Should().Equal(3, 3);
    }

    [Fact]
    public async Task More_refusals_than_one_report_may_hold_are_spread()
    {
        _refusals.Add(Marketplace, PluginRefusalCodes.CapabilityNotDeclared, 600);

        await SendHour();
        await SendHour();

        SentRefusalCounts().Should().Equal(500, 103);
    }

    [Fact]
    public async Task A_cleared_refusal_counter_starts_from_zero()
    {
        await SendHour();
        _refusals.Clear(Marketplace);
        _refusals.Add(Marketplace, PluginRefusalCodes.CapabilityNotDeclared, 1);
        await SendHour();

        SentRefusalCounts().Should().Equal(3, 1);
    }

    [Fact]
    public async Task Crash_and_ceiling_counters_need_the_opt_in()
    {
        await SendHour();

        _sink.Counters.Should().BeEmpty();
    }

    [Fact]
    public async Task With_the_opt_in_the_counters_are_included()
    {
        _optedIn = true;

        await SendHour();

        _sink
            .Counters.Should()
            .ContainSingle()
            .Which.Entries.Should()
            .Equal(new PluginCounterEntry(Marketplace, Today, "1.0.0", 2, 1, 0));
    }

    [Fact]
    public async Task The_owner_taking_it_back_stops_the_counters_without_a_restart()
    {
        _optedIn = true;
        await SendHour();
        _optedIn = false;
        await SendHour();

        _sink.Counters.Should().ContainSingle();
    }

    [Fact]
    public async Task The_counters_grow_during_a_day_and_start_again_on_the_next()
    {
        _optedIn = true;
        await SendHour();
        _crashes.RecordCrash(Marketplace);
        await SendHour();
        _clock.Now = Noon.AddHours(12);
        await SendHour();
        _clock.Now = Noon.AddHours(13);
        await SendHour();

        // nomercy.tv keeps the last counters of a day, so each report holds the whole day.
        _sink
            .Counters.SelectMany(report => report.Entries)
            .Select(entry => (entry.Day, entry.Crashes))
            .Should()
            .Equal((Today, 2), (Today, 3), (Today, 3), (Today.AddDays(1), 0));
    }

    [Fact]
    public async Task A_beta_is_reported_by_its_full_version()
    {
        _plugins.Prerelease = "-beta.2";

        await SendHour();

        _sink.Installs.Should().Contain(report => report.Version == "1.0.0-beta.2");
    }

    [Fact]
    public async Task Only_a_plugin_from_the_marketplace_is_in_a_report()
    {
        _optedIn = true;
        _refusals.Add(Sideloaded, PluginRefusalCodes.CapabilityNotDeclared, 4);
        _refusals.Add(OtherRepository, PluginRefusalCodes.CapabilityNotDeclared, 4);

        await SendHour();

        SentListings().Should().OnlyContain(listing => listing == Marketplace);
    }

    [Fact]
    public async Task The_reports_carry_no_person_and_nothing_they_watched()
    {
        _optedIn = true;

        await SendHour();

        string json = JsonSerializer.Serialize(
            new
            {
                _sink.Counters,
                _sink.Refusals,
                _sink.Installs,
            }
        );

        json.Should().NotContain("user");
        json.Should().NotContain("title");
        json.Should().NotContain("path");
    }

    [Fact]
    public async Task An_install_is_reported_once_and_again_when_it_changes()
    {
        await SendHour();
        await SendHour();
        _plugins.Version = new(1, 1, 0);
        await SendHour();
        _plugins.Remove(Marketplace);
        await SendHour();
        await SendHour();

        _sink
            .Installs.Should()
            .Equal(
                new PluginInstallReport(Server, Marketplace, "1.0.0", "server", "installed"),
                new PluginInstallReport(Server, Marketplace, "1.1.0", "server", "updated"),
                new PluginInstallReport(Server, Marketplace, "1.1.0", "server", "removed")
            );
    }

    [Fact]
    public async Task A_plugin_the_site_does_not_know_gets_no_counts()
    {
        _optedIn = true;
        _sink.AcceptsInstalls = false;

        await SendHour();

        _sink.Installs.Should().ContainSingle();
        _sink.Refusals.Should().BeEmpty();
        _sink.Counters.Should().BeEmpty();
    }

    private IEnumerable<int> SentRefusalCounts() =>
        _sink.Refusals.SelectMany(report => report.Entries).Select(entry => entry.Count);

    private IEnumerable<Ulid> SentListings() =>
        [
            .. _sink.Installs.Select(report => report.ListingId),
            .. _sink.Counters.SelectMany(report => report.Entries).Select(entry => entry.ListingId),
            .. _sink.Refusals.SelectMany(report => report.Entries).Select(entry => entry.ListingId),
        ];

    [Fact]
    public void An_unreadable_consent_file_is_read_as_no()
    {
        string folder = Path.Combine(Path.GetTempPath(), Ulid.NewUlid().ToString());
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "telemetry.json"), "{ not json");

        try
        {
            PluginTelemetryOptions
                .Load(folder)
                .ShareCounters.Should()
                .BeFalse("a file nobody can read is not somebody agreeing");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void What_the_owner_answered_survives_being_written_down()
    {
        string folder = Path.Combine(Path.GetTempPath(), Ulid.NewUlid().ToString());

        try
        {
            new PluginTelemetryOptions(true).Save(folder);

            PluginTelemetryOptions.Load(folder).ShareCounters.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private sealed class StubPlugins(params Ulid[] ids) : IPluginManifestSource
    {
        private readonly List<Ulid> _present = [.. ids];

        public Version Version { get; set; } = new(1, 0, 0);
        public string Prerelease { get; set; } = "";

        public void Remove(Ulid pluginId) => _present.Remove(pluginId);

        public PluginInfo? Find(Ulid pluginId) =>
            _present.Contains(pluginId) switch
            {
                true => Info(pluginId),
                false => null,
            };

        public IReadOnlyList<PluginInfo> All() => [.. _present.Select(Info)];

        private PluginInfo Info(Ulid id) =>
            new()
            {
                Id = id,
                Name = "Sample",
                Description = "d",
                Version = Version,
                VersionLabel = $"{Version}{Prerelease}",
                Status = PluginStatus.Active,
            };
    }

    private sealed class StubRefusals : IPluginRefusalCounter
    {
        private readonly Dictionary<Ulid, Dictionary<string, int>> _counts = [];

        public void Add(Ulid pluginId, string code, int times)
        {
            if (!_counts.TryGetValue(pluginId, out Dictionary<string, int>? held))
                _counts[pluginId] = held = [];

            held[code] = held.GetValueOrDefault(code) + times;
        }

        public void Count(Ulid pluginId, PluginRefusal refusal) => Add(pluginId, refusal.Code, 1);

        public IReadOnlyList<KeyValuePair<string, int>> Counts(Ulid pluginId) =>
            _counts.TryGetValue(pluginId, out Dictionary<string, int>? held) switch
            {
                true => [.. held],
                false => [],
            };

        public void Clear(Ulid pluginId) => _counts.Remove(pluginId);
    }

    private sealed class StubFacts(Ulid sideloaded) : IPluginInstallFacts
    {
        public PluginTier TierOf(Ulid pluginId) => PluginTier.Free;

        public bool IsSideloaded(Ulid pluginId) => pluginId == sideloaded;

        public Guid? GuestFor(Ulid pluginId) => null;
    }

    private sealed class RecordingSink : IPluginTelemetrySink
    {
        public List<PluginTelemetryReport<PluginCounterEntry>> Counters { get; } = [];
        public List<PluginTelemetryReport<PluginRefusalEntry>> Refusals { get; } = [];
        public List<PluginInstallReport> Installs { get; } = [];
        public bool AcceptsRefusals { get; set; } = true;
        public bool AcceptsInstalls { get; set; } = true;

        public Task<bool> SendCountersAsync(
            PluginTelemetryReport<PluginCounterEntry> report,
            CancellationToken ct = default
        )
        {
            Counters.Add(report);

            return Task.FromResult(true);
        }

        public Task<bool> SendRefusalsAsync(
            PluginTelemetryReport<PluginRefusalEntry> report,
            CancellationToken ct = default
        )
        {
            Refusals.Add(report);

            return Task.FromResult(AcceptsRefusals);
        }

        public Task<bool> SendInstallAsync(
            PluginInstallReport report,
            CancellationToken ct = default
        )
        {
            Installs.Add(report);

            return Task.FromResult(AcceptsInstalls);
        }
    }

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
