// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

public static class TvImportProviderEdits
{
    public static async Task StoreNetworks(MediaContext context, IEnumerable<Network> networks)
    {
        await context
            .Networks.UpsertRange(networks)
            .On(n => n.Id)
            .WhenMatched(n =>
                new()
                {
                    Name = n.Name,
                    Logo = n.Logo,
                    OriginCountry = n.OriginCountry,
                    Description = n.Description,
                    Headquarters = n.Headquarters,
                    Homepage = n.Homepage,
                }
            )
            .RunAsync();
    }

    public static async Task StoreNetworkTvs(
        MediaContext context,
        IEnumerable<NetworkTv> networkTvs
    )
    {
        await context
            .NetworkTv.UpsertRange(networkTvs)
            .On(nt => new { nt.NetworkId, nt.TvId })
            .WhenMatched(nt => new() { NetworkId = nt.NetworkId, TvId = nt.TvId })
            .RunAsync();
    }

    public static Task StoreCompanyTvs(MediaContext context, List<CompanyTv> companyTvs)
    {
        return context
            .CompanyTv.UpsertRange(companyTvs.ToArray())
            .On(v => new { v.CompanyId, v.TvId })
            .WhenMatched(
                (stored, incoming) => new() { CompanyId = incoming.CompanyId, TvId = incoming.TvId }
            )
            .RunAsync();
    }
}
