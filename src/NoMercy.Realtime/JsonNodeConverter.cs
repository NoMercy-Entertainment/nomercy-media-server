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

using System.Text.Json.Nodes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NoMercy.Realtime;

/// <summary>Writes a System.Text.Json node as its own JSON; Newtonsoft would walk its parent links instead.</summary>
internal sealed class JsonNodeConverter : JsonConverter<JsonNode>
{
    public override bool CanRead => false;

    public override void WriteJson(JsonWriter writer, JsonNode? value, JsonSerializer serializer) =>
        JToken.Parse(value?.ToJsonString() ?? "null").WriteTo(writer);

    public override JsonNode? ReadJson(
        JsonReader reader,
        Type objectType,
        JsonNode? existingValue,
        bool hasExistingValue,
        JsonSerializer serializer
    ) => throw new NotSupportedException();
}
