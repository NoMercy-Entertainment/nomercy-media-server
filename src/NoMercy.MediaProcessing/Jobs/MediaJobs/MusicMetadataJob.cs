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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Music;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.MusicBrainz.Models;
using NoMercy.Providers.Tadb.Client;
using NoMercy.Providers.Tadb.Models;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

[Serializable]
public class MusicMetadataJob : AbstractMusicDescriptionJob
{
    private const string English = "EN";
    public override string QueueName => "music";
    public override int Priority => 6;

    /// <summary>
    /// The artist this job describes, or <see cref="Guid.Empty"/> when it describes
    /// a release group instead.
    /// <para>
    /// An id rather than the artist: the whole MusicBrainz artist graph — every
    /// recording it appears on — was being serialized into the payload at around
    /// 70KB a job, and the only thing ever read back out of it was this id.
    /// </para>
    /// </summary>
    public Guid ArtistId { get; set; }

    /// <summary>
    /// The release group this job describes, or <see cref="Guid.Empty"/> when it
    /// describes an artist instead.
    /// </summary>
    public Guid ReleaseGroupId { get; set; }

    // Read from a payload but never written back to one, so a job queued before
    // the ids replaced the graphs still knows which artist it describes.
    public MusicBrainzArtist? MusicBrainzArtist { get; set; }

    public bool ShouldSerializeMusicBrainzArtist() => false;

    public MusicBrainzReleaseGroup? MusicBrainzReleaseGroup { get; set; }

    public bool ShouldSerializeMusicBrainzReleaseGroup() => false;

    public MusicMetadataJob()
    {
        //
    }

    [ActivatorUtilitiesConstructor]
    public MusicMetadataJob(ILoggerFactory loggerFactory)
        : base(loggerFactory) { }

    public MusicMetadataJob(MusicBrainzArtist musicBrainzArtist)
    {
        ArtistId = musicBrainzArtist.Id;
    }

    public MusicMetadataJob(MusicBrainzReleaseGroup? musicBrainzReleaseGroup)
    {
        ReleaseGroupId = musicBrainzReleaseGroup?.Id ?? Guid.Empty;
    }

    public override async Task Handle()
    {
        if (ArtistId == Guid.Empty && MusicBrainzArtist is not null)
            ArtistId = MusicBrainzArtist.Id;

        if (ReleaseGroupId == Guid.Empty && MusicBrainzReleaseGroup is not null)
            ReleaseGroupId = MusicBrainzReleaseGroup.Id;

        if (ArtistId != Guid.Empty)
            await TryHandleAsync(HandleArtistAsync);
        else if (ReleaseGroupId != Guid.Empty)
            await TryHandleAsync(HandleReleaseGroupAsync);
    }

    private async Task HandleArtistAsync()
    {
        TadbArtistClient artistClient = new();
        TadbArtist? result = await artistClient.ByMusicBrainzId(ArtistId);

        await StoreFetchedDescriptionAsync(
            descriptions: result?.Descriptions,
            store: (context, descriptions) =>
                MusicDescriptionEdits.StoreArtistAsync(
                    context: context,
                    artistId: ArtistId,
                    readDetails: () =>
                        (EnglishDescription(descriptions), result?.IntFormedYear?.ToInt()),
                    createTranslations: () =>
                        TranslationRows(descriptions, artistId: ArtistId, releaseGroupId: null)
                )
        );
    }

    private async Task HandleReleaseGroupAsync()
    {
        TadbReleaseGroupClient releaseClient = new();
        TadbAlbum? result = await releaseClient.ByMusicBrainzId(ReleaseGroupId);

        await StoreFetchedDescriptionAsync(
            descriptions: result?.Descriptions,
            store: (context, descriptions) =>
                MusicDescriptionEdits.StoreReleaseGroupAsync(
                    context: context,
                    releaseGroupId: ReleaseGroupId,
                    readDescription: () => EnglishDescription(descriptions),
                    createTranslations: () =>
                        TranslationRows(
                            descriptions,
                            artistId: null,
                            releaseGroupId: ReleaseGroupId
                        )
                )
        );
    }

    private static async Task StoreFetchedDescriptionAsync(
        List<TadbLanguageDescription>? descriptions,
        Func<MediaContext, List<TadbLanguageDescription>, Task> store
    )
    {
        if (descriptions is null)
            return;

        await using MediaContext context = new();
        await store(context, descriptions);
    }

    private static string? EnglishDescription(List<TadbLanguageDescription> descriptions) =>
        descriptions
            .Where(entry => entry.Iso31661 == English)
            .Select(entry => entry.Description)
            .FirstOrDefault();

    private static List<Translation> TranslationRows(
        List<TadbLanguageDescription> descriptions,
        Guid? artistId,
        Guid? releaseGroupId
    ) =>
        descriptions.ConvertAll(entry => new Translation
        {
            ArtistId = artistId,
            ReleaseGroupId = releaseGroupId,
            Iso31661 = entry.Iso31661,
            Description = entry.Description,
        });

    private async Task TryHandleAsync(Func<Task> handle)
    {
        try
        {
            await handle();
        }
        catch (Exception error)
        {
            if (!error.Message.Contains("404"))
                Log.LogTrace("{Message}", error.Message);
        }
    }
}
