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

using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace NoMercy.Database.Queries.Compiling;

/// <summary>
/// Compiles a hot slot once from the same bricks every page uses.
/// EF cannot read a brick call inside a compiled query, so each brick is inlined first.
/// </summary>
public static class CompiledBricks
{
    public static Func<MediaContext, T1, T2, T3, T4, IAsyncEnumerable<TResult>> Compile<
        T1,
        T2,
        T3,
        T4,
        TResult
    >(Expression<Func<MediaContext, T1, T2, T3, T4, IQueryable<TResult>>> query)
    {
        Expression<Func<MediaContext, T1, T2, T3, T4, IQueryable<TResult>>> inlined = Inline(query);

        // EF runs a compiled query only on the model it was compiled for; tests build more than one.
        ConcurrentDictionary<
            IModel,
            Func<MediaContext, T1, T2, T3, T4, IAsyncEnumerable<TResult>>
        > perModel = new();

        return (context, first, second, third, fourth) =>
            perModel.GetOrAdd(context.Model, _ => EF.CompileAsyncQuery(inlined))(
                context,
                first,
                second,
                third,
                fourth
            );
    }

    /// <summary>The query with every brick call replaced by the expression the brick builds.</summary>
    public static Expression<TLambda> Inline<TLambda>(Expression<TLambda> query) =>
        (Expression<TLambda>)new BrickInliner().Visit(query);

    private sealed class BrickInliner : ExpressionVisitor
    {
        private readonly Dictionary<object, ParameterExpression> _markers = [];

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            MethodCallExpression call = (MethodCallExpression)base.VisitMethodCall(node);
            if (!IsBrick(call.Method))
                return call;

            object?[] arguments =
            [
                Source(call.Arguments[0]),
                .. call.Arguments.Skip(1).Select(Value),
            ];
            IQueryable built = (IQueryable)call.Method.Invoke(null, arguments)!;

            return new MarkerSwap(_markers).Visit(built.Expression);
        }

        private static bool IsBrick(MethodInfo method) =>
            method.IsStatic
            && method.DeclaringType?.Assembly == typeof(MediaContext).Assembly
            && typeof(IQueryable).IsAssignableFrom(method.ReturnType)
            && method.GetParameters() is [{ } first, ..]
            && typeof(IQueryable).IsAssignableFrom(first.ParameterType);

        // A stand-in source: the brick adds its steps on top of the expression it is given.
        private static IQueryable Source(Expression source)
        {
            Type element = source
                .Type.GetInterfaces()
                .Append(source.Type)
                .First(type =>
                    type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IQueryable<>)
                )
                .GetGenericArguments()[0];

            return (IQueryable)
                Activator.CreateInstance(
                    typeof(EnumerableQuery<>).MakeGenericType(element),
                    source
                )!;
        }

        // A query parameter goes into the brick as a unique marker value, swapped back afterwards.
        private object? Value(Expression argument)
        {
            if (argument is not ParameterExpression parameter)
                return Expression.Lambda(argument).Compile().DynamicInvoke();

            object marker = Marker(parameter.Type);
            _markers[marker] = parameter;

            return marker;
        }

        private object Marker(Type type) =>
            type switch
            {
                _ when type == typeof(Guid) => Guid.NewGuid(),
                _ when type == typeof(Ulid) => Ulid.NewUlid(),
                _ when type == typeof(string) => $"\u0001brick-{Guid.NewGuid()}",
                _ when type == typeof(int) => int.MinValue + 1000 + _markers.Count,
                _ => throw new NotSupportedException(
                    $"A compiled brick cannot take a {type.Name} parameter."
                ),
            };
    }

    private sealed class MarkerSwap(Dictionary<object, ParameterExpression> markers)
        : ExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (
                node.Value is { } value
                && markers.TryGetValue(value, out ParameterExpression? parameter)
            )
                return parameter;

            return node;
        }

        // A brick captures its argument in a closure field; that field read becomes the parameter.
        protected override Expression VisitMember(MemberExpression node)
        {
            if (
                node.Expression is ConstantExpression { Value: { } closure }
                && ReadMember(node.Member, closure) is { } value
                && markers.TryGetValue(value, out ParameterExpression? parameter)
                && parameter.Type == node.Type
            )
                return parameter;

            return base.VisitMember(node);
        }

        private static object? ReadMember(MemberInfo member, object closure) =>
            member switch
            {
                FieldInfo field => field.GetValue(closure),
                PropertyInfo property => property.GetValue(closure),
                _ => null,
            };
    }
}
