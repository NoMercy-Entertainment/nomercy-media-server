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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization.LiveIngest;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.Storage;
using NoMercy.Tests.Api.Media;
using Xunit;

namespace NoMercy.Tests.Api.Services;

[Trait("Category", "Unit")]
public sealed class PlaybackOfferServiceTests : IDisposable
{
    private const string Master = """
        #EXTM3U
        #EXT-X-STREAM-INF:BANDWIDTH=6200000,RESOLUTION=1920x1080,FRAME-RATE=24,CODECS="avc1.640028,mp4a.40.2"
        video/video.m3u8
        """;

    // Far above the second that the masters get, far below a storage that never answers.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly Mock<IStorage> _storage = new();
    private readonly ManualResetEventSlim _storageWakesUp = new();

    public void Dispose()
    {
        _storageWakesUp.Set();
        _storageWakesUp.Dispose();
    }

    private PlaybackOfferService MakeService(params VideoFile[] files) =>
        MakeServiceOn(_storage.Object, files);

    internal static PlaybackOfferService MakeServiceOn(IStorage storage, params VideoFile[] files)
    {
        Mock<IOfferFileRepository> repository = new();
        repository
            .Setup(offerFiles =>
                offerFiles.ListItemFilesAsync(
                    It.IsAny<IReadOnlyCollection<Ulid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([.. files]);
        return MakeServiceOn(storage, repository.Object);
    }

    private static PlaybackOfferService MakeServiceOn(
        IStorage storage,
        IOfferFileRepository repository,
        AskedFileProbe? askedFiles = null
    )
    {
        HardwareCapabilities hardware = new(Gpus: [], CpuCores: 8);
        SpeedIndex speeds = new(
            new() { [new(VideoCodecType.H264, "libx264", 1920, null)] = new(120, 5, default) }
        );
        return new(
            new(
                new(
                    new LiveQualitySelector(new CodecResolver(new()), hardware),
                    Mock.Of<ISpeedIndexProvider>(provider => provider.Current == speeds),
                    new ResourceBudget(hardware.Gpus, hardware.CpuCores)
                )
            ),
            new(storage),
            repository,
            askedFiles ?? MakeAskedProbe(Mock.Of<IPlaybackFactsStore>()),
            NullLogger<PlaybackOfferService>.Instance
        );
    }

    // A library that knows none of these files, so there is nothing to probe.
    private static AskedFileProbe MakeAskedProbe(IPlaybackFactsStore store) =>
        new(
            store,
            new(
                Mock.Of<IStorageFactory>(),
                new(
                    Mock.Of<IMediaAnalyzer>(),
                    new(Mock.Of<IProcessRunner>(), new EncoderOptions())
                ),
                Mock.Of<ILiveIngestKeyStore>()
            ),
            new(),
            NullLogger<AskedFileProbe>.Instance
        );

    private static VideoFile MakeProbedFile(int movieId) =>
        new()
        {
            Filename = "/film.mkv",
            Folder = $"/{movieId}",
            Duration = "00:42:00",
            MovieId = movieId,
            Metadata = new()
            {
                _video = JsonConvert.SerializeObject(
                    new[] { WatchTitles.MakeProbedPicture("/film.mkv") }
                ),
            },
        };

    private static VideoFile MakePlaylistFile(int movieId) =>
        new()
        {
            Filename = "/film.m3u8",
            Folder = $"/{movieId}",
            Duration = "00:42:00",
            MovieId = movieId,
        };

    private static VideoPlaylistResponseDto[] MakeItems(params VideoFile[] files) =>
        [.. files.Select(file => new VideoPlaylistResponseDto { VideoId = file.Id })];

    [Theory]
    [InlineData(25, 25)]
    [InlineData(26, 0)]
    public async Task AddOffers_ListOfThisLength_HasThisManyOffers(int length, int offers)
    {
        VideoFile[] files = [.. Enumerable.Range(1, length).Select(MakeProbedFile)];
        VideoPlaylistResponseDto[] items = MakeItems(files);

        await MakeService(files).AddOffersAsync(items, CancellationToken.None);

        items.Count(item => item.Offer?.FileId == item.VideoId.ToString()).Should().Be(offers);
        items.Count(item => item.Offer is null).Should().Be(length - offers);
    }

    [Fact]
    public async Task AddOffers_MasterThatCanBeRead_GivesTheOfferOfThePlaylist()
    {
        VideoFile playlist = MakePlaylistFile(movieId: 1);
        VideoPlaylistResponseDto[] items = MakeItems(playlist);
        _storage
            .Setup(storage =>
                storage.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(Master);

        await MakeService(playlist).AddOffersAsync(items, CancellationToken.None);

        items[0].Offer?.FileId.Should().Be(playlist.Id.ToString());
        items[0].Offer.Should().NotBeNull();
    }

    private PlaybackOfferService MakeServiceOnDatabase(Task<List<VideoFile>> answer)
    {
        Mock<IOfferFileRepository> repository = new();
        repository
            .Setup(offerFiles =>
                offerFiles.ListItemFilesAsync(
                    It.IsAny<IReadOnlyCollection<Ulid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(answer);
        return MakeServiceOn(_storage.Object, repository.Object);
    }

    [Fact]
    public async Task AddOffers_ProbeOfTheStartingItemThatHangs_LeavesTheOtherItemsTheirOffers()
    {
        VideoFile unread = new()
        {
            Filename = "/film.mp4",
            Folder = "/1",
            Duration = "00:42:00",
            MovieId = 1,
            MetadataId = Ulid.NewUlid(),
        };
        VideoFile probed = MakeProbedFile(movieId: 2);
        VideoPlaylistResponseDto[] items = MakeItems(unread, probed);
        Mock<IPlaybackFactsStore> store = new();
        store
            .Setup(facts => facts.FindAsync(It.IsAny<Ulid>(), It.IsAny<CancellationToken>()))
            .Returns(new TaskCompletionSource<PlaybackFactsFile?>().Task);
        Mock<IOfferFileRepository> repository = new();
        repository
            .Setup(offerFiles =>
                offerFiles.ListItemFilesAsync(
                    It.IsAny<IReadOnlyCollection<Ulid>>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([unread, probed]);
        using AskedFileProbe askedFiles = MakeAskedProbe(store.Object);
        PlaybackOfferService service = MakeServiceOn(
            _storage.Object,
            repository.Object,
            askedFiles
        );

        await service.AddOffersAsync(items, CancellationToken.None).WaitAsync(Patience);

        items[0].Offer.Should().BeNull();
        items[1].Offer?.FileId.Should().Be(probed.Id.ToString());
    }

    [Fact]
    public async Task AddOffers_ListThatStartsInTheMiddle_ReadsTheStartingItemAndItsSuccessorFirst()
    {
        VideoFile[] files = [.. Enumerable.Range(1, 4).Select(MakePlaylistFile)];
        VideoPlaylistResponseDto[] items = MakeItems(files);
        items[2].Progress = new() { Time = 60, Date = DateTime.UnixEpoch };
        ConcurrentQueue<string> reads = new();
        foreach (VideoFile file in files)
            file.HostFolder = $"/{file.MovieId}";
        _storage
            .Setup(storage => storage.CombinePath(It.IsAny<string>(), It.IsAny<string[]>()))
            .Returns((string parent, string[] _) => parent);
        _storage
            .Setup(storage =>
                storage.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .Returns(
                async (string path, CancellationToken _) =>
                {
                    reads.Enqueue(path);
                    await Task.Delay(TimeSpan.FromMilliseconds(400));
                    return Master;
                }
            );

        await MakeService(files).AddOffersAsync(items, CancellationToken.None);

        reads
            .Take(2)
            .Should()
            .SatisfyRespectively(
                first => first.Should().Be("/3"),
                second => second.Should().Be("/4")
            );
        items.Should().OnlyContain(item => item.Offer != null);
    }

    [Fact]
    public async Task AddOffers_DatabaseThatFails_LeavesTheAnswerWithoutOffers()
    {
        VideoPlaylistResponseDto[] items = MakeItems(MakeProbedFile(movieId: 1));
        PlaybackOfferService service = MakeServiceOnDatabase(
            Task.FromException<List<VideoFile>>(new InvalidOperationException("database is locked"))
        );

        await service.AddOffersAsync(items, CancellationToken.None);

        items[0].Offer.Should().BeNull();
    }

    [Fact]
    public async Task AddOffers_DatabaseThatDoesNotAnswer_DoesNotHoldTheAnswer()
    {
        VideoPlaylistResponseDto[] items = MakeItems(MakeProbedFile(movieId: 1));
        TaskCompletionSource<List<VideoFile>> never = new();

        await MakeServiceOnDatabase(never.Task)
            .AddOffersAsync(items, CancellationToken.None)
            .WaitAsync(Patience);

        items[0].Offer.Should().BeNull();
    }

    [Fact]
    public async Task AddOffers_RequestThatIsGone_IsCancelled()
    {
        using CancellationTokenSource request = new();
        TaskCompletionSource<List<VideoFile>> never = new();
        Task adding = MakeServiceOnDatabase(never.Task)
            .AddOffersAsync(MakeItems(MakeProbedFile(movieId: 1)), request.Token);

        await request.CancelAsync();

        await adding
            .Invoking(task => task.WaitAsync(Patience))
            .Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AddOffers_StorageThatDoesNotAnswer_LeavesOnlyThatItemWithoutAnOffer()
    {
        // A sleeping share blocks the thread that opens the file and hears no cancellation.
        _storage
            .Setup(storage =>
                storage.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .Returns(() =>
            {
                _storageWakesUp.Wait(Patience * 2);
                return Task.FromResult(Master);
            });

        await AssertOnlyTheProbedFileHasAnOfferAsync();
    }

    [Fact]
    public async Task AddOffers_MasterThatIsGone_LeavesOnlyThatItemWithoutAnOffer()
    {
        _storage
            .Setup(storage =>
                storage.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .ThrowsAsync(new FileNotFoundException());

        await AssertOnlyTheProbedFileHasAnOfferAsync();
    }

    private async Task AssertOnlyTheProbedFileHasAnOfferAsync()
    {
        VideoFile playlist = MakePlaylistFile(movieId: 1);
        VideoFile probed = MakeProbedFile(movieId: 2);
        VideoPlaylistResponseDto[] items = MakeItems(playlist, probed);

        await MakeService(playlist, probed)
            .AddOffersAsync(items, CancellationToken.None)
            .WaitAsync(Patience);

        items[0].Offer.Should().BeNull();
        items[1].Offer?.FileId.Should().Be(probed.Id.ToString());
        items[1].Offer.Should().NotBeNull();
    }
}
