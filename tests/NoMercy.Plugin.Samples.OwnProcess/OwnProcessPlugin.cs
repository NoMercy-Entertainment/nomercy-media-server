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

namespace NoMercy.Plugin.Samples.OwnProcess;

/// <summary>
/// Writes down in its data folder that it started and stopped, so a test can
/// see from outside the process what really ran. A file with the right name in
/// that folder makes it hang or fail.
/// </summary>
public sealed class OwnProcessPlugin : IPlugin
{
    public const string StartedFile = "started.txt";
    public const string StoppedFile = "stopped.txt";
    public const string HangOnStartFile = "hang-on-start";
    public const string HangOnStopFile = "hang-on-stop";
    public const string FailOnStartFile = "fail-on-start";

    private string _dataFolder = string.Empty;

    public string Name => "OwnProcess";
    public string Description => "Writes down when it starts and stops";
    public Ulid Id => Ulid.Parse("01SAMPLE000000000000000006");
    public Version Version { get; } = new(0, 1, 0);

    public void Initialize(IPluginContext context)
    {
        _dataFolder = context.DataFolderPath;

        if (Asked(FailOnStartFile))
            throw new InvalidOperationException("OwnProcessPlugin: asked to fail");

        if (Asked(HangOnStartFile))
            Thread.Sleep(Timeout.Infinite);

        File.AppendAllLines(
            Path.Combine(_dataFolder, StartedFile),
            [Environment.ProcessId.ToString()]
        );
    }

    public void Dispose()
    {
        if (Asked(HangOnStopFile))
            Thread.Sleep(Timeout.Infinite);

        File.AppendAllLines(
            Path.Combine(_dataFolder, StoppedFile),
            [Environment.ProcessId.ToString()]
        );
    }

    private bool Asked(string file) => File.Exists(Path.Combine(_dataFolder, file));
}
