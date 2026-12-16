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

using System.Collections;
using System.Reflection;
using Moq;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>What a mocked service answers when no test taught it: a blank value of the type, never null.</summary>
internal sealed class BlankAnswers : DefaultValueProvider
{
    protected override object GetDefaultValue(Type type, Mock mock) => Blank(type, 0)!;

    private const int MaxDepth = 4;

    private static object? Blank(Type type, int depth)
    {
        if (type == typeof(string))
            return string.Empty;
        if (type.IsValueType)
            return Activator.CreateInstance(type);
        if (type == typeof(Task))
            return Task.CompletedTask;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            return TaskOf(type.GetGenericArguments()[0], depth);
        if (type.IsArray)
            return Array.CreateInstance(type.GetElementType()!, 0);
        if (depth >= MaxDepth)
            return null;

        return (type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type)) switch
        {
            true => CollectionOf(type),
            false => Instance(type, depth),
        };
    }

    private static object? TaskOf(Type result, int depth)
    {
        MethodInfo fromResult = typeof(Task)
            .GetMethod(nameof(Task.FromResult))!
            .MakeGenericMethod(result);

        return fromResult.Invoke(null, [Blank(result, depth + 1)]);
    }

    private static object? CollectionOf(Type type)
    {
        Type[] arguments = type.GetGenericArguments();
        Type[] candidates =
        [
            typeof(List<>).MakeGenericType(arguments[0]),
            .. DictionaryOf(arguments),
        ];

        return candidates
            .Where(type.IsAssignableFrom)
            .Select(Activator.CreateInstance)
            .FirstOrDefault();
    }

    private static Type[] DictionaryOf(Type[] arguments) =>
        arguments.Length switch
        {
            2 => [typeof(Dictionary<,>).MakeGenericType(arguments)],
            _ => [],
        };

    private static object? Instance(Type type, int depth)
    {
        if (type.IsInterface || type.IsAbstract)
            return Mocked(type);

        ConstructorInfo? constructor = type.GetConstructors()
            .OrderBy(candidate => candidate.GetParameters().Length)
            .FirstOrDefault();
        if (constructor is null)
            return null;

        return constructor.Invoke([
            .. constructor
                .GetParameters()
                .Select(parameter => Blank(parameter.ParameterType, depth + 1)),
        ]);
    }

    private static object Mocked(Type type)
    {
        Mock mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type))!;
        mock.DefaultValueProvider = new BlankAnswers();

        return mock.Object;
    }

    public static object Silent(Type type) => Mocked(type);
}
