using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The letter bar of a page with no page per letter, against today's phone indexer.</summary>
public class LetterIndexesTests
{
    [Theory]
    [InlineData(null, "Zulu", "Z")]
    [InlineData("alpha film", "The Alpha Film", "A")]
    [InlineData("  ", "(Bravo)", "B")]
    [InlineData(null, "1987", "#")]
    public void LetterOf_IsTheFirstLetterOrDigitOfTheSortTitle(
        string? sortTitle,
        string title,
        string letter
    ) => Assert.Equal(letter, LetterIndexes.LetterOf(sortTitle, title));

    [Theory]
    [InlineData(Screen.Tablet, 10, true)]
    [InlineData(Screen.Tablet, 11, false)]
    [InlineData(Screen.Phone, 10, false)]
    [InlineData(Screen.Desktop, 2, false)]
    public void IsLeftOut_OnlyOnATabletWithTenLettersOrFewer(
        Screen screen,
        int count,
        bool expected
    ) =>
        Assert.Equal(
            expected,
            LetterIndexes.IsLeftOut(
                screen,
                [.. Enumerable.Range(0, count).Select(at => at.ToString())]
            )
        );

    [Fact]
    public void OnPage_LinksEveryLetterToThePageAndDimsTheOnesWithNoCard()
    {
        NMLetterIndex index = LetterIndexes.OnPage("/favorites", ["B"]);

        List<LetterEntry> letters = Assert.IsType<List<LetterEntry>>(index.Letters);
        Assert.Equal(27, letters.Count);
        Assert.All(letters, letter => Assert.Equal("/favorites", letter.Link));
        Assert.Equal("B", Assert.Single(letters, letter => letter.Enabled is true).Letter);
    }
}
