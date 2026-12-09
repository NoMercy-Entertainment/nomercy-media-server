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

using I18N.DotNet;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>The words of the Rune home page, in the language of the request.</summary>
[Trait("Category", "Home")]
public class HomePageTranslationsTests
{
    private static Translations TranslationsIn(string language)
    {
        Localizer localizer = new();
        localizer.LoadXML(typeof(HomePageController).Assembly, "Resources.I18N.xml", language);
        LocalizationHelper.UseForCurrentRequest(localizer);

        return HomePageSlotTests.PageFor(Screen.Phone, language: language).Translations();
    }

    [Fact]
    public void Dutch_AnswersEveryWordOfThePageInDutch()
    {
        Translations answer = TranslationsIn("nl");

        Assert.Equal("nl", answer.Language);
        Assert.Equal("Doorgaan met kijken", answer.Texts["Continue watching"]);
        Assert.Equal("Nieuw in {library}", answer.Texts["Latest in {library}"]);
        foreach (string key in HomePageController.Words)
            Assert.True(answer.Texts.ContainsKey(key), $"no Dutch text for \"{key}\"");
    }

    [Fact]
    public void English_AnswersAnEmptyTable_SoTheKeyIsTheText()
    {
        Translations answer = TranslationsIn("en");

        Assert.Equal("en", answer.Language);
        Assert.Empty(answer.Texts);
    }
}
