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

using NoMercy.Authorization.LiveIngest;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Codecs.MadeFile;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.MediaProcessing.Files.PlaybackFacts;

/// <summary>Finds the playback facts of one library file: a single file, or the renditions of a playlist.</summary>
public sealed class PlaybackFactsProbe(
    IStorageFactory storageFactory,
    SourceProbe sourceProbe,
    ILiveIngestKeyStore ingestKeys
)
{
    private const string FragmentedPlaylist = "hls_fmp4";
    private const string TransportPlaylist = "hls_ts";

    // A remote file up to this size is copied here for ffprobe; a larger one is read in parts.
    private const long LargestRemoteCopyBytes = 8L * 1024 * 1024;

    /// <returns>Null when the file is remote, too large to copy, and not served by this server.</returns>
    public async Task<ProbedFacts?> ProbeAsync(PlaybackFactsFile file, CancellationToken ct)
    {
        IStorage storage = storageFactory.For(file.FolderId, file.DriverId, string.Empty);
        return file.IsPlaylist
            ? await ProbePlaylistAsync(storage, file, ct)
            : await ProbeSingleFileAsync(storage, file, ct);
    }

    private async Task<ProbedFacts?> ProbeSingleFileAsync(
        IStorage storage,
        PlaybackFactsFile file,
        CancellationToken ct
    )
    {
        string path = storage.CombinePath(file.HostFolder, file.Filename.TrimStart('/'));
        long size = await storage.SizeAsync(path, ct);
        ProbedSource? source =
            !IsTooLargeToCopy(storage, size)
                ? await sourceProbe.ProbeAsync(storage, path, initPath: null, ct)
            : file.ServedPath is { } servedPath ? await ProbeServedAsync(servedPath, ct)
            : null;
        if (source is null)
            return null;

        return FactsOfSingleFile(
            file.Filename,
            size,
            source,
            file.Videos.Where(video => !video.IsSourceFile),
            file.Sounds.Where(sound => !sound.IsSourceFile)
        );
    }

    public static ProbedFacts FactsOfSingleFile(
        string filename,
        long size,
        ProbedSource source,
        IEnumerable<StoredVideo> otherVideos,
        IEnumerable<StoredAudio> otherSounds
    )
    {
        StoredVideo entry = new()
        {
            IsSourceFile = true,
            FileName = filename,
            FileSize = size,
            Container = ContainerNameReader.Read(
                source.Ffprobe,
                filename,
                hasPicture: source.Video is not null
            ),
            TotalKbps = SourceFactsReader.ReadTotalKbps(source.Ffprobe),
            Facts = source.Video,
        };
        return new(
            [.. otherVideos, entry],
            [.. otherSounds, .. ListSoundInside(filename, source.Sounds)]
        );
    }

    private static bool IsTooLargeToCopy(IStorage storage, long size) =>
        storage is not LocalStorage && size > LargestRemoteCopyBytes;

    /// <summary>Lets ffprobe read only the parts it needs, from this server's own file route.</summary>
    private async Task<ProbedSource> ProbeServedAsync(string servedPath, CancellationToken ct)
    {
        string key = ingestKeys.IssueForProbe(servedPath);
        try
        {
            LiveIngestInput input = LiveIngestInput.Make(servedPath, key);
            return await sourceProbe.ProbeAsync(input.Url, input.Arguments, ct);
        }
        finally
        {
            ingestKeys.RevokeIfUnbound(key);
        }
    }

    private async Task<ProbedFacts?> ProbePlaylistAsync(
        IStorage storage,
        PlaybackFactsFile file,
        CancellationToken ct
    )
    {
        string masterPath = storage.CombinePath(file.HostFolder, file.Filename.TrimStart('/'));
        List<HlsMasterVariant> variants = HlsMasterVariantReader.Read(
            await storage.ReadAllTextAsync(masterPath, ct)
        );
        List<StoredVideo> videos = file.Videos;
        List<StoredAudio> sounds = file.Sounds;
        foreach (StoredVideo video in videos.FindAll(video => !video.IsProbed))
        {
            RenditionPieces pieces = await FindPiecesAsync(storage, file, video, ct);
            video.Container = pieces.Init is null ? TransportPlaylist : FragmentedPlaylist;
            HlsMasterVariant? variant = variants.Find(listed =>
                OfferVersionReader.IsSameFile(video, listed.Uri)
            );
            // A picture that the master does not list cannot be played, so it needs no facts.
            if (variant is null)
                continue;

            ProbedSource source = await ProbePiecesAsync(storage, pieces, ct);
            video.Facts = source.Video is null ? null : source.Video with { BitrateKbps = null };
            video.VariantUri = variant.Uri;
            video.CodecTag =
                variant.CodecTag
                ?? RenditionCodecText.Read(storage, pieces.Folder, pieces.Playlist);
            video.TotalKbps = variant.TotalKbps;
            sounds.RemoveAll(sound => sound.IsSourceFile && sound.FileName == video.FileName);
            sounds.AddRange(ListSoundInside(video.FileName, WithoutBitrate(source.Sounds)));
        }

        foreach (StoredAudio sound in sounds.FindAll(IsUnprobedPlaylist))
        {
            RenditionPieces pieces = await FindPiecesAsync(storage, file, sound, ct);
            ProbedSource source = await ProbePiecesAsync(storage, pieces, ct);
            sound.Facts = WithoutBitrate(source.Sounds).FirstOrDefault() ?? new();
        }

        return new(videos, sounds);
    }

    public static bool IsUnprobedPlaylist(StoredAudio sound) =>
        !sound.IsSourceFile
        && sound.Facts is null
        && PlaybackFactsFile.IsPlaylistName(sound.FileName);

    private async Task<ProbedSource> ProbePiecesAsync(
        IStorage storage,
        RenditionPieces pieces,
        CancellationToken ct
    )
    {
        bool isTooLarge =
            storage is not LocalStorage
            && IsTooLargeToCopy(storage, await storage.SizeAsync(pieces.Segment, ct));
        if (!isTooLarge)
            return await sourceProbe.ProbeAsync(storage, pieces.Segment, pieces.Init, ct);

        return await ProbeServedAsync(
            pieces.ServedPlaylist
                ?? throw new InvalidOperationException(
                    $"'{pieces.Segment}' is remote, too large to copy, and not served"
                ),
            ct
        );
    }

    private static string? ServedPlaylistOf(PlaybackFactsFile file, IHash rendition) =>
        file.ServedPath is { } servedPath
            ? $"{servedPath[..servedPath.LastIndexOf('/')]}/{rendition.FileName.TrimStart('/')}"
            : null;

    private static async Task<RenditionPieces> FindPiecesAsync(
        IStorage storage,
        PlaybackFactsFile file,
        IHash rendition,
        CancellationToken ct
    )
    {
        string path = storage.CombinePath(file.HostFolder, rendition.FileName.TrimStart('/'));
        string folder = StoragePathHelpers.GetParent(path) ?? file.HostFolder;
        string playlist = await storage.ReadAllTextAsync(path, ct);
        HlsFirstPieces pieces = HlsFirstPieces.Read(playlist);
        if (pieces.Segment is null)
            throw new InvalidOperationException($"The playlist '{path}' lists no pieces");

        return new(
            storage.CombinePath(folder, Uri.UnescapeDataString(pieces.Segment)),
            pieces.Init is null
                ? null
                : storage.CombinePath(folder, Uri.UnescapeDataString(pieces.Init)),
            folder,
            playlist.Split('\n'),
            ServedPlaylistOf(file, rendition)
        );
    }

    // The bit rate of the first seconds says nothing about the whole.
    private static IEnumerable<SoundFacts> WithoutBitrate(List<SoundFacts> sounds) =>
        sounds.Select(sound => sound with { BitrateKbps = null });

    private static IEnumerable<StoredAudio> ListSoundInside(
        string fileName,
        IEnumerable<SoundFacts> sounds
    ) =>
        sounds.Select(facts => new StoredAudio
        {
            IsSourceFile = true,
            FileName = fileName,
            Language = facts.Language ?? "",
            Facts = facts,
        });

    private sealed record RenditionPieces(
        string Segment,
        string? Init,
        string Folder,
        string[] Playlist,
        string? ServedPlaylist
    );
}
