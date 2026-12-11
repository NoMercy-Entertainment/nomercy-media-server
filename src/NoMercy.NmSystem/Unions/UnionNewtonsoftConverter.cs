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
using Newtonsoft.Json;

namespace NoMercy.NmSystem.Unions;

/// <summary>
/// The net under rule NMS110: a union that reaches Newtonsoft is written as its plain value, never
/// wrapped, and is never read. The rule keeps unions off the wire; this catches the one that slips by.
/// </summary>
public sealed class UnionNewtonsoftConverter : JsonConverter
{
    public override bool CanConvert(Type objectType) => typeof(IUnion).IsAssignableFrom(objectType);

    public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) =>
        serializer.Serialize(writer, (value as IUnion)?.Value);

    public override object ReadJson(
        JsonReader reader,
        Type objectType,
        object? existingValue,
        JsonSerializer serializer
    ) => throw new JsonSerializationException(UnionJson.NoRead(objectType));
}
