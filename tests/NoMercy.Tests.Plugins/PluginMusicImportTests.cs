using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Library;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// A downloader plugin hands a finished album to the host, which runs the same
/// music jobs as a manual "Add selection". No path is absolute, accepted is not
/// completed, and a repeat does not queue a second job.
/// </summary>
public class PluginMusicImportTests
{
    private static readonly Ulid Plugin = Ulid.Parse("01J9ZK5V8Y0000000000000004");
    private const string Granted = "01J9ZK5V8Y0000000000000009";
    private static readonly Guid Release = Guid.Parse("11111111-2222-3333-4444-555555555555");

    private static PluginMusicImportRequest Request(
        string album = "Artist/Album",
        string destination = "Artist/Album",
        Guid? release = null,
        string library = Granted
    ) =>
        new()
        {
            SourceScope = "downloads",
            AlbumPath = album,
            Library = new(Ulid.Parse(library)),
            DestinationFolder = destination,
            ReleaseGuid = release ?? Release,
        };

    private static (PluginMusicImport Import, Dispatcher Dispatcher) Build(bool mayWrite = true)
    {
        Dispatcher dispatcher = new();
        return (new(Plugin, new Check(mayWrite), dispatcher, NullLogger.Instance), dispatcher);
    }

    [Fact]
    public async Task A_valid_album_is_accepted_with_an_owned_job_handle()
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build();

        PluginMusicImportResult result = await import.SubmitAsync(Request());

        result.Accepted.Should().BeTrue();
        result.Job.Should().NotBeNull();
        result.Duplicate.Should().BeFalse();
        dispatcher.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("/etc/music")]
    [InlineData("C:\\music")]
    [InlineData("../outside")]
    [InlineData("Artist/../../outside")]
    public async Task An_absolute_or_escaping_path_is_refused(string path)
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build();

        PluginMusicImportResult result = await import.SubmitAsync(Request(album: path));

        result.Accepted.Should().BeFalse();
        result.Refusal!.Code.Should().Be(PluginRefusalCodes.LibraryImportDenied);
        dispatcher.Calls.Should().Be(0);
    }

    [Fact]
    public async Task An_absolute_destination_is_refused()
    {
        (PluginMusicImport import, _) = Build();

        PluginMusicImportResult result = await import.SubmitAsync(Request(destination: "/music"));

        result.Accepted.Should().BeFalse();
    }

    [Fact]
    public async Task An_empty_release_guid_is_refused()
    {
        (PluginMusicImport import, _) = Build();

        PluginMusicImportResult result = await import.SubmitAsync(Request(release: Guid.Empty));

        result.Accepted.Should().BeFalse();
    }

    [Fact]
    public async Task An_ungranted_library_is_refused()
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build(mayWrite: false);

        PluginMusicImportResult result = await import.SubmitAsync(Request());

        result.Accepted.Should().BeFalse();
        dispatcher.Calls.Should().Be(0);
    }

    [Fact]
    public async Task A_repeated_submission_answers_the_same_job_and_queues_nothing_new()
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build();

        PluginMusicImportResult first = await import.SubmitAsync(Request());
        PluginMusicImportResult second = await import.SubmitAsync(Request());

        second.Duplicate.Should().BeTrue();
        second.Job.Should().Be(first.Job);
        dispatcher.Calls.Should().Be(1);
    }

    [Fact]
    public async Task A_different_edition_is_a_different_job()
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build();

        await import.SubmitAsync(Request());
        PluginMusicImportResult other = await import.SubmitAsync(Request(release: Guid.NewGuid()));

        other.Duplicate.Should().BeFalse();
        dispatcher.Calls.Should().Be(2);
    }

    [Fact]
    public async Task A_dispatch_failure_is_answered_and_a_retry_is_not_a_duplicate()
    {
        (PluginMusicImport import, Dispatcher dispatcher) = Build();
        dispatcher.Fail = true;

        PluginMusicImportResult failed = await import.SubmitAsync(Request());
        dispatcher.Fail = false;
        PluginMusicImportResult retry = await import.SubmitAsync(Request());

        failed.Accepted.Should().BeFalse();
        retry.Accepted.Should().BeTrue();
        retry.Duplicate.Should().BeFalse();
    }

    private sealed class Check(bool mayWrite) : IPluginLibraryWriteCheck
    {
        public Task<bool> MayWriteToLibraryAsync(string library, CancellationToken ct = default) =>
            Task.FromResult(mayWrite);
    }

    private sealed class Dispatcher : IPluginMusicImportDispatcher
    {
        public int Calls { get; private set; }

        public bool Fail { get; set; }

        public Task<JobId> DispatchAsync(
            PluginMusicImportRequest request,
            CancellationToken ct = default
        )
        {
            if (Fail)
                throw new InvalidOperationException("queue down");
            Calls++;
            return Task.FromResult(new JobId(Ulid.NewUlid()));
        }
    }
}
