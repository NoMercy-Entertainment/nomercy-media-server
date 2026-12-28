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

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// An mp4 with an empty box of 600 MB before its index, as a film has its pictures there. The
/// empty part takes no disk space, and every byte that is read is counted.
/// </summary>
public sealed class LargeRemoteFile
{
    private const int BoxHeaderBytes = 8;
    private const uint EmptyBoxBytes = 600 * 1024 * 1024;

    private readonly byte[] _head;
    private readonly byte[] _tail;
    private long _bytesRead;

    public LargeRemoteFile(byte[] mp4)
    {
        int index = FindBox(mp4, "moov");
        byte[] emptyBoxHeader = new byte[BoxHeaderBytes];
        BinaryPrimitives.WriteUInt32BigEndian(emptyBoxHeader, EmptyBoxBytes);
        Encoding.ASCII.GetBytes("free", emptyBoxHeader.AsSpan(4));
        _head = [.. mp4[..index], .. emptyBoxHeader];
        _tail = mp4[index..];
    }

    public long Length => _head.Length + (EmptyBoxBytes - BoxHeaderBytes) + _tail.Length;

    public long BytesRead => Interlocked.Read(ref _bytesRead);

    public Stream OpenRead() => new Reader(this);

    private static int FindBox(byte[] mp4, string name)
    {
        int position = 0;
        while (Encoding.ASCII.GetString(mp4, position + 4, 4) != name)
            position += (int)BinaryPrimitives.ReadUInt32BigEndian(mp4.AsSpan(position));
        return position;
    }

    private int Read(long position, Span<byte> buffer)
    {
        int count = (int)Math.Min(buffer.Length, Length - position);
        long tailStart = Length - _tail.Length;
        for (int i = 0; i < count; i++)
        {
            long offset = position + i;
            buffer[i] =
                offset < _head.Length ? _head[offset]
                : offset < tailStart ? (byte)0
                : _tail[offset - tailStart];
        }
        Interlocked.Add(ref _bytesRead, count);
        return count;
    }

    private sealed class Reader(LargeRemoteFile file) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => file.Length;

        public override long Position { get; set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = file.Read(Position, buffer.AsSpan(offset, count));
            Position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                _ => Length + offset,
            };

        public override void Flush() { }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
