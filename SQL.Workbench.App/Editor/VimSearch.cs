using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;

namespace SqlWorkbench.Editor;

internal sealed class VimSearch
{
    private sealed record MatchRequest(ITextSourceVersion Version, Regex Pattern, Task<VimSearchMatch[]> Matches);

    private readonly TextEditor editor;
    private readonly Action<int> moveTo;
    private readonly Action<int> jumpTo;
    private readonly Action<string?>? showPrompt;
    private readonly Action<IReadOnlyList<VimSearchMatch>>? showMatches;
    private readonly DispatcherTimer refreshTimer;
    private string? input;
    private Regex? inputPattern;
    private Regex? lastPattern;
    private bool lastBackward;
    private bool inputBackward;
    private bool enabled;
    private int origin;
    private int count;
    private long requestId;
    private MatchRequest? cachedRequest;
    private readonly List<(bool Backward, int Count)> pendingMoves = [];
    private int moveOrigin;

    public VimSearch(TextEditor editor, Action<int> moveTo, Action<int> jumpTo, Action<string?>? showPrompt,
        Action<IReadOnlyList<VimSearchMatch>>? showMatches)
    {
        this.editor = editor;
        this.moveTo = moveTo;
        this.jumpTo = jumpTo;
        this.showPrompt = showPrompt;
        this.showMatches = showMatches;
        refreshTimer = new DispatcherTimer(DispatcherPriority.Background, editor.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        refreshTimer.Tick += (_, _) =>
        {
            refreshTimer.Stop();
            _ = RequestMatchesAsync(lastPattern, RenderMatches);
        };
        editor.TextChanged += (_, _) => OnDocumentChanged();
    }

    public bool IsActive => input != null;

    public void SetEnabled(bool value)
    {
        enabled = value;
        refreshTimer.Stop();
        requestId++;
        pendingMoves.Clear();
        if (!value)
        {
            if (IsActive)
            {
                Finish(accept: false);
            }
            else
            {
                RenderMatches([]);
            }
        }
        else if (lastPattern != null)
        {
            refreshTimer.Start();
        }
    }

    public void Begin(bool backward, int repeat)
    {
        refreshTimer.Stop();
        origin = editor.CaretOffset;
        count = repeat;
        inputBackward = backward;
        input = "";
        pendingMoves.Clear();
        Preview();
    }

    public void Append(string text)
    {
        input += text;
        Preview();
    }

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (VimEditorMode.IsEscapeShortcut(key, modifiers) || (key == Key.C && modifiers == ModifierKeys.Control))
        {
            Finish(accept: false);
            return true;
        }
        if (key == Key.Enter && modifiers == ModifierKeys.None)
        {
            Finish(accept: true);
            return true;
        }
        if (key == Key.U && modifiers == ModifierKeys.Control)
        {
            input = "";
            Preview();
            return true;
        }
        if (key == Key.Back && modifiers == ModifierKeys.None && input is { } currentInput)
        {
            if (currentInput.Length == 0)
            {
                Finish(accept: false);
            }
            else
            {
                input = currentInput[..StringInfo.ParseCombiningCharacters(currentInput)[^1]];
                Preview();
            }
            return true;
        }
        return modifiers == ModifierKeys.Control ||
            key is Key.Tab or Key.Delete or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End;
    }

    public void Repeat(bool reverse, int repeat)
    {
        if (lastPattern == null)
        {
            return;
        }
        if (pendingMoves.Count == 0 || moveOrigin != editor.CaretOffset)
        {
            pendingMoves.Clear();
            moveOrigin = editor.CaretOffset;
        }
        pendingMoves.Add((lastBackward ^ reverse, repeat));
        refreshTimer.Stop();
        _ = RequestMatchesAsync(lastPattern, ApplyPendingMoves);
    }

