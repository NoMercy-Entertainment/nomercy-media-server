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

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Testing;

namespace NoMercy.Pages.Media;

/// <summary>
/// The random order of one user's cards. The client names it: the same name gives the same cards,
/// so a page that is drawn from a kept answer does not change when its fresh answer lands.
/// </summary>
public sealed class RowOrder(Guid userId, string? name)
{
    public const string Header = "NoMercy-Row-Order";

    /// <summary>False for a client that names no order, and under the test seed, which wins.</summary>
    public bool IsHeld => RandomSeed.Value is null && !string.IsNullOrEmpty(name);

    // Made once from the name, so a long name costs nothing per card.
    private readonly string _key = Convert.ToHexString(Hash($"{userId}/{name}"));

    /// <summary>What a random pick inside a query starts from; null leaves it to the database.</summary>
    public int? Seed =>
        IsHeld switch
        {
            true => BinaryPrimitives.ReadInt32BigEndian(Hash(_key)) & int.MaxValue,
            false => null,
        };

    /// <summary>
    /// <paramref name="cards"/> in the order of <paramref name="place"/>. Each card is ranked by its own id,
    /// so a card that comes or goes leaves the others where they are.
    /// </summary>
    public IEnumerable<T> Sort<T>(string place, IEnumerable<T> cards, Func<T, string> id) =>
        IsHeld switch
        {
            true => cards.OrderBy(card => Rank(place, id(card))),
            false => cards.Randomize(),
        };

    private ulong Rank(string place, string id) =>
        BinaryPrimitives.ReadUInt64BigEndian(Hash($"{_key}/{place}/{id}"));

    private static byte[] Hash(string text) => SHA256.HashData(Encoding.UTF8.GetBytes(text));
}
