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

namespace NoMercy.Database.Queries.Shared;

/// <summary>
/// Puts one expression where a lambda parameter stood. When that expression is a member init, a read of one
/// of its members becomes the expression that sets it, so the query never builds the object just to read it.
/// </summary>
internal sealed class ParameterSwap(ParameterExpression from, Expression to) : ExpressionVisitor
{
    /// <summary>The lambda <paramref name="second"/> after <paramref name="first"/>, as one lambda.</summary>
    public static Expression<Func<TIn, TOut>> Compose<TIn, TMid, TOut>(
        Expression<Func<TIn, TMid>> first,
        Expression<Func<TMid, TOut>> second
    ) =>
        Expression.Lambda<Func<TIn, TOut>>(
            new ParameterSwap(second.Parameters[0], first.Body).Visit(second.Body),
            first.Parameters
        );

    protected override Expression VisitParameter(ParameterExpression node) =>
        node switch
        {
            _ when node == from => to,
            _ => node,
        };

    protected override Expression VisitMember(MemberExpression node) =>
        SetOf(node) switch
        {
            MemberAssignment set => Visit(MatchType(set.Expression, node.Type)),
            _ => base.VisitMember(node),
        };

    private MemberAssignment? SetOf(MemberExpression node) =>
        (node.Expression == from, to) switch
        {
            (true, MemberInitExpression init) => init
                .Bindings.OfType<MemberAssignment>()
                .FirstOrDefault(binding => binding.Member.Name == node.Member.Name),
            _ => null,
        };

    private static Expression MatchType(Expression value, Type type) =>
        value.Type switch
        {
            Type own when type.IsAssignableFrom(own) => value,
            _ => Expression.Convert(value, type),
        };
}
