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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Queries.Settings;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.SystemCalls;
using Serilog.Events;
using ConfigurationModel = NoMercy.Database.Models.Common.Configuration;

namespace NoMercy.Service.Seeds;

public static class ConfigSeed
{
    public static async Task Init(this AppDbContext dbContext)
    {
        Logger.Setup("Adding Configurations", LogEventLevel.Verbose);
        ConfigurationModel[] configs =
        [
            new()
            {
                Key = "internalPort",
                Value = RuntimeServerSettings.Current.InternalServerPort.ToString(),
            },
            new()
            {
                Key = "externalPort",
                Value = RuntimeServerSettings.Current.ExternalServerPort.ToString(),
            },
        ];

        try
        {
            await SeedSettings.StoreAsync(dbContext, configs);
        }
        catch (Exception e)
        {
            Logger.Setup(e.Message, LogEventLevel.Fatal);
        }
    }
}
