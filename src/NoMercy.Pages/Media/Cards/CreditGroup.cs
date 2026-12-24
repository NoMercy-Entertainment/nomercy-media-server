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

using NoMercy.Database.Queries.People;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Cards;

/// <summary>One kind of work of a person, and which credits belong to it.</summary>
public sealed record CreditGroup(Text Title, Func<PersonCredit, bool> Holds)
{
    public const string ActingTitle = "person.acting";
    public const string ProductionTitle = "person.production";
    public const string WritingTitle = "person.writing";
    public const string DirectingTitle = "person.directing";
    public const string CrewTitle = "info.crew";
    public const string CreatorTitle = "person.creator";

    // A part of the job's name: "Produc" is in Producer and in Production Design.
    private const string ProductionJob = "Produc";
    private const string WritingJob = "Writ";
    private const string DirectingJob = "Direct";
    private const string CreatorJob = "Creator";

    /// <summary>Every group, in the order of the page.</summary>
    public static IReadOnlyList<CreditGroup> All() =>
        [
            Acting(),
            Production(),
            Writing(),
            Directing(),
            Crew(),
            Creator(),
        ];

    [Words(ActingTitle)]
    public static CreditGroup Acting() => new(ActingTitle, credit => credit.IsActing);

    [Words(ProductionTitle)]
    public static CreditGroup Production() => new(ProductionTitle, Job(ProductionJob));

    [Words(WritingTitle)]
    public static CreditGroup Writing() => new(WritingTitle, Job(WritingJob));

    [Words(DirectingTitle)]
    public static CreditGroup Directing() => new(DirectingTitle, Job(DirectingJob));

    [Words(CreatorTitle)]
    public static CreditGroup Creator() => new(CreatorTitle, Job(CreatorJob));

    /// <summary>The jobs that have no group of their own.</summary>
    [Words(CrewTitle)]
    public static CreditGroup Crew() =>
        new(CrewTitle, credit =>
            !credit.IsActing
            && !Array.Exists([ProductionJob, WritingJob, DirectingJob, CreatorJob], job =>
                Has(credit, job)
            )
        );

    private static Func<PersonCredit, bool> Job(string part) =>
        credit => !credit.IsActing && Has(credit, part);

    private static bool Has(PersonCredit credit, string part) =>
        credit.Role?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;
}
