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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Viewers;

/// <summary>
/// A media database seen by one user: a library, title, album, collection, season, episode, special,
/// cast, crew, like, watch list or stored relation of a library the user has no access to does not exist here.
/// A new context sees nothing.
/// </summary>
public sealed class ViewerMediaContext : MediaContext
{
    public ViewerMediaContext(DbContextOptions<ViewerMediaContext> options)
        : base(options) { }

    // An instance member, so EF parameterizes it per query like ShowAdultContent.
    public Guid ViewerId { get; set; } = Guid.Empty;

    protected override void OnConfiguring(DbContextOptionsBuilder options)
    {
        base.OnConfiguring(options);
        options.ConfigureWarnings(warnings =>
            warnings.Ignore(
                CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning
            )
        );
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        Gate<Movie>(modelBuilder, movie => movie.Library);
        Gate<Tv>(modelBuilder, tv => tv.Library);
        Gate<Collection>(modelBuilder, collection => collection.Library);
        Gate<Album>(modelBuilder, album => album.Library);
        Gate<Season>(modelBuilder, season => season.Tv.Library);
        Gate<Episode>(modelBuilder, episode => episode.Tv.Library);
        Gate<MovieUser>(modelBuilder, row => row.Movie.Library);
        Gate<TvUser>(modelBuilder, row => row.Tv.Library);
        GateEither<Cast>(
            modelBuilder,
            row => row.Movie!.Library,
            row => row.Tv!.Library,
            row => row.Episode!.Tv.Library
        );
        GateEither<Crew>(
            modelBuilder,
            row => row.Movie!.Library,
            row => row.Tv!.Library,
            row => row.Episode!.Tv.Library
        );
        GateEither<Recommendation>(
            modelBuilder,
            row => row.MovieFrom!.Library,
            row => row.TvFrom!.Library
        );
        GateEither<Similar>(
            modelBuilder,
            row => row.MovieFrom!.Library,
            row => row.TvFrom!.Library
        );
        Gate<Library>(modelBuilder, library => library);
        GateSpecials(modelBuilder);
        GateWatchList(modelBuilder);
    }

    // A special has no library of its own: the gate of the special itself decides who sees it.
    private void GateWatchList(ModelBuilder modelBuilder) =>
        modelBuilder
            .Entity<WatchListItem>()
            .HasQueryFilter(row =>
                row.SpecialId != null
                || row.Movie!.Library.LibraryUsers.Any(user => user.UserId == ViewerId)
                || row.Tv!.Library.LibraryUsers.Any(user => user.UserId == ViewerId)
                || row.Collection!.Library.LibraryUsers.Any(user => user.UserId == ViewerId)
            );

    // An empty special stays a page, as today; one with items needs an item the viewer may see.
    private void GateSpecials(ModelBuilder modelBuilder) =>
        modelBuilder
            .Entity<Special>()
            .HasQueryFilter(special =>
                !special.Items.Any()
                || special.Items.Any(item =>
                    item.Movie!.Library.LibraryUsers.Any(user => user.UserId == ViewerId)
                    || item.Episode!.Tv.Library.LibraryUsers.Any(user => user.UserId == ViewerId)
                )
            );

    private void Gate<T>(ModelBuilder modelBuilder, Expression<Func<T, Library>> library)
        where T : class => GateEither(modelBuilder, library);

    // The row stays when the viewer has a seat in the library of any of its titles.
    private void GateEither<T>(
        ModelBuilder modelBuilder,
        params Expression<Func<T, Library>>[] libraries
    )
        where T : class
    {
        EntityTypeBuilder<T> entity = modelBuilder.Entity<T>();
        LambdaExpression? adult = entity
            .Metadata.GetDeclaredQueryFilters()
            .FirstOrDefault()
            ?.Expression;
        ParameterExpression row = adult?.Parameters[0] ?? Expression.Parameter(typeof(T), "row");
        Expression viewer = Expression.Property(Expression.Constant(this), nameof(ViewerId));
        Expression open = libraries
            .Select(library => ViewerFilter.HasSeat(library, row, viewer))
            .Aggregate(Expression.OrElse);

        entity.HasQueryFilter(
            Expression.Lambda<Func<T, bool>>(
                adult switch
                {
                    null => open,
                    _ => Expression.AndAlso(adult.Body, open),
                },
                row
            )
        );
    }
}
