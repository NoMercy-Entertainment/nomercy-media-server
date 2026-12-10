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

namespace NoMercyQueue.Core.Progress;

/// <summary>The kind of a job on the wire: its type name in words, "VideoEncodeJob" is "video-encode". One rule for every job.</summary>
public static class JobKind
{
    private const string Suffix = "Job";

    public static string Of(string typeName)
    {
        string name = typeName;
        if (name.EndsWith(Suffix, StringComparison.Ordinal) && name.Length > Suffix.Length)
            name = name[..^Suffix.Length];

        StringBuilder words = new(name.Length + 4);
        for (int index = 0; index < name.Length; index++)
        {
            if (index > 0 && char.IsUpper(name[index]))
                words.Append('-');
            words.Append(char.ToLowerInvariant(name[index]));
        }

        return words.ToString();
    }
}