    private void Preview()
    {
        string text = input ?? "";
        showPrompt?.Invoke((inputBackward ? "?" : "/") + text);
        inputPattern = text.Length == 0 ? null : CreatePattern(text);
        _ = RequestMatchesAsync(inputPattern, matches =>
        {
            RenderMatches(matches);
            moveTo(FindOffset(matches, origin, inputBackward, count) ?? Math.Min(origin, editor.Document.TextLength));
        }, delayMilliseconds: 40);
    }

    private void Finish(bool accept)
    {
        var pattern = input is "" ? lastPattern : inputPattern;
        input = null;
        inputPattern = null;
        requestId++;
        showPrompt?.Invoke(null);
        moveTo(Math.Min(origin, editor.Document.TextLength));
        if (accept && pattern != null)
        {
            lastPattern = pattern;
            lastBackward = inputBackward;
            Repeat(reverse: false, count);
        }
        else
        {
            RenderMatches([]);
            if (enabled)
            {
                _ = RequestMatchesAsync(lastPattern, RenderMatches);
            }
        }
    }

    private void OnDocumentChanged()
    {
        requestId++;
        cachedRequest = null;
        pendingMoves.Clear();
        refreshTimer.Stop();
        if (!enabled)
        {
            return;
        }
        RenderMatches([]);
        if (IsActive)
        {
            Preview();
        }
        else if (showMatches != null && lastPattern != null)
        {
            refreshTimer.Start();
        }
    }

    private void ApplyPendingMoves(VimSearchMatch[] matches)
    {
        RenderMatches(matches);
        if (editor.CaretOffset == moveOrigin)
        {
            foreach (var move in pendingMoves)
            {
                if (FindOffset(matches, editor.CaretOffset, move.Backward, move.Count) is { } offset)
                {
                    jumpTo(offset);
                }
            }
        }
        pendingMoves.Clear();
    }

    private void RenderMatches(VimSearchMatch[] matches) => showMatches?.Invoke(matches);

    private async Task RequestMatchesAsync(Regex? pattern, Action<VimSearchMatch[]> apply, int delayMilliseconds = 0)
    {
        long request = ++requestId;
        if (pattern == null)
        {
            apply([]);
            return;
        }

        var document = editor.Document;
        var version = document.Version;
        if (delayMilliseconds > 0)
        {
            await Task.Delay(delayMilliseconds);
            if (!IsCurrent())
            {
                return;
            }
        }
        if (cachedRequest is not { } cached || !ReferenceEquals(cached.Version, version) ||
            !ReferenceEquals(cached.Pattern, pattern))
        {
            var snapshot = document.CreateSnapshot();
            cached = new MatchRequest(version, pattern, Task.Run(() => CollectMatches(pattern, snapshot.Text)));
            cachedRequest = cached;
        }

        var matches = await cached.Matches;
        if (IsCurrent())
        {
            apply(matches);
        }

        bool IsCurrent() => enabled && requestId == request &&
            ReferenceEquals(editor.Document, document) && ReferenceEquals(document.Version, version);
    }

    private static Regex? CreatePattern(string text)
    {
        try
        {
            return new Regex(text, RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
                TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static VimSearchMatch[] CollectMatches(Regex pattern, string text)
    {
        try
        {
            return [.. pattern.Matches(text).Select(match => new VimSearchMatch(match.Index, match.Length))];
        }
        catch (RegexMatchTimeoutException)
        {
            return [];
        }
    }

    private static int? FindOffset(VimSearchMatch[] matches, int origin, bool backward, int repeat)
    {
        if (matches.Length == 0)
        {
            return null;
        }
        int index = backward ? Array.FindLastIndex(matches, match => match.Offset < origin)
            : Array.FindIndex(matches, match => match.Offset > origin);
        if (index < 0)
        {
            index = backward ? matches.Length - 1 : 0;
        }
        int shift = (repeat - 1) % matches.Length;
        return matches[(index + (backward ? -shift : shift) + matches.Length) % matches.Length].Offset;
    }
}
