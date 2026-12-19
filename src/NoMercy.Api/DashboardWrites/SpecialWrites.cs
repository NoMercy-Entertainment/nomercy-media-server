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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Specials;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The special writes the dashboard runs, over the same repository and rescan helper as the old routes.</summary>
public sealed class SpecialWrites(
    SpecialCatalogQueries specialQueries,
    SpecialEdits specialEdits,
    SpecialChanges specialChanges,
    IJobDispatcher jobDispatcher
) : ISpecialWrites
{
    public async Task<WriteResult<Special>> Create(Guid userId, CancellationToken ct)
    {
        try
        {
            Special special = await specialEdits.CreateSpecialAsync(userId, ct);
            return WriteResult<Special>.Done(special, "Successfully created a new special.");
        }
        catch (Exception ex)
        {
            return WriteResult<Special>.Refused(
                WriteStatus.Failed,
                "Something went wrong creating the special",
                ex
            );
        }
    }

    public async Task<WriteResult<string>> Update(
        Ulid specialId,
        SpecialEdit edit,
        CancellationToken ct
    )
    {
        try
        {
            Special? special = await specialChanges.UpdateAsync(
                specialId,
                edit.Title,
                edit.Overview,
                edit.Poster,
                edit.Backdrop,
                edit.Logo,
                ct
            );

            return special switch
            {
                null => WriteResult<string>.Refused(WriteStatus.NotFound, "Special not found"),
                _ => WriteResult<string>.Done(
                    special.Title ?? string.Empty,
                    "Successfully updated {0} special.",
                    special.Title ?? string.Empty
                ),
            };
        }
        catch (Exception exception)
        {
            return WriteResult<string>.Refused(
                WriteStatus.Failed,
                "Something went wrong updating the special",
                exception
            );
        }
    }

    public async Task<WriteResult<bool>> ReplaceItems(
        Ulid specialId,
        IReadOnlyList<SpecialItemChange> items,
        CancellationToken ct
    )
    {
        List<SpecialItemReplacement> replacements =
        [
            .. items.Select(item => new SpecialItemReplacement(
                item.MediaType,
                item.MediaId,
                item.Order
            )),
        ];

        return await specialChanges.ReplaceItemsAsync(specialId, replacements, ct) switch
        {
            true => WriteResult<bool>.Done(true, "Successfully updated special items."),
            false => WriteResult<bool>.Refused(
                WriteStatus.NotFound,
                $"Special {specialId} does not exist."
            ),
        };
    }

    public async Task<bool> Delete(Ulid specialId, CancellationToken ct) =>
        await specialChanges.DeleteAsync(specialId, ct) is not null;

    public async Task<bool> SetOrder(Ulid specialId, int order, CancellationToken ct)
    {
        List<Special> specials = await specialQueries.GetAllSpecialsSortableAsync(ct);

        if (specials.All(special => special.Id != specialId))
            return false;

        await specialChanges.ReorderAsync([new(specialId, order)], ct);
        return true;
    }

    public async Task<bool> Rescan(Ulid specialId, CancellationToken ct)
    {
        Special? special = await specialQueries.GetSpecialForRescanAsync(specialId);

        if (special is null)
            return false;

        FileRescans.ForSpecial(jobDispatcher, special, []);
        EventBusProvider.Announce(new SpecialChangedEvent { SpecialId = specialId.ToString() });
        return true;
    }
}
