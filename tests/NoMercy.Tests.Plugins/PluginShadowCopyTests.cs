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

using FluentAssertions;
using NoMercy.PluginSdk;
using Xunit;

namespace NoMercy.Tests.Plugins;

public class PluginShadowCopyTests : IDisposable
{
    private readonly string _pluginsRoot;

    public PluginShadowCopyTests()
    {
        _pluginsRoot = Path.Combine(
            Path.GetTempPath(),
            "nomercy-shadowcopy-" + Ulid.NewUlid().ToString()
        );
        Directory.CreateDirectory(_pluginsRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_pluginsRoot))
                Directory.Delete(_pluginsRoot, recursive: true);
        }
        catch (Exception) { }
    }

    [Fact]
    public async Task Create_AssemblyDirectlyInPluginsRoot_DoesNotCopyShadowFolderIntoItself()
    {
        string dll = Path.Combine(_pluginsRoot, "Plugin.dll");
        File.WriteAllText(dll, "x");

        string copied = await Task.Run(() => PluginShadowCopy.Create(_pluginsRoot, dll))
            .WaitAsync(TimeSpan.FromSeconds(10));

        File.Exists(copied).Should().BeTrue();
        string shadowRoot = Path.Combine(_pluginsRoot, PluginShadowCopy.Folder);
        string copyDir = Path.GetDirectoryName(copied)!;
        Directory
            .EnumerateDirectories(copyDir, PluginShadowCopy.Folder, SearchOption.AllDirectories)
            .Should()
            .BeEmpty();
        Directory.Exists(shadowRoot).Should().BeTrue();
    }

    [Fact]
    public void Create_AssemblyInPluginSubfolder_CopiesSubfolderContents()
    {
        string pluginDir = Path.Combine(_pluginsRoot, "MyPlugin");
        Directory.CreateDirectory(Path.Combine(pluginDir, "lib"));
        string dll = Path.Combine(pluginDir, "My.dll");
        File.WriteAllText(dll, "x");
        File.WriteAllText(Path.Combine(pluginDir, "lib", "dep.dll"), "y");

        string copied = PluginShadowCopy.Create(_pluginsRoot, dll);

        File.Exists(copied).Should().BeTrue();
        File.Exists(Path.Combine(Path.GetDirectoryName(copied)!, "lib", "dep.dll"))
            .Should()
            .BeTrue();
    }
}
