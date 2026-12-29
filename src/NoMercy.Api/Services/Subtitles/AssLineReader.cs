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

namespace NoMercy.Api.Services.Subtitles;

/// <summary>
/// The lines of a script with their byte offsets, read block by block. UTF-8 with or
/// without BOM, UTF-16 with BOM.
/// </summary>
public sealed class AssLineReader
{
    private const int BlockSize = 64 * 1024;

    private readonly Stream _stream;
    private readonly int _lineCap;
    private byte[] _buffer = new byte[BlockSize];
    private int _start;
    private int _end;
    private int _scanned;
    private long _offset;
    private bool _atEnd;

    private AssLineReader(Stream stream, int lineCap)
    {
        _stream = stream;
        _lineCap = lineCap;
    }

    public Encoding Encoding { get; private set; } = new UTF8Encoding(false);

    private int Unit => Encoding.CodePage is 1200 or 1201 ? 2 : 1;

    public static async Task<AssLineReader> OpenAsync(
        Stream stream,
        int lineCap,
        CancellationToken ct
    )
    {
        AssLineReader reader = new(stream, lineCap);
        reader._end = await stream.ReadAtLeastAsync(reader._buffer, 3, false, ct);
        reader.ReadByteOrderMark();
        return reader;
    }

    public async Task<AssLine?> ReadLineAsync(CancellationToken ct)
    {
        long lineStart = _offset;
        bool overCap = false;
        while (true)
        {
            int newline = FindNewline();
            if (newline >= 0)
                return Take(lineStart, newline - _start, Unit, overCap);

            if (_atEnd)
                return _end > _start || overCap ? Take(lineStart, _end - _start, 0, overCap) : null;

            if (_end - _start > _lineCap)
            {
                overCap = true;
                Skip(_scanned - _start);
            }

            await FillAsync(ct);
        }
    }

    private void ReadByteOrderMark()
    {
        ReadOnlySpan<byte> head = _buffer.AsSpan(0, _end);
        int length = 0;
        if (head.StartsWith(Encoding.UTF8.Preamble))
            length = Encoding.UTF8.Preamble.Length;
        else if (head.StartsWith(Encoding.Unicode.Preamble))
            (Encoding, length) = (Encoding.Unicode, 2);
        else if (head.StartsWith(Encoding.BigEndianUnicode.Preamble))
            (Encoding, length) = (Encoding.BigEndianUnicode, 2);

        Skip(length);
        _scanned = _start;
    }

    private int FindNewline()
    {
        if (Unit == 1)
        {
            int at = _buffer.AsSpan(_scanned, _end - _scanned).IndexOf((byte)'\n');
            _scanned = at < 0 ? _end : _scanned + at;
            return at < 0 ? -1 : _scanned;
        }

        int low = Encoding.CodePage == 1200 ? 0 : 1;
        for (; _scanned + 2 <= _end; _scanned += 2)
        {
            if (_buffer[_scanned + low] == '\n' && _buffer[_scanned + 1 - low] == 0)
                return _scanned;
        }

        return -1;
    }

    private AssLine Take(long lineStart, int length, int separator, bool overCap)
    {
        string? text =
            overCap || length > _lineCap
                ? null
                : Encoding.GetString(_buffer, _start, length).TrimEnd('\r');
        int bytes = (int)Math.Min(int.MaxValue, _offset + length - lineStart);
        Skip(length + separator);
        _scanned = _start;
        return new(lineStart, bytes, text);
    }

    private void Skip(int count)
    {
        _start += count;
        _offset += count;
    }

    private async Task FillAsync(CancellationToken ct)
    {
        Buffer.BlockCopy(_buffer, _start, _buffer, 0, _end - _start);
        _end -= _start;
        _scanned -= _start;
        _start = 0;
        if (_end == _buffer.Length)
            Array.Resize(ref _buffer, _buffer.Length * 2);

        int read = await _stream.ReadAsync(_buffer.AsMemory(_end), ct);
        _atEnd = read == 0;
        _end += read;
    }
}
