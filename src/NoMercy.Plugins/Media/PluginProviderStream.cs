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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk.Media;

/// <summary>
/// A provider's answer, ended when a read waits too long. A paused viewer reads nothing.
/// </summary>
internal sealed class PluginProviderStream(
    Stream provider,
    TimeSpan silenceLimit,
    long? expectedBytes,
    Action<PluginFetchOutcome, long> ended
) : Stream
{
    private long _received;
    private int _hasEnded;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default
    )
    {
        using CancellationTokenSource silence = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        silence.CancelAfter(silenceLimit);

        int read;

        try
        {
            read = await provider.ReadAsync(buffer, silence.Token);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            End(PluginFetchOutcome.ViewerLeft);
            throw;
        }
        catch (Exception failure)
            when (failure is IOException or OperationCanceledException
                && silence.IsCancellationRequested
            )
        {
            End(PluginFetchOutcome.Silent);

            // A cancellation, because that is what makes the web server drop
            // the connection instead of closing a short answer as if complete.
            throw new OperationCanceledException(
                "The provider stopped sending.",
                new TimeoutException($"Nothing arrived for {silenceLimit}.", failure)
            );
        }
        catch (IOException)
        {
            End(PluginFetchOutcome.Broken);
            throw;
        }

        _received += read;

        if (read == 0 && buffer.Length > 0)
            End(PluginFetchOutcome.Whole);

        return read;
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    ) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            EndUnread();
            provider.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        EndUnread();
        await provider.DisposeAsync();
        await base.DisposeAsync();
    }

    // A viewer that has every byte may close without reading the end.
    private void EndUnread() =>
        End(
            (_received == expectedBytes) switch
            {
                true => PluginFetchOutcome.Whole,
                false => PluginFetchOutcome.ViewerLeft,
            }
        );

    private void End(PluginFetchOutcome outcome)
    {
        if (Interlocked.Exchange(ref _hasEnded, 1) == 0)
            ended(outcome, _received);
    }
}
