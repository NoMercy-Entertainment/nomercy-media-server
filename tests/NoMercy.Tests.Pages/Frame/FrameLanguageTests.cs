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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Texts;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Frame;

public sealed class FrameLanguageTests
{
    [Fact]
    public async Task Frame_ReadsTheLanguageOfTheClientInfo_NeverItsOwnParseOfTheHeader()
    {
        LanguageProbe probe = new();

        await FrameOf(probe);

        probe.Language.Should().Be("nl");
    }

    [Fact]
    public async Task Frame_BringsTheTextsOfItsMenusInThatLanguage()
    {
        FrameAnswer frame = await FrameOf(new LanguageProbe());

        frame.Words!.Language.Should().Be("nl");
        frame.Words.Texts["nav.libraries"].Should().Be("Bibliotheken");
    }

    private static Task<FrameAnswer> FrameOf(IFrameFacts facts)
    {
        FrameController controller = new(facts, new NoActions(), new PageTexts())
        {
            ControllerContext = Asking("nl", "*"),
        };

        return controller.Get(CancellationToken.None);
    }

    private static ControllerContext Asking(string language, string acceptLanguage)
    {
        ServiceCollection services = new();
        services.AddSingleton(
            new ClientInfo(
                new(Guid.NewGuid().ToString(), new HashSet<string>()),
                new(Screen.Desktop, Input.Pointer, new HashSet<string>()),
                language,
                "NL"
            )
        );
        DefaultHttpContext http = new() { RequestServices = services.BuildServiceProvider() };
        http.Request.Headers.AcceptLanguage = acceptLanguage;

        return new() { HttpContext = http };
    }

    private sealed class LanguageProbe : IFrameFacts
    {
        public string? Language { get; private set; }

        public Task<FrameFacts> ReadAsync(Guid userId, string language, CancellationToken ct)
        {
            Language = language;

            return Task.FromResult(
                new FrameFacts(
                    Viewer: FrameViewer.User,
                    OpticalAccess: false,
                    Libraries: [],
                    HasAnime: false,
                    HasPlayableDisc: false,
                    HasDiscDrive: false,
                    DistributedEncoding: false,
                    PluginEntries: []
                )
            );
        }
    }

    private sealed class NoActions : IActionDescriptorCollectionProvider
    {
        public ActionDescriptorCollection ActionDescriptors { get; } = new([], version: 0);
    }
}
