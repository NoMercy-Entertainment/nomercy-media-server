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

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Plugins;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Api;

/// <summary>
/// A plugin whose controllers MVC already serves must not be told to restart
/// for its routes. The registrar is the one that knows, so these drive it
/// rather than telling the advisor by hand.
/// </summary>
public class PluginRestartThroughRegistrarTests
{
    private static readonly Ulid PluginId = Ulid.Parse(SwappablePlugin.IdText);

    private readonly PluginRestartAdvisor _advisor = new();
    private readonly PluginApplicationPartRegistrar _registrar;

    public PluginRestartThroughRegistrarTests()
    {
        _registrar = new(
            new ApplicationPartManager(),
            new(),
            NullLogger<PluginApplicationPartRegistrar>.Instance,
            _advisor
        );
    }

    private static PluginInfo Info() =>
        new()
        {
            Id = PluginId,
            Name = "Swappable",
            Description = "Declares REST.",
            Version = new(1, 0),
            Status = PluginStatus.Active,
            Capabilities = new() { Rest = true },
        };

    private static IPluginManager ManagerServing(IPlugin instance)
    {
        Mock<IPluginManager> manager = new();
        manager.Setup(m => m.GetPluginInstance(PluginId)).Returns(instance);
        manager.Setup(m => m.GetInstalledPlugins()).Returns([Info()]);

        return manager.Object;
    }

    private PluginRestartReason ReasonsForEnable() =>
        _advisor.Evaluate(Info(), PluginOperation.Enable).Reasons;

    [Fact]
    public void ARestPluginAttachedAfterBoot_NeedsNoRestartForItsRoutes()
    {
        ReasonsForEnable().Should().HaveFlag(PluginRestartReason.OwnsRoutes);

        _registrar.Attach(Info(), ManagerServing(new SwappablePlugin())).Should().BeTrue();

        ReasonsForEnable().Should().NotHaveFlag(PluginRestartReason.OwnsRoutes);
    }

    [Fact]
    public void ARestPluginWithNoControllers_NeedsNoRestartForItsRoutes()
    {
        IPlugin withoutControllers = Mock.Of<IPlugin>();

        _registrar.Attach(Info(), ManagerServing(withoutControllers)).Should().BeFalse();

        ReasonsForEnable().Should().NotHaveFlag(PluginRestartReason.OwnsRoutes);
    }

    [Fact]
    public void AfterDetach_TheReasonIsBackUntilTheNextAttach()
    {
        IPluginManager manager = ManagerServing(new SwappablePlugin());
        _registrar.Attach(Info(), manager);

        _registrar.Detach(PluginId);

        ReasonsForEnable().Should().HaveFlag(PluginRestartReason.OwnsRoutes);

        _registrar.Attach(Info(), manager);

        ReasonsForEnable().Should().NotHaveFlag(PluginRestartReason.OwnsRoutes);
    }

    [Fact]
    public void APluginThatIsNotLoaded_IsNotSettled()
    {
        Mock<IPluginManager> manager = new();

        _registrar.Attach(Info(), manager.Object).Should().BeFalse();

        ReasonsForEnable().Should().HaveFlag(PluginRestartReason.OwnsRoutes);
    }
}
