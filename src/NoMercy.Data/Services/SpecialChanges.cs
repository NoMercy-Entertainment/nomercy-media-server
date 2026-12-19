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

using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Specials;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Images;

namespace NoMercy.Data.Services;

/// <summary>
/// The special changes the dashboard makes: the row writes of SpecialEdits, then the change event,
/// and the color palette when a picture is new.
/// </summary>
public sealed class SpecialChanges(SpecialEdits edits)
{
    public async Task<Special?> UpdateAsync(
        Ulid id,
        string? title,
        string? overview,
        string? poster,
        string? backdrop,
        string? logo,
        CancellationToken ct = default
    )
    {
        Special? before = await edits.GetForUpdateAsync(id, ct);

        if (before is null)
            return null;

        string? palette = await PaletteOfChangedPictures(before, poster, backdrop, logo);
        Special? special = await edits.UpdateSpecialAsync(
            id,
            title,
            overview,
            poster,
            backdrop,
            logo,
            palette,
            ct
        );

        if (special is not null)
            Announce(id);

        return special;
    }

    public async Task<Special?> DeleteAsync(Ulid id, CancellationToken ct = default)
    {
        Special? special = await edits.DeleteSpecialAsync(id, ct);

        if (special is not null)
            Announce(id);

        return special;
    }

    public async Task ReorderAsync(List<SpecialOrder> orders, CancellationToken ct = default)
    {
        await edits.ReorderSpecialsAsync(orders, ct);

        foreach (SpecialOrder order in orders)
            Announce(order.Id);
    }

    public async Task<bool> ReplaceItemsAsync(
        Ulid id,
        List<SpecialItemReplacement> items,
        CancellationToken ct = default
    )
    {
        bool replaced = await edits.ReplaceSpecialItemsAsync(id, items, ct);

        if (replaced)
            Announce(id);

        return replaced;
    }

    // A palette is drawn again only when one of the three pictures is a new one.
    private static async Task<string?> PaletteOfChangedPictures(
        Special before,
        string? poster,
        string? backdrop,
        string? logo
    )
    {
        bool changed =
            (poster is not null && before.Poster != poster)
            || (backdrop is not null && before.Backdrop != backdrop)
            || (logo is not null && before.Logo != logo);

        return changed switch
        {
            true => await MovieDbImageManager.MultiColorPalette([
                new("poster", poster),
                new("backdrop", backdrop),
                new("logo", logo),
            ]),
            false => null,
        };
    }

    private static void Announce(Ulid specialId) =>
        EventBusProvider.Announce(new SpecialChangedEvent { SpecialId = specialId.ToString() });
}
