using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using SqlWorkbench.Editor;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    [Fact]
    public Task VimCtrlCReturnsFromInsertToNormalWithoutCopying() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abc", CaretOffset = 1 };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.I, ModifierKeys.None));
        editor.Select(0, 2);

        Assert.True(vim.HandleKey(Key.C, ModifierKeys.Control));

        Assert.True(vim.IsNormal);
        Assert.Empty(editor.SelectedText);
        Assert.Equal("abc", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimCtrlCCancelsVisualSelectionAndPendingOperator() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abc" };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.V, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));

        Assert.True(vim.HandleKey(Key.C, ModifierKeys.Control));
        Assert.True(vim.IsNormal);
        Assert.Empty(editor.SelectedText);
        Assert.Equal("abc", editor.Text);

        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.C, ModifierKeys.Control));
        Assert.True(vim.HandleKey(Key.X, ModifierKeys.None));
        Assert.Equal("ac", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimCtrlVSelectsAndDeletesAVisualBlock() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "alpha\nbravo\ncharlie", CaretOffset = 1 };
        string? mode = null;
        var vim = new VimEditorMode(editor, value => mode = value);
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.V, ModifierKeys.Control));
        Assert.Equal("Vim: VISUAL BLOCK", mode);
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.J, ModifierKeys.None));
        var selection = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
        Assert.Equal("lp\r\nra", selection.GetText());

        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.Equal("aha\nbvo\ncharlie", editor.Text);
        Assert.Equal("Vim: NORMAL", mode);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimVisualBlockInsertRepeatsTextOnEverySelectedLine() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "alpha\nbravo\ncharlie", CaretOffset = 1 };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.V, ModifierKeys.Control));
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.J, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.I, ModifierKeys.Shift));

        editor.Document.Insert(editor.CaretOffset, "X");
        editor.CaretOffset++;
        Assert.True(vim.HandleKey(Key.Escape, ModifierKeys.None));

        Assert.Equal("aXlpha\nbXravo\ncharlie", editor.Text);
        Assert.True(vim.IsNormal);
        Assert.True(vim.HandleKey(Key.U, ModifierKeys.None));
        Assert.Equal("alpha\nbravo\ncharlie", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimVisualBlockYankAndPasteKeepsItsRowsAndColumns() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abcde\nfghij\nklmno", CaretOffset = 1 };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.V, ModifierKeys.Control));
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.J, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));
        Assert.Equal("abcde\nfghij\nklmno", editor.Text);

        Assert.True(vim.HandleKey(Key.P, ModifierKeys.None));
        Assert.Equal("abbccde\nfgghhij\nklmno", editor.Text);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(Key.C, ModifierKeys.None, "aZha\nbZvo\ncharlie")]
    [InlineData(Key.A, ModifierKeys.Shift, "alpXha\nbraXvo\ncharlie")]
    public Task VimVisualBlockChangeAndAppendRepeatText(Key command, ModifierKeys modifiers, string expected) =>
        RunOnUiAsync(() =>
        {
            var editor = new TextEditor { Text = "alpha\nbravo\ncharlie", CaretOffset = 1 };
            var vim = new VimEditorMode(editor, _ => { });
            vim.SetEnabled(true);
            Assert.True(vim.HandleKey(Key.V, ModifierKeys.Control));
            Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
            Assert.True(vim.HandleKey(Key.J, ModifierKeys.None));
            Assert.True(vim.HandleKey(command, modifiers));

            editor.Document.Insert(editor.CaretOffset, command == Key.C ? "Z" : "X");
            editor.CaretOffset++;
            Assert.True(vim.HandleKey(Key.Escape, ModifierKeys.None));

            Assert.Equal(expected, editor.Text);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(Key.D, true, "SELECT 1;\r\n", "WHERE 1 = 1;")]
    [InlineData(Key.W, true, "SELECT ", "1;\r\nWHERE 1 = 1;")]
    [InlineData(Key.D, false, "SELECT 1;\r\n", "SELECT 1;\r\nWHERE 1 = 1;")]
    [InlineData(Key.W, false, "SELECT ", "SELECT 1;\r\nWHERE 1 = 1;")]
    public Task VimPlusRegisterCutsOnlyWhenClipboardWriteSucceeds(
        Key motion, bool clipboardWriteSucceeds, string expectedCopy, string expectedText) => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "SELECT 1;\r\nWHERE 1 = 1;" };
        string? copied = null;
        var vim = new VimEditorMode(editor, _ => { }, copyToClipboard: text =>
        {
            copied = text;
            return clipboardWriteSucceeds;
        });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.OemQuotes, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.OemPlus, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.True(vim.HandleKey(motion, ModifierKeys.None));

        Assert.Equal(expectedCopy, copied);
        Assert.Equal(expectedText, editor.Text);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(ModifierKeys.Shift, "CLIP", "aCLIPbc\nnext")]
    [InlineData(ModifierKeys.None, "CLIP", "abCLIPc\nnext")]
    [InlineData(ModifierKeys.Shift, "CLIP\r\n", "CLIP\nabc\nnext")]
    [InlineData(ModifierKeys.None, "CLIP\r\n", "abc\nCLIP\nnext")]
    [InlineData(ModifierKeys.Shift, "", "abc\nnext")]
    [InlineData(ModifierKeys.None, null, "abc\nnext")]
    public Task VimPlusRegisterPastesFromTheClipboard(ModifierKeys modifiers, string? clipboardText, string expected) =>
        RunOnUiAsync(() =>
        {
            var editor = new TextEditor { Text = "abc\nnext" };
            var vim = new VimEditorMode(editor, _ => { }, readClipboard: () => clipboardText);
            vim.SetEnabled(true);

            Assert.True(vim.HandleKey(Key.Y, ModifierKeys.Shift));
            editor.CaretOffset = 1;
            Assert.True(vim.HandleKey(Key.OemQuotes, ModifierKeys.Shift));
            Assert.True(vim.HandleKey(Key.OemPlus, ModifierKeys.Shift));
            Assert.True(vim.HandleKey(Key.P, modifiers));

            Assert.Equal(expected, editor.Text);
            return Task.CompletedTask;
        });

    [Fact]
    public Task VimVisualPlusRegisterReplacesTheSelectionFromTheClipboard() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abcd", CaretOffset = 1 };
        var vim = new VimEditorMode(editor, _ => { }, readClipboard: () => "SQL");
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.V, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.OemQuotes, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.OemPlus, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.P, ModifierKeys.Shift));

        Assert.True(vim.IsNormal);
        Assert.Equal("aSQLd", editor.Text);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task VimPlusRegisterCopiesLinesToTheClipboard(bool shiftedY) => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "SELECT 1;\r\nSELECT 2;" };
        var copies = new List<string>();
        var vim = new VimEditorMode(editor, _ => { }, copyToClipboard: text =>
        {
            copies.Add(text);
            return true;
        });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.OemQuotes, ModifierKeys.Shift));
        Assert.False(vim.HandleKey(Key.LeftShift, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.OemPlus, ModifierKeys.Shift));
        Assert.False(vim.HandleKey(Key.LeftShift, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.Y, shiftedY ? ModifierKeys.Shift : ModifierKeys.None));
        if (!shiftedY)
        {
            Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));
        }

        Assert.Equal("SELECT 1;\r\n", Assert.Single(copies));
        Assert.True(vim.HandleKey(Key.Y, ModifierKeys.Shift));
        Assert.Single(copies);
        Assert.Equal("SELECT 1;\r\nSELECT 2;", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimPlusRegisterCopiesTheVisualSelection() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abcd" };
        var copies = new List<string>();
        var vim = new VimEditorMode(editor, _ => { }, copyToClipboard: text =>
        {
            copies.Add(text);
            return true;
        });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.V, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.L, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.OemQuotes, ModifierKeys.Shift));
        Assert.True(vim.HandleKey(Key.Add, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));

        Assert.Equal("ab", Assert.Single(copies));
        Assert.True(vim.IsNormal);
        Assert.Equal("abcd", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimShiftVSelectsWholeLinesAndXDeletesThem() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "one\r\ntwo\r\nthree", CaretOffset = 1 };
        string? mode = null;
        var vim = new VimEditorMode(editor, value => mode = value);
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.V, ModifierKeys.Shift));
        Assert.Equal("Vim: VISUAL LINE", mode);
        Assert.True(vim.HandleKey(Key.J, ModifierKeys.None));
        Assert.Equal("one\r\ntwo\r\n", editor.SelectedText);
        Assert.True(vim.HandleKey(Key.X, ModifierKeys.None));
        Assert.Equal("three", editor.Text);
        Assert.Empty(editor.SelectedText);
        Assert.Equal("Vim: NORMAL", mode);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(ModifierKeys.None, "azbaz")]
    [InlineData(ModifierKeys.Shift, "aabaz")]
    public Task VimVisualPasteReplacesTheSelection(ModifierKeys pasteModifiers, string secondResult) => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abzz" };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.V, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.Y, ModifierKeys.None));
        editor.CaretOffset = 2;
        Assert.True(vim.HandleKey(Key.V, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.P, pasteModifiers));
        Assert.Equal("abaz", editor.Text);
        Assert.True(vim.IsNormal);
        Assert.Empty(editor.SelectedText);

        editor.CaretOffset = 0;
        Assert.True(vim.HandleKey(Key.P, ModifierKeys.None));
        Assert.Equal(secondResult, editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimSearchRefreshesHighlightRangesAfterAnEdit() => RunOnUiAsync(async () =>
    {
        var editor = new TextEditor { Text = "ab AB" };
        IReadOnlyList<VimSearchMatch> highlights = [];
        var vim = new VimEditorMode(editor, _ => { }, showSearchMatches: matches => highlights = matches);
        vim.SetEnabled(true);
        Assert.True(vim.HandleKey(Key.OemQuestion, ModifierKeys.None));
        vim.HandleText("ab");
        Assert.True(vim.HandleKey(Key.Enter, ModifierKeys.None));
        await WaitUntilAsync(() => highlights.Count == 2);
        Assert.Equal([new VimSearchMatch(0, 2), new VimSearchMatch(3, 2)], highlights);

        editor.Document.Insert(0, "!");
        await WaitUntilAsync(() => highlights.Count == 2 && highlights[0].Offset == 1);
        Assert.Equal([new VimSearchMatch(1, 2), new VimSearchMatch(4, 2)], highlights);
    });

    [Fact]
    public Task VimSearchUsesInlineInputAndRestoresTheCursorOnCancel() => RunOnUiAsync(async () =>
    {
        var editor = new TextEditor { Text = "first Foo then FOO" };
        string? prompt = null;
        IReadOnlyList<VimSearchMatch> matches = [];
        var vim = new VimEditorMode(editor, _ => { }, value => prompt = value, value => matches = value);
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.OemQuestion, ModifierKeys.None));
        Assert.Equal("/", prompt);
        Assert.False(vim.HandleKey(Key.F, ModifierKeys.None));
        vim.HandleText("foox");
        Assert.Equal(0, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.Back, ModifierKeys.None));
        Assert.Equal("/foo", prompt);
        await WaitUntilAsync(() => matches.Count == 2);
        Assert.Equal(6, editor.CaretOffset);
        Assert.Equal([new VimSearchMatch(6, 3), new VimSearchMatch(15, 3)], matches);
        Assert.True(vim.HandleKey(Key.Enter, ModifierKeys.None));
        Assert.Null(prompt);
        Assert.Equal(6, editor.CaretOffset);

        Assert.True(vim.HandleKey(Key.N, ModifierKeys.None));
        Assert.Equal(15, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.OemQuestion, ModifierKeys.Shift));
        vim.HandleText("foo");
        await WaitUntilAsync(() => editor.CaretOffset == 6);
        Assert.Equal(6, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.OemOpenBrackets, ModifierKeys.Control));
        Assert.Null(prompt);
        Assert.Equal(15, editor.CaretOffset);
        Assert.Equal("first Foo then FOO", editor.Text);
        await WaitUntilAsync(() => matches.Count == 2);
    });

    [Fact]
    public Task VimSearchProcessesRepeatedMovesAfterTheDocumentChanges() => RunOnUiAsync(async () =>
    {
        var editor = new TextEditor { Text = "foo foo foo foo" };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.OemQuestion, ModifierKeys.None));
        vim.HandleText("foo");
        Assert.True(vim.HandleKey(Key.Enter, ModifierKeys.None));
        await WaitUntilAsync(() => editor.CaretOffset == 4);

        editor.Document.Insert(0, "!");
        editor.CaretOffset = 0;
        Assert.True(vim.HandleKey(Key.N, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.N, ModifierKeys.None));
        await WaitUntilAsync(() => editor.CaretOffset == 5);
    });

    [Fact]
    public Task VimCanDeleteConsecutiveCharactersAtTheEndOfALine() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "abc\nnext", CaretOffset = 2 };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.X, ModifierKeys.None));
        Assert.Equal(1, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.X, ModifierKeys.None));
        Assert.Equal("a\nnext", editor.Text);
        Assert.Equal(0, editor.CaretOffset);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimDeletingTheLastWordPreservesTheNextLine() => RunOnUiAsync(() =>
    {
        const string before = "select * from sdjflk\r\nwhere CITY = 'Seoul';";
        var editor = new TextEditor { Text = before, CaretOffset = "select * from ".Length };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.W, ModifierKeys.None));
        Assert.Equal("select * from \r\nwhere CITY = 'Seoul';", editor.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimCtrlOHonorsCountsAndRetainsNewerJumps() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "a\nb\nc\nd" };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        foreach (var digit in new[] { Key.D2, Key.D3, Key.D4 })
        {
            Assert.True(vim.HandleKey(digit, ModifierKeys.None));
            Assert.True(vim.HandleKey(Key.G, ModifierKeys.Shift));
        }
        Assert.Equal(6, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.D2, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.O, ModifierKeys.Control));
        Assert.Equal(2, editor.CaretOffset);

        Assert.True(vim.HandleKey(Key.G, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.G, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.O, ModifierKeys.Control));
        Assert.Equal(2, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.O, ModifierKeys.Control));
        Assert.Equal(6, editor.CaretOffset);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimCtrlOUsesJumpHistoryOrRunsOneNormalCommand() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "first\nsecond\nthird" };
        var vim = new VimEditorMode(editor, _ => { });
        Assert.False(vim.HandleKey(Key.O, ModifierKeys.Control));
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.G, ModifierKeys.Shift));
        Assert.Equal(13, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.O, ModifierKeys.Control));
        Assert.Equal(0, editor.CaretOffset);
        Assert.True(vim.HandleKey(Key.I, ModifierKeys.Control));
        Assert.Equal(13, editor.CaretOffset);

        Assert.True(vim.HandleKey(Key.I, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.O, ModifierKeys.Control));
        Assert.True(vim.IsNormal);
        Assert.True(vim.HandleKey(Key.G, ModifierKeys.None));
        Assert.True(vim.IsNormal);
        Assert.True(vim.HandleKey(Key.G, ModifierKeys.None));
        Assert.False(vim.IsNormal);
        Assert.Equal(0, editor.CaretOffset);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimModeHandlesLineEditsAndLeavesModifiedShortcutsAvailable() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "SELECT 1;\r\nSELECT 2;" };
        var vim = new VimEditorMode(editor, _ => { });
        Assert.False(vim.HandleKey(Key.I, ModifierKeys.None));

        vim.SetEnabled(true);
        Assert.True(vim.IsNormal);
        Assert.True(editor.TextArea.OverstrikeMode);
        Assert.False(vim.HandleKey(Key.Enter, ModifierKeys.Control));

        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.Equal("SELECT 2;", editor.Text);
        Assert.True(vim.HandleKey(Key.P, ModifierKeys.None));
        Assert.Equal("SELECT 2;\r\nSELECT 1;", editor.Text);
        Assert.True(vim.HandleKey(Key.U, ModifierKeys.None));
        Assert.Equal("SELECT 2;", editor.Text);

        Assert.True(vim.HandleKey(Key.I, ModifierKeys.None));
        Assert.False(vim.IsNormal);
        Assert.False(editor.TextArea.OverstrikeMode);
        Assert.False(vim.HandleKey(Key.H, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.OemOpenBrackets, ModifierKeys.Control));
        Assert.True(vim.IsNormal);
        Assert.True(editor.TextArea.OverstrikeMode);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimModeSupportsCountedOperatorsAndTextObjects() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "one two three\nsecond\nthird" };
        string? mode = null;
        var vim = new VimEditorMode(editor, value => mode = value);
        vim.SetEnabled(true);

        Assert.True(vim.HandleKey(Key.D2, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.D, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.W, ModifierKeys.None));
        Assert.Equal("three\nsecond\nthird", editor.Text);

        Assert.Equal("Vim: NORMAL", mode);

        editor.CaretOffset = 2;
        Assert.True(vim.HandleKey(Key.C, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.I, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.W, ModifierKeys.None));
        Assert.Equal("\nsecond\nthird", editor.Text);
        Assert.Equal("Vim: INSERT", mode);
        return Task.CompletedTask;
    });

    [Fact]
    public Task VimModeMatchesParenthesesAndChangesTheirContents() => RunOnUiAsync(() =>
    {
        var editor = new TextEditor { Text = "SELECT (fn(a))" };
        var vim = new VimEditorMode(editor, _ => { });
        vim.SetEnabled(true);
        editor.CaretOffset = 7;

        Assert.True(vim.HandleKey(Key.D5, ModifierKeys.Shift));
        Assert.Equal(13, editor.CaretOffset);
        editor.CaretOffset = 9;
        Assert.True(vim.HandleKey(Key.C, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.I, ModifierKeys.None));
        Assert.True(vim.HandleKey(Key.D9, ModifierKeys.Shift));
        Assert.Equal("SELECT ()", editor.Text);
        Assert.False(vim.IsNormal);
        return Task.CompletedTask;
    });
}
