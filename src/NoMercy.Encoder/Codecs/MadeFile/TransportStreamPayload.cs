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

namespace NoMercy.Encoder.Codecs.MadeFile;

/// <summary>Takes the first elementary stream out of an MPEG-TS piece.</summary>
internal static class TransportStreamPayload
{
    private const int PacketLength = 188;
    private const byte SyncByte = 0x47;
    private const int PesHeaderFields = 9;

    public static ElementaryStream? FirstStream(ReadOnlySpan<byte> piece)
    {
        byte[] programTable = Payload(piece, 0, isPes: false);
        if (programTable.Length < 13)
            return null;

        int mapPid = ((programTable[11] & 0x1F) << 8) | programTable[12];
        byte[] map = Payload(piece, mapPid, isPes: false);
        if (map.Length < 13)
            return null;

        int first = 13 + (((map[11] & 0x0F) << 8) | map[12]);
        if (map.Length < first + 5)
            return null;

        int pid = ((map[first + 1] & 0x1F) << 8) | map[first + 2];
        int descriptorLength = ((map[first + 3] & 0x0F) << 8) | map[first + 4];
        byte[] descriptors = [.. map.Skip(first + 5).Take(descriptorLength)];

        return new(map[first], descriptors, Payload(piece, pid, isPes: true));
    }

    // A table starts with its pointer byte, which stays in, so the offsets above count from it.
    private static byte[] Payload(ReadOnlySpan<byte> piece, int pid, bool isPes)
    {
        List<byte> payload = [];
        for (int start = 0; start + PacketLength <= piece.Length; start += PacketLength)
        {
            ReadOnlySpan<byte> packet = piece.Slice(start, PacketLength);
            if (packet[0] != SyncByte || (((packet[1] & 0x1F) << 8) | packet[2]) != pid)
                continue;

            bool startsUnit = (packet[1] & 0x40) != 0;
            ReadOnlySpan<byte> body = Body(packet);
            if (isPes && startsUnit && body.Length >= PesHeaderFields)
                body = body[Math.Min(body.Length, PesHeaderFields + body[8])..];

            payload.AddRange(body);
            if (!isPes && payload.Count > 0)
                break;
        }

        return [.. payload];
    }

    private static ReadOnlySpan<byte> Body(ReadOnlySpan<byte> packet)
    {
        bool hasAdaptation = (packet[3] & 0x20) != 0;
        bool hasPayload = (packet[3] & 0x10) != 0;
        int offset = hasAdaptation ? 5 + packet[4] : 4;

        return hasPayload && offset < packet.Length ? packet[offset..] : default;
    }
}
