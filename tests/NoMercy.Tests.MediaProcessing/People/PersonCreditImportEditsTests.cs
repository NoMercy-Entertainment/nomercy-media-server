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
using NoMercy.Database;
using NoMercy.Database.Models.People;
using NoMercy.Database.Queries.People;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.MediaProcessing.People;

public sealed class PersonCreditImportEditsTests
{
    private const string Credit = "example-credit";
    private const int ShowId = 42;
    private const int OtherShowId = 43;

    [Fact]
    public async Task Cast_refresh_resolves_the_role_and_updates_the_show_credit()
    {
        using InMemoryMedia media = new(
            new Person { Id = 7, Name = "Example person" },
            new Person { Id = 8, Name = "Other person" }
        );
        await using MediaContext context = media.CreateDbContext();
        await PersonImportEdits.StoreRoles(
            context,
            [new() { CreditId = Credit, Character = "Example" }]
        );
        Cast row = new()
        {
            CreditId = Credit,
            TvId = ShowId,
            PersonId = 7,
        };
        Role role = PersonCreditImportEdits.FindRoles(context, [row]).Single();
        row.RoleId = role.Id;

        await PersonCreditImportEdits.StoreCastAsync(context, [row], CreditOwner.Show);
        row.PersonId = 8;
        await PersonCreditImportEdits.StoreCastAsync(context, [row], CreditOwner.Show);

        Cast stored = await context.Casts.SingleAsync();
        stored.PersonId.Should().Be(8);
        stored.RoleId.Should().Be(role.Id);
        context.Entry(role).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task Clearing_show_credits_leaves_other_titles_and_people_in_place()
    {
        Person person = new() { Id = 7, Name = "Example person" };
        using InMemoryMedia media = new(person);
        await using MediaContext context = media.CreateDbContext();
        await PersonImportEdits.StoreJobs(context, [new() { CreditId = Credit, Task = "Example" }]);
        Crew row = new()
        {
            CreditId = Credit,
            TvId = ShowId,
            PersonId = person.Id,
        };
        Job job = PersonCreditImportEdits.FindJobs(context, [row]).Single();
        row.JobId = job.Id;
        Crew other = new()
        {
            CreditId = Credit,
            TvId = OtherShowId,
            PersonId = person.Id,
            JobId = job.Id,
        };
        await PersonCreditImportEdits.StoreCrewAsync(context, [row, other], CreditOwner.Show);

        await PersonCreditImportEdits.RemoveShowCreditsAsync(context, ShowId);

        (await context.Crews.SingleAsync()).TvId.Should().Be(OtherShowId);
        PersonImportEdits.GetIds(context).Should().Equal(person.Id);
    }
}
