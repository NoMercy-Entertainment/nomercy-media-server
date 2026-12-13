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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Shared;

/// <summary>The fixed values the card reads share: which image is a poster or a logo, and the language a card falls back to.</summary>
public static class ArtRules
{
    public const string PosterType = "poster";
    public const string LogoType = "logo";
    public const string FallbackLanguage = "en";

    /// <summary>A card logo: the best voted English logo; the id breaks a tie so the pick never changes.</summary>
    private static readonly Expression<Func<IEnumerable<Image>, string?>> CardLogo = images =>
        images
            .Where(image => image.Type == LogoType && image.Iso6391 == FallbackLanguage)
            .OrderByDescending(image => image.VoteAverage)
            .ThenBy(image => image.Id)
            .Select(image => image.FilePath)
            .FirstOrDefault();

    /// <summary>The card shape with its <see cref="CardFace.Logo"/> picked from <paramref name="images"/> by the one logo rule.</summary>
    public static Expression<Func<TSource, TRow>> WithCardLogo<TSource, TRow>(
        Expression<Func<TSource, TRow>> card,
        Expression<Func<TSource, IEnumerable<Image>>> images
    )
        where TRow : CardFace
    {
        MemberInitExpression shape = (MemberInitExpression)card.Body;
        ParameterExpression source = card.Parameters[0];
        Expression ownImages = new Swap(images.Parameters[0], source).Visit(images.Body);
        Expression logo = new Swap(CardLogo.Parameters[0], ownImages).Visit(CardLogo.Body);
        // The compiler binds an inherited property through its declaring type; a Concat matches
        // both sides by that member and by binding order, so the logo follows both.
        MemberAssignment binding = Expression.Bind(
            typeof(CardFace).GetProperty(nameof(CardFace.Logo))!,
            logo
        );

        int afterBackdrop =
            shape.Bindings.TakeWhile(b => b.Member.Name != nameof(CardFace.Backdrop)).Count() + 1;
        List<MemberBinding> bindings = [.. shape.Bindings];
        bindings.Insert(Math.Min(afterBackdrop, bindings.Count), binding);

        return Expression.Lambda<Func<TSource, TRow>>(
            shape.Update(shape.NewExpression, bindings),
            source
        );
    }

    private sealed class Swap(ParameterExpression from, Expression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node switch
            {
                _ when node == from => to,
                _ => node,
            };
    }
}
