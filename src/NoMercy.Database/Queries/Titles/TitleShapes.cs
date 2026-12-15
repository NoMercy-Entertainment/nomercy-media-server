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
using System.Reflection;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Titles;

internal static class TitleShapes
{
    /// <summary>A card shape that also carries the title's library and when it was added.</summary>
    public static Expression<Func<TitleSource, TitleCardRow>> Placed(
        this Expression<Func<TitleSource, TitleCardRow>> card
    )
    {
        MemberInitExpression shape = (MemberInitExpression)card.Body;
        ParameterExpression title = card.Parameters[0];

        return Expression.Lambda<Func<TitleSource, TitleCardRow>>(
            shape.Update(
                shape.NewExpression,
                [
                    .. shape.Bindings,
                    Bind(nameof(TitleCardRow.LibraryId), title, nameof(TitleSource.LibraryId)),
                    Bind(nameof(TitleCardRow.Added), title, nameof(TitleSource.CreatedAt)),
                ]
            ),
            title
        );
    }

    /// <summary>The card shape with the title and overview as stored, with no translation looked up.</summary>
    public static Expression<Func<TitleSource, TitleCardRow>> Untranslated(
        this Expression<Func<TitleSource, TitleCardRow>> card
    )
    {
        MemberInitExpression shape = (MemberInitExpression)card.Body;
        ParameterExpression title = card.Parameters[0];
        List<MemberBinding> bindings =
        [
            .. shape.Bindings.Select(binding =>
                binding.Member.Name switch
                {
                    nameof(TitleCardRow.Title) => Bind(
                        nameof(TitleCardRow.Title),
                        title,
                        nameof(TitleSource.Title)
                    ),
                    nameof(TitleCardRow.Overview) => Bind(
                        nameof(TitleCardRow.Overview),
                        title,
                        nameof(TitleSource.Overview)
                    ),
                    _ => binding,
                }
            ),
        ];

        return Expression.Lambda<Func<TitleSource, TitleCardRow>>(
            shape.Update(shape.NewExpression, bindings),
            title
        );
    }

    /// <summary>The card shape with its title read by <paramref name="title"/>, in the same binding place.</summary>
    public static Expression<Func<TitleSource, TitleCardRow>> WithTitle(
        this Expression<Func<TitleSource, TitleCardRow>> card,
        Expression<Func<TitleSource, string>> title
    )
    {
        if (card.Body is not MemberInitExpression shape)
        {
            throw new ArgumentException("A card shape is one member init.", nameof(card));
        }

        ParameterExpression source = card.Parameters[0];
        Expression ownTitle = new ParameterSwap(title.Parameters[0], source).Visit(title.Body);
        List<MemberBinding> bindings =
        [
            .. shape.Bindings.Select(binding =>
                binding.Member.Name switch
                {
                    nameof(TitleCardRow.Title) => Expression.Bind(binding.Member, ownTitle),
                    _ => binding,
                }
            ),
        ];

        return Expression.Lambda<Func<TitleSource, TitleCardRow>>(
            shape.Update(shape.NewExpression, bindings),
            source
        );
    }

    /// <summary>A card shape of a play record that also carries when it was last played.</summary>
    public static Expression<Func<UserData, TitleCardRow>> Played(
        this Expression<Func<UserData, TitleCardRow>> card
    )
    {
        MemberInitExpression shape = (MemberInitExpression)card.Body;
        ParameterExpression play = card.Parameters[0];
        MemberAssignment lastPlayed = Expression.Bind(
            typeof(TitleCardRow).GetProperty(nameof(TitleCardRow.LastPlayed))!,
            Expression.Property(play, nameof(UserData.LastPlayedDate))
        );

        return Expression.Lambda<Func<UserData, TitleCardRow>>(
            shape.Update(shape.NewExpression, [.. shape.Bindings, lastPlayed]),
            play
        );
    }

    private static MemberAssignment Bind(string row, ParameterExpression title, string source)
    {
        PropertyInfo target = typeof(TitleCardRow).GetProperty(row)!;
        return Expression.Bind(
            target,
            Expression.Convert(Expression.Property(title, source), target.PropertyType)
        );
    }
}
