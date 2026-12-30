// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database;
using NoMercy.Database.Queries.Images;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

public abstract class PaletteSource<TEntity, TId>(
    string entityType,
    Func<MediaContext, TEntity, TId, CancellationToken, Task<PaletteResult>> generate
) : IPaletteSource
    where TEntity : ColorPaletteTimeStamps
    where TId : struct, IParsable<TId>
{
    public string EntityType => entityType;

    public async Task<string?> CurrentPaletteAsync(
        MediaContext db,
        string entityId,
        CancellationToken ct
    )
    {
        TId id = TId.Parse(entityId, provider: null);
        return await PaletteQueries<TEntity, TId>.ReadAsync(db, id, ct);
    }

    public async Task<PaletteResult> GenerateAsync(
        MediaContext db,
        string entityId,
        CancellationToken ct
    )
    {
        TId id = TId.Parse(entityId, provider: null);
        TEntity? entity = await PaletteQueries<TEntity, TId>.FindForGenerationAsync(db, id, ct);
        if (entity is null)
            return PaletteResult.NoImage();

        return await generate(db, entity, id, ct);
    }

    public async Task PersistAsync(
        MediaContext db,
        string entityId,
        string json,
        CancellationToken ct
    )
    {
        TId id = TId.Parse(entityId, provider: null);
        await PaletteQueries<TEntity, TId>.StoreAsync(context: db, id: id, json: json, ct: ct);
    }
}
