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
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Users;

namespace NoMercy.Setup.Auth;

public class UserProvisioningService : IUserProvisioningService
{
    private readonly IDbContextFactory<MediaContext> _mediaContextFactory;

    public UserProvisioningService(IDbContextFactory<MediaContext> mediaContextFactory)
    {
        _mediaContextFactory = mediaContextFactory;
    }

    public async Task ProvisionOwner(User user)
    {
        await using MediaContext mediaContext = await _mediaContextFactory.CreateDbContextAsync();
        await mediaContext
            .Users.Upsert(user)
            .On(x => x.Id)
            .WhenMatched(
                (oldUser, newUser) =>
                    new()
                    {
                        Id = newUser.Id,
                        Name = newUser.Name,
                        Email = newUser.Email,
                        Owner = newUser.Owner,
                        Allowed = newUser.Allowed,
                        AudioTranscoding = newUser.AudioTranscoding,
                        NoTranscoding = newUser.NoTranscoding,
                        VideoTranscoding = newUser.VideoTranscoding,
                        Manage = newUser.Manage,
                    }
            )
            .RunAsync();

        UserCache.Current.AddUser(user);
    }

    public async Task<List<Guid>> GetOwnerIds()
    {
        await using MediaContext mediaContext = await _mediaContextFactory.CreateDbContextAsync();
        return await mediaContext
            .Users.AsNoTracking()
            .Where(user => user.Owner)
            .Select(user => user.Id)
            .ToListAsync();
    }

    public async Task MakeSoleOwner(Guid userId, string? name, string? email)
    {
        await using MediaContext mediaContext = await _mediaContextFactory.CreateDbContextAsync();
        await using IDbContextTransaction transaction =
            await mediaContext.Database.BeginTransactionAsync();

        await mediaContext
            .Users.Where(user => user.Id != userId && (user.Owner || user.Manage))
            .ExecuteUpdateAsync(set =>
                set.SetProperty(user => user.Owner, false).SetProperty(user => user.Manage, false)
            );

        User? existing = await mediaContext.Users.FirstOrDefaultAsync(user => user.Id == userId);
        if (existing is null)
        {
            mediaContext.Users.Add(
                new()
                {
                    Id = userId,
                    Name = string.IsNullOrWhiteSpace(name) switch
                    {
                        true => userId.ToString(),
                        false => name,
                    },
                    // Email is unique; the id keeps a missing claim from colliding.
                    Email = string.IsNullOrWhiteSpace(email) switch
                    {
                        true => userId.ToString(),
                        false => email,
                    },
                    Owner = true,
                    Allowed = true,
                    Manage = true,
                    AudioTranscoding = true,
                    NoTranscoding = true,
                    VideoTranscoding = true,
                    CreatedAt = DateTime.UtcNow,
                }
            );
        }
        else
        {
            existing.Owner = true;
            existing.Allowed = true;
            existing.Manage = true;
        }

        await mediaContext.SaveChangesAsync();
        await transaction.CommitAsync();

        await UserCache.Current.RefreshUsersAsync(mediaContext);
    }
}
