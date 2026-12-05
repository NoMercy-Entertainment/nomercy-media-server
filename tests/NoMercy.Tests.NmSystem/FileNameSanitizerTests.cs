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

using Moq;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.NmSystem;

[Trait("Category", "Unit")]
public class FileNameSanitizerTests
{
    [Fact]
    public void CleanFileName_WithEmptyString_ReturnsEmpty()
    {
        string result = "".CleanFileName();
        result.Should().Be("");
    }

    [Fact]
    public void CleanFileName_WithNull_ReturnsEmpty()
    {
        string result = ((string?)null).CleanFileName();
        result.Should().Be("");
    }

    [Fact]
    public void CleanFileName_WithNormalName_ReturnsUnchanged()
    {
        string result = "MovieTitle.mkv".CleanFileName();
        result.Should().Be("MovieTitle.mkv");
    }

    [Fact]
    public void CleanFileName_WithInvalidChars_ReplacesWithDots()
    {
        string result = "Movie|Title?.mkv".CleanFileName();
        result.Should().NotContain("|");
        result.Should().NotContain("?");
    }

    [Fact]
    public void CleanFileName_WithWhitespace_ReplacesWithDots()
    {
        string result = "Movie Title.mkv".CleanFileName();
        result.Should().Contain(".");
    }

    [Fact]
    public void CleanFileName_WithAmpersand_ReplacesWithAnd()
    {
        string result = "Movie&Title.mkv".CleanFileName();
        result.Should().Contain("and");
    }

    [Fact]
    public void CleanFileName_WithDegreesSign_ReplacesWithText()
    {
        string result = "90°.mkv".CleanFileName();
        result.Should().Contain("Degrees");
    }

    [Fact]
    public void CleanFileName_WithDashes_ReplacesManyWithOne()
    {
        string result = "Movie—Title–Test–Case.mkv".CleanFileName();
        result.Should().Contain("-");
    }

    [Fact]
    public void CleanFileName_WithMultipleDots_CollapsesToOne()
    {
        string result = "Movie...Title...Name.mkv".CleanFileName();
        result.Should().NotContain("...");
    }

    [Fact]
    public void CleanFileName_WithLeadingTrailingDots_RemovesThem()
    {
        string result = ".MovieTitle.".CleanFileName();
        result.Should().NotStartWith(".");
        result.Should().NotEndWith(".");
    }

    [Fact]
    public void DirectorySafeName_WithNull_ReturnsEmpty()
    {
        string result = ((string?)null).DirectorySafeName();
        result.Should().Be("");
    }

    [Fact]
    public void DirectorySafeName_WithNormalName_ReturnsName()
    {
        string result = "MyFolder".DirectorySafeName();
        result.Should().Be("MyFolder");
    }

    [Fact]
    public void DirectorySafeName_WithInvalidChars_ReplacesWithSpaces()
    {
        string result = "Folder/Name|Other".DirectorySafeName();
        result.Should().NotContain("/");
        result.Should().NotContain("|");
    }

    [Fact]
    public void MusicBrainzSafeName_WithNull_ReturnsEmpty()
    {
        string result = ((string?)null).MusicBrainzSafeName();
        result.Should().Be("");
    }

    [Fact]
    public void MusicBrainzSafeName_WithNormalName_ReturnsName()
    {
        string result = "ArtistName".MusicBrainzSafeName();
        result.Should().Be("ArtistName");
    }

    [Fact]
    public void MusicBrainzSafeName_WithInvalidChars_ReplacesWithUnderscores()
    {
        string result = "Artist/Name|Other".MusicBrainzSafeName();
        result.Should().NotContain("/");
        result.Should().NotContain("|");
    }

    [Fact]
    public void SanitizeFileName_WithSmartQuotes_ConvertsToAscii()
    {
        string result = "movie’s tale.mkv".SanitizeFileName();
        result.Should().Contain("'");
    }

    [Fact]
    public void SanitizeFileName_WithLeftDoubleQuote_ConvertsToAscii()
    {
        string result = "“movie”.mkv".SanitizeFileName();
        result.Should().Contain("\"");
    }

    [Fact]
    public void SanitizeFileName_WithEnDash_ConvertsToHyphen()
    {
        string result = "movie–name.mkv".SanitizeFileName();
        result.Should().Contain("-");
    }

    [Theory]
    [InlineData(["simple", "simple"])]
    [InlineData(["with spaces", "withspaces"])]
    [InlineData(["with-dashes", "withdashes"])]
    [InlineData(["CamelCase", "camelcase"])]
    public void NormalizeForComparison_StripsNonAlphanumeric(string input, string expected)
    {
        string result = input.NormalizeForComparison();
        result.Should().Be(expected);
    }

