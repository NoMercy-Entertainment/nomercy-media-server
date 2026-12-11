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

namespace NoMercy.Realtime.Transfer;

/// <summary>Every registered transfer handler, one per session kind. A handler without a kind or a second one of a kind is refused at start.</summary>
public sealed class TransferHandlers
{
    private readonly Dictionary<string, ITransferHandler> _byKind = [];

    public TransferHandlers(IEnumerable<ITransferHandler> handlers)
    {
        foreach (ITransferHandler handler in handlers)
        {
            if (string.IsNullOrWhiteSpace(handler.Kind))
                throw new InvalidOperationException(
                    $"{handler.GetType().Name} has no session kind."
                );
            if (!_byKind.TryAdd(handler.Kind, handler))
                throw new InvalidOperationException(
                    $"Two transfer handlers for the session kind '{handler.Kind}'."
                );
        }
    }

    public IReadOnlyCollection<ITransferHandler> All => _byKind.Values;
}
