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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace NoMercy.Database.Models.People;

[PrimaryKey(nameof(Id))]
[Index(nameof(CreditId), [nameof(MovieId), nameof(RoleId)], IsUnique = true)]
[Index(nameof(CreditId), [nameof(TvId), nameof(RoleId)], IsUnique = true)]
[Index(nameof(CreditId), [nameof(SeasonId), nameof(RoleId)], IsUnique = true)]
[Index(nameof(CreditId), [nameof(EpisodeId), nameof(RoleId)], IsUnique = true)]
[Index(nameof(RoleId), IsUnique = false)]
[Index(nameof(PersonId))]
// The single-column owner-FK indexes (MovieId, TvId, SeasonId, EpisodeId) are declared
// in MediaContext.ConfigureCreditForeignKeyIndexes as partial indexes (WHERE col IS NOT
// NULL). Each cast credit belongs to exactly one owner, so every FK column is NULL on
// almost every row; a plain index over it is non-selective and the planner full-scans.
public class Cast
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    [JsonProperty("id")]
    public int Id { get; set; }

    [JsonProperty("credit_id")]
    public string? CreditId { get; set; }

    [JsonProperty("person_id")]
    public int PersonId { get; set; }
    public Person Person { get; set; } = null!;

    [JsonProperty("movie_id")]
    public int? MovieId { get; set; }
    public Movie? Movie { get; set; }

    [JsonProperty("tv_id")]
    public int? TvId { get; set; }
    public Tv? Tv { get; set; }

    [JsonProperty("season_id")]
    public int? SeasonId { get; set; }
    public Season? Season { get; set; }

    [JsonProperty("episode_id")]
    public int? EpisodeId { get; set; }
    public Episode? Episode { get; set; }

    [JsonProperty("role_id")]
    public int? RoleId { get; set; }
    public Role Role { get; set; } = null!;
}
