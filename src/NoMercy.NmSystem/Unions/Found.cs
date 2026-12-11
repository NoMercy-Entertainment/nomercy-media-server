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

namespace NoMercy.NmSystem.Unions;

/// <summary>Nothing with that id, or nothing the caller may see: from outside the two are the same.</summary>
public sealed record NotFound;

/// <summary>The caller may not do this. Reason is a fixed word for the log and the problem title.</summary>
public sealed record Refused(string Reason);

/// <summary>The answer of a read or a command on one thing: the thing, not found, or refused.
/// An inside type: map it to a status or a problem at the edge, never send it.</summary>
public union Found<T>(T, NotFound, Refused);
