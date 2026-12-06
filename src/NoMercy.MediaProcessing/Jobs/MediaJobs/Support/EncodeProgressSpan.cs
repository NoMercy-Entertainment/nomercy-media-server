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

namespace NoMercy.MediaProcessing.Jobs.MediaJobs.Support;

/// <summary>
/// Where one bundle sits in the whole encode job, so its own 0-100 % maps onto
/// one job-wide value that never goes back. Bundles share the first
/// <see cref="FinalizeStart"/> percent equally; finalize takes the rest.
/// </summary>
public readonly record struct EncodeProgressSpan(int BundleIndex, int BundleCount)
{
    public const double FinalizeStart = 95;

    public double Overall(double bundlePercent)
    {
        int count = Math.Max(1, BundleCount);
        double clamped = Math.Clamp(bundlePercent, 0, 100);
        return (Math.Clamp(BundleIndex, 0, count - 1) + clamped / 100) / count * FinalizeStart;
    }

    public static double Finalize(double stepPercent) =>
        FinalizeStart + Math.Clamp(stepPercent, 0, 100) / 100 * (100 - FinalizeStart);
}
