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

using System.Reflection;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Pages.Frame;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Frame;

[Trait("Category", "Unit")]
public sealed class PageSlotScreenTests
{
    // Cast follows the TV until cast returns to the plan.
    private static readonly Screen[] Checked =
    [
        Screen.Phone,
        Screen.Tablet,
        Screen.Desktop,
        Screen.Tv,
    ];

    [Fact]
    public void Every_page_slot_sends_its_component_only_to_a_screen_the_component_has_a_case_for()
    {
        List<string> wrong =
        [
            .. Slots()
                .SelectMany(slot =>
                    Checked
                        .Where(screen =>
                            ShownOn(slot, screen) && !KitScreens.Has(ComponentOf(slot), screen)
                        )
                        .Select(screen =>
                            $"{slot.DeclaringType!.Name}.{slot.Name} sends {ComponentOf(slot)} to {screen}"
                        )
                )
                .Order(StringComparer.Ordinal),
        ];

        wrong.Should().BeEmpty();
    }

    [Fact]
    public void The_check_reads_real_page_slots()
    {
        Slots().Select(ComponentOf).Should().Contain(["NMHero", "NMActivityItem", "NMJobItem"]);
    }

    private static IEnumerable<MethodInfo> Slots() =>
        new[] { typeof(WatchPageController).Assembly, typeof(AppFrame).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.GetCustomAttribute<PageAttribute>() is not null)
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => method.GetCustomAttribute<SlotAttribute>() is not null);

    private static bool ShownOn(MethodInfo slot, Screen screen)
    {
        List<Screen> screens =
        [
            .. slot.GetCustomAttributes<ShowForAttribute>().SelectMany(show => show.Screens),
        ];

        return screens.Count == 0 || screens.Contains(screen);
    }

    // Task<IEnumerable<NMCard>> and Task<NMHero?> both name their component.
    private static string ComponentOf(MethodInfo slot)
    {
        Type type = slot.ReturnType;
        while (type.IsGenericType)
            type = type.GetGenericArguments()[0];

        return type.Name;
    }
}