    [Fact]
    public void NormalizeForComparison_ConvertAmpersand()
    {
        string result = "A&B".NormalizeForComparison();
        result.Should().Be("aandb");
    }

    [Fact]
    public void NormalizeForComparison_KeepsNonLatinLetters()
    {
        "進撃の巨人".NormalizeForComparison().Should().NotBeEmpty();
        "進撃の巨人".NormalizeForComparison().Should().NotBe("鬼滅の刃".NormalizeForComparison());
        "Привет".NormalizeForComparison().Should().Be("привет");
    }

    [Fact]
    public void FindMatchingDirectory_TwoNonLatinFolders_DoesNotReturnTheOtherOne()
    {
        string root = Path.Combine(Path.GetTempPath(), "nm-379-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "鬼滅の刃"));
        Directory.CreateDirectory(Path.Combine(root, "進撃の巨人"));
        try
        {
            LocalStorageDriver driver = new();

            string? other = FileNameSanitizer.FindMatchingDirectory(driver, root, "ワンピース");
            string? same = FileNameSanitizer.FindMatchingDirectory(driver, root, "進撃の巨人");

            other.Should().BeNull();
            same.Should().Be(Path.Combine(root, "進撃の巨人"));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void FindMatchingDirectory_EmptyNormalizedName_ReturnsNull()
    {
        string root = Path.Combine(Path.GetTempPath(), "nm-379-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "---"));
        try
        {
            FileNameSanitizer
                .FindMatchingDirectory(new LocalStorageDriver(), root, "...")
                .Should()
                .BeNull();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void FindMatchingDirectory_EmptyNormalizedName_MatchesOnlyTheExactName()
    {
        string root = Path.Combine(Path.GetTempPath(), "nm-379-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "!!!"));
        Directory.CreateDirectory(Path.Combine(root, "+++"));
        try
        {
            LocalStorageDriver driver = new();

            FileNameSanitizer
                .FindMatchingDirectory(driver, root, "+++")
                .Should()
                .Be(
                    Path.Combine(root, "+++"),
                    "a name with no letters or digits matches only itself"
                );
            FileNameSanitizer.FindMatchingDirectory(driver, root, "~~~").Should().BeNull();
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void FindMatchingDirectory_DecomposedName_MatchesTheComposedOne()
    {
        // macOS and some network shares hand out names decomposed: "e" followed
        // by a combining acute instead of the single "é" the title was written with.
        string root = Path.Combine(Path.GetTempPath(), "nm-379-" + Guid.NewGuid().ToString("N"));
        string decomposed = "Amélie (2001)";
        Directory.CreateDirectory(Path.Combine(root, decomposed));
        try
        {
            FileNameSanitizer
                .FindMatchingDirectory(new LocalStorageDriver(), root, "Amélie (2001)")
                .Should()
                .Be(Path.Combine(root, decomposed));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void FindMatchingDirectory_ChecksOnlyTheEntryWhoseNameMatches()
    {
        // On a NAS every DirectoryExists is a network round trip, and a library root
        // holds thousands of titles; checking every entry held the file queue 14+ minutes.
        const string root = "/library";
        string[] entries =
        [
            .. Enumerable.Range(0, 1000).Select(i => $"{root}/Title.{i}.(2000)"),
            $"{root}/Ice.Age.Dawn.of.the.Dinosaurs.(2009)",
        ];
        Mock<IStorageDriver> driver = new();
        driver.Setup(d => d.DirectoryExists(It.IsAny<string>())).Returns(true);
        driver
            .Setup(d => d.EnumerateFileSystemEntries(root, "*", SearchOption.TopDirectoryOnly))
            .Returns(entries);

        string? match = FileNameSanitizer.FindMatchingDirectory(
            driver.Object,
            root,
            "Ice Age Dawn of the Dinosaurs (2009)"
        );

        match.Should().Be($"{root}/Ice.Age.Dawn.of.the.Dinosaurs.(2009)");
        driver.Verify(d => d.DirectoryExists(It.IsAny<string>()), Times.AtMost(2));
    }

    [Fact]
    public void FindMatchingDirectory_AFileWithTheMatchingName_IsNotReturned()
    {
        const string root = "/library";
        Mock<IStorageDriver> driver = new();
        driver.Setup(d => d.DirectoryExists(root)).Returns(true);
        driver.Setup(d => d.DirectoryExists($"{root}/Movie.(2000).mkv")).Returns(false);
        driver
            .Setup(d => d.EnumerateFileSystemEntries(root, "*", SearchOption.TopDirectoryOnly))
            .Returns([$"{root}/Movie.(2000).mkv"]);

        FileNameSanitizer
            .FindMatchingDirectory(driver.Object, root, "Movie.(2000).mkv")
            .Should()
            .BeNull();
    }

    [Theory]
    [InlineData(["The Office (US)", "The.Office.US"])]
    [InlineData(["Marvel's Agents of S.H.I.E.L.D. (2013)", "Marvels Agents of SHIELD 2013"])]
    public void FindMatchingDirectory_LatinNameWithPunctuation_StillMatches(
        string onDisk,
        string expected
    )
    {
        string root = Path.Combine(Path.GetTempPath(), "nm-379-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, onDisk));
        try
        {
            FileNameSanitizer
                .FindMatchingDirectory(new LocalStorageDriver(), root, expected)
                .Should()
                .Be(Path.Combine(root, onDisk));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Theory]
    // Decomposed and composed accents, full-width Latin, half-width katakana.
    [InlineData(["Amélie", "Amélie"])]
    [InlineData(["ＮＡＲＵＴＯ", "Naruto"])]
    [InlineData(["ｶﾞﾝﾀﾞﾑ", "ガンダム"])]
    public void NormalizeForComparison_FoldsTheSameNameWrittenDifferently(string a, string b)
    {
        a.NormalizeForComparison().Should().Be(b.NormalizeForComparison());
    }

    [Theory]
    // A Devanagari vowel sign, two ideographs outside the 16-bit range, the
    // dakuten that tells が from か, and an accent: each is what separates two names.
    [InlineData(["दिल", "दल"])]
    [InlineData(["𠮷野家", "𩸽野家"])]
    [InlineData(["が", "か"])]
    [InlineData(["Amélie", "Amelie"])]
    public void NormalizeForComparison_KeepsWhatTellsTwoNamesApart(string a, string b)
    {
        a.NormalizeForComparison().Should().NotBe(b.NormalizeForComparison());
    }

    [Fact]
    public void NormalizeForComparison_IsCaseInsensitive()
    {
        string result = "HELLO".NormalizeForComparison();
        result.Should().Be("hello");
    }

    [Fact]
    public void Shorten_WithinLimit_ReturnsUnchanged()
    {
        // Short titles keep their exact existing path — no relocation of content.
        "Breaking Bad".Shorten().Should().Be("Breaking Bad");
    }

    [Fact]
    public void Shorten_NullOrEmpty_ReturnsEmpty()
    {
        ((string?)null).Shorten().Should().Be("");
        "".Shorten().Should().Be("");
    }

    [Fact]
    public void Shorten_LongInput_IsBoundedToMaxLength()
    {
        string result = new string('a', 200).Shorten();
        result.Length.Should().BeLessThanOrEqualTo(FileNameSanitizer.MaxTitleComponentLength);
    }

    [Fact]
    public void Shorten_IsDeterministic()
    {
        const string longTitle =
            "My.Gift.Lvl.9999.Unlimited.Gacha.Backstabbed.in.a.Backwater.Dungeon.Im.Out.for.Revenge";
        longTitle.Shorten().Should().Be(longTitle.Shorten());
    }

    [Fact]
    public void Shorten_LongTitle_IsStillReadable_AndCarriesNoDigest()
    {
        // The name a viewer reads is the start of the real title and nothing else.
        // Two titles sharing a 50-char prefix do now produce the same component;
        // what separates them lives in the name this is embedded in — an episode's
        // SxxEyy marker, a movie's release year — which is where it belonged.
        string cleaned =
            "OO Magic Episode 3: The Magic of Waking Up at a Certain Time in the Morning".CleanFileName();

        string result = cleaned.Shorten();

        result.Should().Be("OO.Magic.Episode.3.The.Magic.of.Waking.Up.at.a");
        result.Should().NotMatchRegex("[0-9a-f]{8}$", "a digest is not part of a title");
    }

    [Fact]
    public void Shorten_UsesTheWholeBudgetForTheTitle()
    {
        // The digest used to eat nine of the fifty characters, so a title was cut
        // far shorter than the limit actually required.
        string cleaned = new string('a', 60);

        cleaned
            .Shorten()
            .Length.Should()
            .Be(FileNameSanitizer.MaxTitleComponentLength, "every character of the cap is title");
    }

    [Fact]
    public void Shorten_RealAnimeTitle_FitsAndKeepsRecognizablePrefix()
    {
        string cleaned =
            "My Gift LVL 9999 Unlimited Gacha Backstabbed in a Backwater Dungeon Im Out for Revenge".CleanFileName();

        string result = cleaned.Shorten();

        result.Length.Should().BeLessThanOrEqualTo(FileNameSanitizer.MaxTitleComponentLength);
        result.Should().StartWith("My.Gift");
    }
}
