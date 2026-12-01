using StickyNotes.Core;

namespace StickyNotes.Core.Tests;

public class MarkdownListTests
{
    [Theory]
    [InlineData("- süt", 2, "- ", false)]
    [InlineData("* a", 2, "* ", false)]
    [InlineData("  + a", 4, "  + ", false)]
    [InlineData("9. a", 3, "10. ", false)]
    [InlineData("1) a", 3, "2) ", false)]
    [InlineData("- [x] bitti", 6, "- [ ] ", false)]
    [InlineData("- ", 2, "- ", true)]
    [InlineData("- [ ] ", 6, "- [ ] ", true)]
    public void ListLines_AreParsed(string line, int prefix, string next, bool empty)
    {
        Assert.Equal(new ListLine(prefix, next, empty), MarkdownList.Parse(line));
    }

    [Theory]
    [InlineData("metin")]
    [InlineData("-bitişik")]
    [InlineData("**kalın**")]
    [InlineData("# başlık")]
    [InlineData("")]
    public void OtherLines_AreNotLists(string line) => Assert.Null(MarkdownList.Parse(line));

    private static readonly Mark[] None = [];

    [Theory]
    [InlineData("- a", "- a\n- ")]
    [InlineData("- a\n- ", "- a\n")]
    [InlineData("- a\n  - ", "- a\n- ")]
    [InlineData("1. a", "1. a\n2. ")]
    [InlineData("- [x] a", "- [x] a\n- [ ] ")]
    public void Enter_ContinuesOrLeaves(string text, string expected) =>
        Assert.Equal(expected, MarkdownList.Enter(text, None, text.Length)!.Text);

    [Fact]
    public void Enter_RenumbersFollowingSiblings()
    {
        var edit = MarkdownList.Enter("1. a\n2. b\n3. c", None, 4)!;
        Assert.Equal("1. a\n2. \n3. b\n4. c", edit.Text);
        Assert.Equal(8, edit.Start);
    }

    [Theory]
    [InlineData("- a\n- b", "- a\n  - b")]
    [InlineData("1. a\n2. b", "1. a\n   1. b")]
    [InlineData("- a", "  - a")]
    public void Indent_AddsOneLevel(string text, string expected) =>
        Assert.Equal(expected, MarkdownList.Indent(text, None, text.Length, text.Length)!.Text);

    [Theory]
    [InlineData("- a\n  - b", "- a\n- b")]
    [InlineData("- a\n    - b", "- a\n- b")]
    [InlineData("1. a\n   1. b", "1. a\n2. b")]
    [InlineData("\t- a", "- a")]
    [InlineData("- a", "- a")]
    public void Outdent_ReturnsToParent(string text, string expected) =>
        Assert.Equal(expected, MarkdownList.Outdent(text, None, text.Length, text.Length)!.Text);

    [Fact]
    public void Indent_RenumbersRemainingSiblings() =>
        Assert.Equal("1. a\n   1. b\n2. c", MarkdownList.Indent("1. a\n2. b\n3. c", None, 9, 9)!.Text);

    [Fact]
    public void Indent_WithoutListLine_IsNull() => Assert.Null(MarkdownList.Indent("metin", None, 0, 0));

    [Fact]
    public void Views_LevelsAndNumbers()
    {
        var views = MarkdownList.Views(["- a", "   - b", "- c", "", "metin", "1. x", "1. y", "   1. z", "1. w"]);
        Assert.Equal([0, 1, 0, -1, -1, 0, 0, 1, 0], views.Select(v => v?.Level ?? -1));
        Assert.Equal([0, 0, 0, -1, -1, 1, 2, 1, 3], views.Select(v => v?.Number ?? -1));
    }

    [Fact]
    public void Marker_KeepsTaskBoxAsContent() => Assert.Equal("- ", MarkdownList.MarkerOf("- [ ] a")!.Prefix);

    [Theory]
    [InlineData("-", true)]
    [InlineData("  *", true)]
    [InlineData("1.", true)]
    [InlineData("0.", false)]
    [InlineData("a -", false)]
    [InlineData("--", false)]
    public void Trigger_OnlyAtLineStart(string before, bool expected) => Assert.Equal(expected, MarkdownList.IsTrigger(before));

    [Theory]
    [InlineData(2, 7, false, 0)]   // iki maddeye yayılan kopya: ilk işaret dahil
    [InlineData(2, 3, false, 0)]   // maddenin tamamı
    [InlineData(2, 3, true, 2)]    // silmede tek maddenin işareti kalır
    [InlineData(2, 7, true, 0)]    // tam satırlar siliniyor
    public void WithMarker_IncludesHiddenPrefix(int start, int end, bool delete, int expected) =>
        Assert.Equal(expected, MarkdownList.WithMarker("- a\n- b", start, end, delete).Start);

    [Fact]
    public void Paste_IntoEmptyItem_DoesNotDoubleMarker() =>
        Assert.Equal("- x\n- y", MarkdownList.Paste("- ", None, 2, 2, "- x\n- y").Text);

    [Fact]
    public void ToggleRanges_AddsThenRemovesAcrossLines()
    {
        var ranges = new[] { (2, 3), (6, 7) };
        var on = RichText.ToggleRanges(None, MarkTypes.Bold, ranges, 7);
        Assert.Equal(2, on.Count);
        Assert.Empty(RichText.ToggleRanges(on, MarkTypes.Bold, ranges, 7));
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(8, 8)]
    [InlineData(3, 4)]
    public void TabWidth_IsPersistedAndNormalized(int stored, int expected)
    {
        var s = new AppSettings { TabWidth = stored }.Normalized();
        Assert.Equal(expected, AppSettings.FromPairs(s.ToPairs()).TabWidth);
        Assert.Equal(4, AppSettings.FromPairs(new Dictionary<string, string>()).TabWidth);
    }
}
