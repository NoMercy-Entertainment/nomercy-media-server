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
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Errors;
using NoMercy.Encoder.Hardware;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class EncodingWritesDataTests
{
    private static readonly Ulid Existing = Ulid.NewUlid();
    private static readonly DateTime Made = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private const string ExistingName = "Original";

    private static BudgetDatabase NewDatabase() =>
        new(movies: 0, shows: 0, extra: context =>
            context.EncodingPresets.Add(Preset(Existing, ExistingName))
        );

    private static EncodingPreset Preset(Ulid id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            ProfileJson = "{}",
            Source = "db",
        };

    private sealed class DatabaseProfileAdds(BudgetDatabase database) : IEncoderProfileAdds
    {
        public Task<WriteResult<Ulid>> Create(
            NewEncoderProfile profile,
            Guid userId,
            CancellationToken ct
        ) => Store(profile.Name!, "Profile created");

        public Task<WriteResult<Ulid>> Clone(
            Ulid parentId,
            string? name,
            string? description,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public Task<WriteResult<Ulid>> Import(
            string? profileJson,
            string? url,
            bool trustUnsigned,
            Guid userId,
            CancellationToken ct
        ) => Store(profileJson!, "Profile imported");

        public ValidationEnvelope Validate(string? profileJson) => ValidationEnvelope.Ok();

        private async Task<WriteResult<Ulid>> Store(string name, string message)
        {
            await using MediaContext context = database.CreateDbContext();
            EncodingPreset made = Preset(Ulid.NewUlid(), name);
            context.EncodingPresets.Add(made);
            await context.SaveChangesAsync();

            return WriteResult<Ulid>.Done(made.Id, message);
        }
    }

    private sealed class DatabaseProfileForms(BudgetDatabase database) : IEncoderProfileForms
    {
        public Task<IReadOnlyDictionary<string, string>?> Sections(Ulid id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, string>?>(
                IEncoderProfileForms.SectionNames.ToDictionary(name => name, _ => "{}")
            );

        public async Task<WriteResult<bool>> Save(
            Ulid id,
            EncoderProfileForm form,
            CancellationToken ct
        )
        {
            await using MediaContext context = database.CreateDbContext();
            context.EncodingPresets.Single(preset => preset.Id == id).Name = form.Name!;
            await context.SaveChangesAsync(ct);

            return WriteResult<bool>.Done(true, "Profile saved");
        }
    }

    private static EncoderProfilesPageController ProfilesPage(
        BudgetDatabase database,
        IChangePublisher publisher
    ) =>
        new(
            new(database),
            DashboardPages.Settings(),
            Mock.Of<IEncoderProfileWrites>(),
            new DatabaseProfileAdds(database)
        )
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.EncoderManage),
        };

    [Fact]
    public async Task Create_ANewProfile_TheProfilesSlotListsItByNameAndEncodingPresetGoesOut()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        EncoderProfilesPageController page = ProfilesPage(database, publisher);

        await page.Create(new() { Name = "Fast preview", ProfileJson = "{}" });

        DashboardPages
            .Column(await page.Profiles(null), "name")
            .Should()
            .BeEquivalentTo(ExistingName, "Fast preview");
        publisher.Sent<EncodingPreset>().Should().BeTrue(nameof(EncodingPreset));
    }

    [Fact]
    public async Task Import_AProfileFromJson_TheProfilesSlotListsTheImportedProfile()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        EncoderProfilesPageController page = ProfilesPage(database, publisher);

        await page.Import(new() { ProfileJson = "Imported one" });

        DashboardPages
            .Column(await page.Profiles(null), "name")
            .Should()
            .BeEquivalentTo(ExistingName, "Imported one");
        publisher.Sent<EncodingPreset>().Should().BeTrue(nameof(EncodingPreset));
    }

    [Fact]
    public async Task Validate_AValidProfile_AnswersValidAndTheProfilesSlotStaysTheSame()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        EncoderProfilesPageController page = ProfilesPage(database, publisher);

        WriteAnswer answer = await page.Validate(new() { ProfileJson = "{}" });

        answer.Message!.Key.Should().Be("dashboard.encoder.profile_valid");
        DashboardPages.Column(await page.Profiles(null), "name").Should().Equal(ExistingName);
        publisher.Sent<EncodingPreset>().Should().BeTrue(nameof(EncodingPreset));
    }

    [Fact]
    public async Task Save_ARenamedProfile_TheFormSlotShowsTheNewNameAndEncodingPresetGoesOut()
    {
        BudgetDatabase database = NewDatabase();
        RecordingPublisher publisher = new();
        EncoderProfileEditPageController page = new(
            new(database),
            new DatabaseProfileForms(database)
        )
        {
            ControllerContext = DashboardPages.As(
                (IChangePublisher)publisher,
                MediaPermissionKeys.EncoderManage
            ),
        };

        await page.Save(new() { Id = Existing.ToString(), Name = "Renamed" });

        DashboardSlotReads
            .FieldValues(await page.Form(Existing.ToString()))["name"]
            .Should()
            .Be("Renamed");
        publisher.Sent<EncodingPreset>().Should().BeTrue(nameof(EncodingPreset));
    }

    [Fact]
    public async Task Run_ACalibration_TheMeasurementsSlotListsTheNewSpeedAndSpeedIndexGoesOut()
    {
        SpeedIndex measured = new(
            new() { [new(VideoCodecType.H264, "x264", 1280, null)] = new(40, 1.5, Made) }
        );
        Mock<IHardwareBenchmark> benchmark = new();
        benchmark.Setup(b => b.GetCachedIndex()).Returns(new SpeedIndex(new()));
        benchmark
            .Setup(b => b.CalibrateAsync(It.IsAny<CancellationToken>()))
            .Callback(() => benchmark.Setup(b => b.GetCachedIndex()).Returns(measured))
            .ReturnsAsync(measured);
        RecordingPublisher publisher = new();
        HardwarePageController page = new(benchmark.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(
                (IChangePublisher)publisher,
                MediaPermissionKeys.EncoderManage
            ),
        };
        (await page.Measurements(null))!.Rows.Should().BeEmpty();

        await page.Run();

        DashboardSlotReads
            .ById(await page.Measurements(null), "fps")
            .Should()
            .Equal(new Dictionary<string, string> { ["speed_H264_x264_1280_"] = "40" });
        publisher.Sent<SpeedIndex>().Should().BeTrue(nameof(SpeedIndex));
    }
}
