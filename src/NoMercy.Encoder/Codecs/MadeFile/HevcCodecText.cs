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
using System.Text;

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>The RFC 6381 text of an HEVC stream, from its general profile, tier and level bytes.</summary>
internal static class HevcCodecText
{
    // profile_space/tier/profile_idc, compatibility flags (4), constraint flags (6), level_idc.
    public const int ProfileTierLevelLength = 12;

    private const int ConstraintOffset = 5;
    private const int LevelOffset = 11;

    public static string? Format(string sampleFormat, ReadOnlySpan<byte> profileTierLevel)
    {
        if (profileTierLevel.Length < ProfileTierLevelLength)
            return null;

        int space = profileTierLevel[0] >> 6;
        string profileSpace = space == 0 ? string.Empty : ((char)('A' + space - 1)).ToString();
        string tier = (profileTierLevel[0] & 0x20) == 0 ? "L" : "H";
        uint compatibility = BinaryPrimitives.ReadUInt32BigEndian(profileTierLevel[1..]);

        StringBuilder text = new(sampleFormat);
        text.Append($".{profileSpace}{profileTierLevel[0] & 0x1F}");
        text.Append($".{ReverseBits(compatibility):X}");
        text.Append($".{tier}{profileTierLevel[LevelOffset]}");

        ReadOnlySpan<byte> constraints = profileTierLevel[ConstraintOffset..LevelOffset]
            .TrimEnd((byte)0);
        foreach (byte constraint in constraints)
            text.Append($".{constraint:X2}");

        return text.ToString();
    }

    private static uint ReverseBits(uint value)
    {
        uint reversed = 0;
        for (int i = 0; i < 32; i++)
            reversed |= ((value >> i) & 1) << (31 - i);

        return reversed;
    }
}
