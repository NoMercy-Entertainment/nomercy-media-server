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

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NoMercy.NmSystem.Unions;

/// <summary>What both JSON guards say when a union is read.</summary>
public static class UnionJson
{
    public static string NoRead(Type union) =>
        $"A union is never read from JSON: read the wire type and map it. Type: {union.Name}";
}

/// <summary>The System.Text.Json twin of <see cref="UnionNewtonsoftConverter"/>: plain value out, no read.</summary>
public sealed class UnionJsonConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) =>
        typeof(IUnion).IsAssignableFrom(typeToConvert);

    public override JsonConverter CreateConverter(
        Type typeToConvert,
        JsonSerializerOptions options
    ) => (JsonConverter)Activator.CreateInstance(typeof(Guard<>).MakeGenericType(typeToConvert))!;

    private sealed class Guard<TUnion> : JsonConverter<TUnion>
        where TUnion : IUnion
    {
        public override TUnion Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options
        ) => throw new JsonException(UnionJson.NoRead(typeToConvert));

        public override void Write(
            Utf8JsonWriter writer,
            TUnion value,
            JsonSerializerOptions options
        ) =>
            JsonSerializer.Serialize(
                writer,
                value.Value,
                value.Value?.GetType() ?? typeof(object),
                options
            );
    }
}
