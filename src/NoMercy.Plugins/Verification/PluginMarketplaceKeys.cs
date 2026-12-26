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

using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace NoMercy.PluginSdk.Verification;

/// <summary>
/// Shipped keys, then new kids from <c>keys.json</c> that a trusted key endorsed,
/// then the owner's <c>Plugins:TrustedKeys</c>. A held kid keeps its value; a revoked kid is dropped.
/// </summary>
public sealed class PluginMarketplaceKeys : IPluginTrustedKeys
{
    /// <summary>The first line of what an endorsement signs; see <see cref="EndorsedContent"/>.</summary>
    public const string EndorsementTag = "nomercy-marketplace-key-v1";

    /// <summary>Public halves as published on 2026-09-26. Public keys, not secrets.</summary>
    public static IReadOnlyDictionary<string, string> Shipped { get; } =
        new Dictionary<string, string>
        {
            ["mk_2026_09c"] = "UbpdyF8xAjmWCWF0YWEOhfXO6OIUBcr39VsNw8jMiKQ=",
            ["mk_2026_09b"] = "XY/C4NlknNsxIjkhXMKtv3amk6kqlrGYe/kTc0uU/ro=",
            ["mk_2026_09"] = "8llIlaK+E9+/rLiK246qcOWckL0m0Rs+F65SbPIaDu4=",
        };

    private readonly IReadOnlyDictionary<string, string> _configured;
    private readonly ILogger<PluginMarketplaceKeys> _logger;
    private readonly Dictionary<string, string> _accepted = new();
    private readonly HashSet<string> _revoked = [];
    private readonly HashSet<string> _reported = [];
    private readonly Lock _gate = new();
    private IReadOnlyDictionary<string, string> _current;

    public PluginMarketplaceKeys(
        IReadOnlyDictionary<string, string> configured,
        ILogger<PluginMarketplaceKeys> logger
    )
    {
        _configured = configured;
        _logger = logger;
        _current = Merge();
    }

    public string? Find(string keyId) =>
        _current.TryGetValue(keyId, out string? key) switch
        {
            true => key,
            false => null,
        };

    public bool Any => _current.Count > 0;

    /// <summary>A key the owner configured stays theirs, whatever the network says about its id.</summary>
    public bool IsRevoked(string keyId)
    {
        lock (_gate)
            return _revoked.Contains(keyId) && !_configured.ContainsKey(keyId);
    }

    /// <summary>The UTF-8 text a trusted key signs to endorse a new kid, one field per line.</summary>
    public static string EndorsedContent(string keyId, string publicKey) =>
        $"{EndorsementTag}\n{keyId}\nEd25519\n{publicKey}";

    /// <summary>Takes a published key set. False, and nothing changed, when the body is not one.</summary>
    public bool Apply(string body)
    {
        List<PublishedKey> published = [];
        HashSet<string> revoked = [];

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);

            if (
                document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("keys", out JsonElement keys)
                || keys.ValueKind != JsonValueKind.Array
            )
                return false;

            foreach (JsonElement key in keys.EnumerateArray())
            {
                if (
                    key.ValueKind != JsonValueKind.Object
                    || !key.TryGetProperty("kid", out JsonElement kid)
                    || kid.GetString() is not { Length: > 0 } keyId
                )
                    continue;

                if (
                    key.TryGetProperty("revoked", out JsonElement flag)
                    && flag.ValueKind == JsonValueKind.True
                )
                {
                    revoked.Add(keyId);
                    continue;
                }

                if (
                    key.TryGetProperty("public_key", out JsonElement publicKey)
                    && publicKey.GetString() is { Length: > 0 } value
                )
                    published.Add(
                        new(keyId, value, TextOf(key, "endorsed_by"), TextOf(key, "endorsement"))
                    );
            }
        }
        catch (JsonException)
        {
            return false;
        }

        lock (_gate)
        {
            _revoked.UnionWith(revoked);
            _current = Merge();

            foreach (PublishedKey key in published)
                Take(key);
        }

        return true;
    }

    /// <summary>The caller holds <see cref="_gate"/>.</summary>
    private void Take(PublishedKey key)
    {
        if (
            Shipped.TryGetValue(key.KeyId, out string? pinned)
            || _accepted.TryGetValue(key.KeyId, out pinned)
        )
        {
            if (pinned != key.PublicKey)
                Refuse(key.KeyId, "it would replace the value this server already holds for it");

            return;
        }

        if (_revoked.Contains(key.KeyId))
            return;

        if (!IsEndorsed(key))
        {
            Refuse(key.KeyId, "no key this server trusts endorsed it");
            return;
        }

        _accepted[key.KeyId] = key.PublicKey;
        _current = Merge();
    }

    private bool IsEndorsed(PublishedKey key) =>
        key.EndorsedBy is { Length: > 0 } endorsedBy
        && key.Endorsement is { Length: > 0 } endorsement
        && _current.TryGetValue(endorsedBy, out string? endorser)
        && PluginEd25519.Verify(
            Encoding.UTF8.GetBytes(EndorsedContent(key.KeyId, key.PublicKey)),
            endorsement,
            endorser
        );

    private void Refuse(string keyId, string reason)
    {
        if (!_reported.Add(keyId))
            return;

        _logger.LogWarning(
            "Plugin keys: the published key {KeyId} was ignored because {Reason}.",
            keyId,
            reason
        );
    }

    private static string? TextOf(JsonElement key, string property) =>
        (
            key.TryGetProperty(property, out JsonElement value)
            && value.ValueKind == JsonValueKind.String
        ) switch
        {
            true => value.GetString(),
            false => null,
        };

    private Dictionary<string, string> Merge()
    {
        Dictionary<string, string> merged = new(Shipped);

        foreach (KeyValuePair<string, string> key in _accepted)
            merged[key.Key] = key.Value;

        foreach (string keyId in _revoked)
            merged.Remove(keyId);

        // The owner's own keys last: an explicit choice on this server is not
        // something a network answer should overrule.
        foreach (KeyValuePair<string, string> key in _configured)
            merged[key.Key] = key.Value;

        return merged;
    }

    private sealed record PublishedKey(
        string KeyId,
        string PublicKey,
        string? EndorsedBy,
        string? Endorsement
    );
}
