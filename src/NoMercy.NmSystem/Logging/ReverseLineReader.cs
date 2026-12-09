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

namespace NoMercy.NmSystem.Logging;

/// <summary>Reads the lines of a UTF-8 file from the last to the first, one block at a time.</summary>
internal static class ReverseLineReader
{
    private const int BlockSize = 64 * 1024;
    private const byte NewLine = (byte)'\n';

    /// <summary>Each line is valid only until the next one is asked for.</summary>
    public static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken ct = default
    )
    {
        byte[] block = new byte[BlockSize];
        // Pieces of a line that started in an earlier block, last piece first.
        List<byte[]> tail = [];
        long position = stream.Length;

        while (position > 0)
        {
            int size = (int)Math.Min(BlockSize, position);
            position -= size;
            stream.Position = position;
            await stream.ReadExactlyAsync(block.AsMemory(0, size), ct);

            int end = size;
            int newLine;
            while ((newLine = block.AsSpan(0, end).LastIndexOf(NewLine)) >= 0)
            {
                yield return Join(block.AsMemory(newLine + 1, end - newLine - 1), tail);
                tail.Clear();
                end = newLine;
            }

            if (end > 0)
                tail.Add(block[..end]);
        }

        yield return Join(ReadOnlyMemory<byte>.Empty, tail);
    }

    private static ReadOnlyMemory<byte> Join(ReadOnlyMemory<byte> head, List<byte[]> tail)
    {
        if (tail.Count == 0)
            return head;

        byte[] line = new byte[head.Length + tail.Sum(piece => piece.Length)];
        head.CopyTo(line);
        int offset = head.Length;
        foreach (byte[] piece in Enumerable.Reverse(tail))
        {
            piece.CopyTo(line, offset);
            offset += piece.Length;
        }

        return line;
    }
}
