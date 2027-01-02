using System.Windows.Documents;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace SqlWorkbench.Editor;

internal sealed class VimEditorMode
{
    private enum Mode { Normal, Insert, Visual, VisualLine, VisualBlock }

    private Mode mode;
    private char pendingOperator;
    private int operatorCount = 1;
    private int count;
    private int visualAnchor;
    private TextViewPosition visualBlockAnchor;
    private int? preferredColumn;
    private readonly VimBufferEdits edits;
    private bool previousOverstrike;
    private bool previousVirtualSpace;
    private char pendingCharacterCommand;
    private char characterOperation;
    private int characterCount;
    private char pendingTextObject;
    private bool resumeInsert;
    private bool expectingRegister;
    private bool useClipboardRegister;
    private BlockInsertSession? blockInsertSession;
    private bool blockInsertUndoGroupOpen;
    private readonly TextEditor editor;
    private readonly Action<string?> showMode;
    private readonly Func<string, bool>? copyToClipboard;
    private readonly Func<string?>? readClipboard;
    private readonly VimJumpList jumps = new();
    private readonly VimSearch search;

    public VimEditorMode(TextEditor editor, Action<string?> showMode, Action<string?>? showSearch = null,
        Action<IReadOnlyList<VimSearchMatch>>? showSearchMatches = null, Func<string, bool>? copyToClipboard = null,
        Func<string?>? readClipboard = null, VimRegisterStore? registerStore = null)
    {
        this.editor = editor;
        edits = new VimBufferEdits(registerStore);
        this.showMode = showMode;
        this.copyToClipboard = copyToClipboard;
        this.readClipboard = readClipboard;
        search = new VimSearch(editor, MoveTo, JumpTo, showSearch, showSearchMatches);
    }

    private TextDocument Document => editor.Document;
    private int Caret => editor.CaretOffset;

    public bool IsEnabled { get; private set; }
    public bool IsNormal => IsEnabled && mode == Mode.Normal;
    public bool HandlesTextInput => IsEnabled && mode != Mode.Insert;
    public bool IsSearching => search.IsActive;
    private bool IsVisual => mode is Mode.Visual or Mode.VisualLine or Mode.VisualBlock;

    public int TakeCount()
    {
        int repeat = count;
        ResetCommand();
        return Math.Max(1, repeat);
    }

    public static bool IsEscapeShortcut(Key key, ModifierKeys modifiers) =>
        (key == Key.Escape && modifiers == ModifierKeys.None) ||
        (key == Key.OemOpenBrackets && modifiers == ModifierKeys.Control);

    public void SetEnabled(bool enabled)
    {
        if (enabled == IsEnabled)
        {
            return;
        }

        if (enabled)
        {
            previousOverstrike = editor.TextArea.OverstrikeMode;
        }
        else if (IsVisual)
        {
            MoveTo(Caret);
        }
        IsEnabled = enabled;
        resumeInsert = false;
        SetMode(Mode.Normal);
        search.SetEnabled(enabled);
    }

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (key is Key.LeftShift or Key.RightShift)
        {
            return false;
        }
        if (IsSearching)
        {
            bool searchHandled = search.HandleKey(key, modifiers);
            ResumeInsertAfterCommand();
            return searchHandled;
        }

        if (IsEnabled && key == Key.O && modifiers == ModifierKeys.Control && mode == Mode.Insert)
        {
            var line = LineAt(Caret);
            if (Caret == line.EndOffset && line.Length > 0)
            {
                MoveTo(LastCaret(line));
            }
            resumeInsert = true;
            SetMode(Mode.Normal);
            return true;
        }

        if (HandlesTextInput && pendingCharacterCommand == '\0' &&
            modifiers is (ModifierKeys.None or ModifierKeys.Shift) && TrySelectRegister(ReadCommand(key, modifiers == ModifierKeys.Shift)))
        {
            return true;
        }

        bool handled = HandleCommand(key, modifiers);
        ClearClipboardRegisterAfterCommand();
        if (handled)
        {
            ResumeInsertAfterCommand();
        }
        return handled;
    }

    public void ReturnToNormalMode()
    {
        if (IsEnabled)
        {
            HandleKey(Key.Escape, ModifierKeys.None);
        }
    }

    private bool TrySelectRegister(char command)
    {
        if (expectingRegister && command != '\0')
        {
            expectingRegister = false;
            useClipboardRegister = command == '+';
            return true;
        }
        if (command == '"' && pendingOperator == '\0')
        {
            expectingRegister = true;
            useClipboardRegister = false;
            return true;
        }
        return false;
    }

    private void ClearClipboardRegisterAfterCommand()
    {
        if (pendingOperator == '\0' && pendingCharacterCommand == '\0' && count == 0)
        {
            useClipboardRegister = false;
        }
    }

    private bool HandleCommand(Key key, ModifierKeys modifiers)
    {
        if (!IsEnabled)
        {
            return false;
        }

        bool cancelVimCommand = key == Key.C && modifiers == ModifierKeys.Control;
        if (IsEscapeShortcut(key, modifiers) || cancelVimCommand)
        {
            bool returnToInsert = !cancelVimCommand && resumeInsert && IsVisual;
            resumeInsert = false;
            if (cancelVimCommand)
            {
                MoveTo(Caret);
            }
            else if (mode == Mode.Insert && Caret > LineAt(Caret).Offset)
            {
                MoveTo(Step(Caret, LogicalDirection.Backward));
            }
            else if (IsVisual)
            {
                MoveTo(Caret);
            }

            SetMode(returnToInsert ? Mode.Insert : Mode.Normal);
            return true;
        }

        if (mode == Mode.Insert)
        {
            return false;
        }

        if (modifiers == ModifierKeys.Control)
        {
            return HandleControlCommand(key);
        }

        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false;
        }
        if (pendingCharacterCommand != '\0')
        {
            return false;
        }

        char command = ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (command is >= '0' and <= '9' && (command != '0' || count > 0))
        {
            count = Math.Min(9999, count * 10 + command - '0');
            return true;
        }

        bool hasCount = count > 0 || operatorCount > 1;
        int repeat = Math.Min(9999, Math.Max(1, count) * operatorCount);
        char operation = pendingOperator;
        char textObject = pendingTextObject;
        ResetCommand();
        if (command is not ('j' or 'k'))
        {
            preferredColumn = null;
        }

        if (operation == 'g')
        {
            return command == 'g' && ApplyMotion('G', hasCount ? repeat : 1, true, '\0');
        }

        if (operation is 'd' or 'c' or 'y')
        {
            return HandleOperator(command, operation, textObject, repeat, hasCount);
        }

        return (IsVisual && HandleVisualEdit(command, repeat)) ||
            ApplyMotion(command, repeat, hasCount, '\0') || HandleNormalCommand(key, command, repeat);
    }

    private bool HandleControlCommand(Key key)
    {
        if (key == Key.V)
        {
            ToggleVisualMode(Mode.VisualBlock);
            return true;
        }
        if (key is Key.O or Key.I)
        {
            int distance = Math.Max(1, count);
            ResetCommand();
            if (jumps.Navigate(Document, Caret, key == Key.O ? -distance : distance) is { } target)
            {
                MoveForMotion(target);
            }
            return true;
        }
        if (key == Key.R)
        {
            ResetCommand();
            editor.Redo();
            return true;
        }
        if (key is Key.F or Key.B or Key.D or Key.U)
        {
            ResetCommand();
            var view = editor.TextArea.TextView;
            int page = view.VisualLinesValid ? Math.Max(1, view.VisualLines.Count - 1) : 1;
            int lines = key is Key.D or Key.U ? Math.Max(1, page / 2) : page;
            return ApplyMotion(key is Key.F or Key.D ? 'j' : 'k', lines, true, '\0');
        }
        return false;
    }

    private bool HandleOperator(char command, char operation, char textObject, int repeat, bool hasCount)
    {
        if (textObject != '\0')
        {
            if (VimTextObjects.Find(Document, Caret, command, textObject == 'a', repeat) is { } range)
            {
                EditCharacters(range.Start, range.End, operation);
            }
            return true;
        }
        if (command is 'i' or 'a')
        {
            pendingOperator = operation;
            pendingTextObject = command;
            operatorCount = repeat;
            return true;
        }
        if (command == operation)
        {
            EditLines(LineAt(Caret), LineAtNumber(LineAt(Caret).LineNumber + repeat - 1), operation);
            return true;
        }
        if (command is 'f' or 'F' or 't' or 'T')
        {
            WaitForCharacter(command, operation, repeat);
            return true;
        }
        return ApplyMotion(command, repeat, hasCount, operation);
    }

    private bool HandleVisualEdit(char command, int repeat)
    {
        if (mode == Mode.VisualBlock)
        {
            return HandleVisualBlockEdit(command);
        }
        if (command is not ('d' or 'x' or 'y' or 'Y' or 'c' or 'p' or 'P'))
        {
            return false;
        }

        int start = Math.Min(visualAnchor, Caret);
        int end = Math.Max(visualAnchor, Caret);
        bool linewise = mode == Mode.VisualLine;
        var first = LineAt(start);
        var last = LineAt(end);
        if (command is 'p' or 'P')
        {
            int from = linewise ? first.Offset : start;
            int to = linewise ? last.EndOffset : Step(end, LogicalDirection.Forward);
            if (GetPasteRegister() is { } content)
            {
                edits.PasteOver(Document, from, to, content, linewise, preserveRegister: command == 'P', repeat);
                MoveTo(from);
                SetMode(Mode.Normal);
            }
        }
        else if (linewise || command == 'Y')
        {
            EditLines(first, last, command switch { 'x' => 'd', 'Y' => 'y', _ => command });
        }
        else
        {
            EditCharacters(start, Step(end, LogicalDirection.Forward), command == 'x' ? 'd' : command);
        }
        return true;
    }

    private bool HandleVisualBlockEdit(char command)
    {
        if (command is not ('d' or 'x' or 'y' or 'c' or 'I' or 'A' or 'p' or 'P'))
        {
            return false;
        }
        if (editor.TextArea.Selection is not RectangleSelection selection)
        {
            MoveTo(Caret);
            SetMode(Mode.Normal);
            return true;
        }

        var bounds = GetVisualBlockBounds(selection);
        if (command is 'I' or 'A')
        {
            BeginBlockInsert(bounds, append: command == 'A');
            return true;
        }
        if (command is 'd' or 'x' or 'y' or 'c')
        {
            string selectedText = selection.GetText();
            if (useClipboardRegister && selectedText.Length > 0 && copyToClipboard?.Invoke(selectedText) != true)
            {
                return true;
            }

            edits.EditBlock(selection, command == 'x' ? 'd' : command);
            if (command == 'c')
            {
                BeginBlockInsert(bounds, append: false);
            }
            else
            {
                MoveTo(OffsetAtVisualColumn(LineAtNumber(bounds.FirstLine), bounds.LeftColumn, pad: false));
                SetMode(Mode.Normal);
            }
            return true;
        }

        if (GetPasteRegister() is { } content)
        {
            edits.PasteOverBlock(selection, content, preserveRegister: command == 'P');
            MoveTo(OffsetAtVisualColumn(LineAtNumber(bounds.FirstLine), bounds.LeftColumn, pad: false));
            SetMode(Mode.Normal);
        }
        return true;
    }

    private void BeginBlockInsert(VisualBlockBounds bounds, bool append)
    {
        int column = append ? bounds.RightColumn + 1 : bounds.LeftColumn;
        int offset = OffsetAtVisualColumn(LineAtNumber(bounds.FirstLine), column, pad: true);
        MoveTo(offset);
        SetMode(Mode.Insert);
        var firstLine = LineAtNumber(bounds.FirstLine);
        blockInsertSession = new BlockInsertSession(bounds.FirstLine, bounds.LastLine, column,
            Document.GetText(firstLine.Offset, firstLine.Length), Document.LineCount);
        Document.UndoStack.StartUndoGroup();
        blockInsertUndoGroupOpen = true;
    }

    private void CompleteBlockInsert(BlockInsertSession session)
    {
        if (Document.LineCount != session.LineCount || session.LastLine > Document.LineCount)
        {
            return;
        }

        var top = LineAtNumber(session.FirstLine);
        string current = Document.GetText(top.Offset, top.Length);
        string inserted = FindInsertedText(session.OriginalTopLine, current);
        if (inserted.Length == 0)
        {
            return;
        }

        using (Document.RunUpdate())
        {
            for (int lineNumber = session.LastLine; lineNumber > session.FirstLine; lineNumber--)
            {
                int offset = OffsetAtVisualColumn(LineAtNumber(lineNumber), session.VisualColumn, pad: true);
                Document.Insert(offset, inserted);
            }
        }
    }

    private static string FindInsertedText(string before, string after)
    {
        int prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix &&
            before[before.Length - suffix - 1] == after[after.Length - suffix - 1])
        {
            suffix++;
        }
        return after.Substring(prefix, after.Length - prefix - suffix);
    }

    private static VisualBlockBounds GetVisualBlockBounds(RectangleSelection selection)
    {
        TextViewPosition start = selection.StartPosition;
        TextViewPosition end = selection.EndPosition;
        int startColumn = start.VisualColumn >= 0 ? start.VisualColumn : start.Column - 1;
        int endColumn = end.VisualColumn >= 0 ? end.VisualColumn : end.Column - 1;
        int leftColumn = Math.Min(startColumn, endColumn);
        int rightColumn = Math.Max(leftColumn, Math.Max(startColumn, endColumn) - 1);
        return new VisualBlockBounds(Math.Min(start.Line, end.Line), Math.Max(start.Line, end.Line),
            leftColumn, rightColumn);
    }

    private int OffsetAtVisualColumn(DocumentLine line, int visualColumn, bool pad)
    {
        int column = 0;
        int offset = line.Offset;
        int target = Math.Max(0, visualColumn);
        while (offset < line.EndOffset && column < target)
        {
            char character = Document.GetCharAt(offset);
            int width = character == '\t'
                ? Math.Max(1, editor.Options.IndentationSize - column % editor.Options.IndentationSize)
                : 1;
            if (column + width > target)
            {
                if (!pad)
                {
                    return offset;
                }

                int spacesBefore = target - column;
                int spacesAfter = width - spacesBefore;
                Document.Replace(offset, 1, new string(' ', spacesBefore + spacesAfter));
                return offset + spacesBefore;
            }
            column += width;
            offset++;
        }

        if (pad && column < target)
        {
            int padding = target - column;
            int insertionOffset = line.EndOffset;
            Document.Insert(insertionOffset, new string(' ', padding));
            return insertionOffset + padding;
        }
        return offset;
    }

    private readonly record struct VisualBlockBounds(int FirstLine, int LastLine, int LeftColumn, int RightColumn);

    private readonly record struct BlockInsertSession(
        int FirstLine, int LastLine, int VisualColumn, string OriginalTopLine, int LineCount);

    private bool HandleNormalCommand(Key key, char command, int repeat)
    {
        if (IsVisual && command is not ('v' or 'V' or 'f' or 'F' or 't' or 'T' or 'g' or '/' or '?' or 'n' or 'N'))
        {
            return true;
        }
        switch (command)
        {
            case 'g':
            case 'd':
            case 'c':
            case 'y':
                pendingOperator = command;
                operatorCount = repeat;
                return true;
            case 'f':
            case 'F':
            case 't':
            case 'T':
            case 'r':
                WaitForCharacter(command, '\0', repeat);
                return true;
            case 'v':
            case 'V':
                ToggleVisualMode(command == 'V' ? Mode.VisualLine : Mode.Visual);
                return true;
            case 'i':
            case 'I':
            case 'a':
            case 'A':
                var line = LineAt(Caret);
                MoveTo(command switch
                {
                    'I' => FirstNonBlank(line),
                    'a' => Math.Min(Step(Caret, LogicalDirection.Forward), line.EndOffset),
                    'A' => line.EndOffset,
                    _ => Caret
                });
                SetMode(Mode.Insert);
                return true;
            case 'o':
            case 'O':
                var current = LineAt(Caret);
                var newline = NewLine(current);
                int offset = command == 'o' ? current.EndOffset : current.Offset;
                Document.Insert(offset, newline);
                MoveTo(command == 'o' ? offset + newline.Length : offset);
                SetMode(Mode.Insert);
                return true;
            case 'x':
            case 's':
                int end = Caret;
                for (int i = 0; i < repeat && end < LineAt(Caret).EndOffset; i++)
                {
                    end = Step(end, LogicalDirection.Forward);
                }
                EditCharacters(Caret, end, command == 's' ? 'c' : 'd');
                return true;
            case 'D':
            case 'C':
                EditCharacters(Caret, LineAt(Caret).EndOffset, char.ToLowerInvariant(command));
                return true;
            case 'Y':
                EditLines(LineAt(Caret), LineAtNumber(LineAt(Caret).LineNumber + repeat - 1), 'y');
                return true;
            case 'J':
                MoveTo(VimBufferEdits.JoinLines(Document, Caret, Math.Max(2, repeat)));
                return true;
            case 'p':
            case 'P':
                if (GetPasteRegister() is { } content)
                {
                    if (content.Blockwise)
                    {
                        PasteBlock(content, before: command == 'P');
                    }
                    else
                    {
                        MoveTo(VimBufferEdits.Paste(Document, Caret, content, before: command == 'P', repeat));
                    }
                }
                return true;
            case 'u':
                for (int i = 0; i < repeat && editor.CanUndo; i++)
                {
                    editor.Undo();
                }
                return true;
            case '/':
            case '?':
                if (IsVisual)
                {
                    MoveTo(Caret);
                    SetMode(Mode.Normal);
                }
                search.Begin(command == '?', repeat);
                return true;
            case 'n':
            case 'N':
                search.Repeat(command == 'N', repeat);
                return true;
            default:
                return key is Key.Back or Key.Delete or Key.Enter or Key.Tab or Key.Insert;
        }
    }

    public void HandleText(string text)
    {
        if (IsSearching)
        {
            search.Append(text);
            return;
        }

        HandleCommandText(text);
        ClearClipboardRegisterAfterCommand();
        ResumeInsertAfterCommand();
    }

    private void HandleCommandText(string text)
    {
        char command = pendingCharacterCommand;
        pendingCharacterCommand = '\0';
        if (command == '\0' || text.Length != 1)
        {
            return;
        }

        var line = LineAt(Caret);
        if (command == 'r')
        {
            int start = Caret;
            int end = start;
            for (int i = 0; i < characterCount; i++)
            {
                if (end >= line.EndOffset)
                {
                    return;
                }
                end = Step(end, LogicalDirection.Forward);
            }
            Document.Replace(start, end - start, new string(text[0], characterCount));
            MoveTo(start + characterCount - 1);
            return;
        }

        bool forward = command is 'f' or 't';
        int target = Caret;
        for (int i = 0; i < characterCount; i++)
        {
            do
            {
                target += forward ? 1 : -1;
                if (target < line.Offset || target >= line.EndOffset)
                {
                    return;
                }
            } while (Document.GetCharAt(target) != text[0]);
        }

        if (command is 't' or 'T')
        {
            target = Step(target, forward ? LogicalDirection.Backward : LogicalDirection.Forward);
        }
        if (characterOperation != '\0')
        {
            EditCharacters(Math.Min(Caret, target), forward ? Step(target, LogicalDirection.Forward) : Caret, characterOperation);
        }
        else
        {
            MoveForMotion(target);
        }
    }

    private void WaitForCharacter(char command, char operation, int repeat)
    {
        pendingCharacterCommand = command;
        characterOperation = operation;
        characterCount = repeat;
    }

    internal static char ReadCommand(Key key, bool shift) => key switch
    {
        >= Key.A and <= Key.Z => (char)((shift ? 'A' : 'a') + (key - Key.A)),
        >= Key.D0 and <= Key.D9 when !shift => (char)('0' + (key - Key.D0)),
        Key.D4 when shift => '$',
        Key.D6 when shift => '^',
        Key.D5 when shift => '%',
        Key.D9 when shift => '(',
        Key.D0 when shift => ')',
        Key.OemOpenBrackets => shift ? '{' : '[',
        Key.OemCloseBrackets => shift ? '}' : ']',
        Key.OemQuotes => shift ? '"' : '\'',
        Key.OemComma when shift => '<',
        Key.OemPeriod when shift => '>',
        Key.Oem5 when shift => '|',
        Key.OemPlus when !shift => '=',
        Key.OemPlus when shift => '+',
        Key.Add => '+',
        Key.OemQuestion => shift ? '?' : '/',
        Key.Left => 'h',
        Key.Right => 'l',
        Key.Down => 'j',
        Key.Up => 'k',
        _ => '\0'
    };

    private bool ApplyMotion(char motion, int repeat, bool hasCount, char operation)
    {
        var line = LineAt(Caret);
        int target;
        switch (motion)
        {
            case 'h':
            case 'l':
                target = Caret;
                for (int i = 0; i < repeat; i++)
                {
                    target = motion == 'h'
                        ? Math.Max(line.Offset, Step(target, LogicalDirection.Backward))
                        : Math.Min(operation == '\0' ? LastCaret(line) : line.EndOffset, Step(target, LogicalDirection.Forward));
                }
                break;
            case 'j':
            case 'k':
            case 'G':
                var next = motion == 'G' ? LineAtNumber(hasCount ? repeat : Document.LineCount)
                    : LineAtNumber(line.LineNumber + (motion == 'j' ? repeat : -repeat));
                if (operation != '\0')
                {
                    EditLines(LineAtNumber(Math.Min(line.LineNumber, next.LineNumber)),
                        LineAtNumber(Math.Max(line.LineNumber, next.LineNumber)), operation);
                    return true;
                }
                if (motion == 'G')
                {
                    target = FirstNonBlank(next);
                }
                else
                {
                    preferredColumn ??= Caret - line.Offset;
                    target = Math.Min(next.Offset + preferredColumn.Value, LastCaret(next));
                }
                break;
            case 'w':
            case 'b':
            case 'e':
                target = Caret;
                for (int i = 0; i < repeat; i++)
                {
                    if (motion == 'w' && operation == 'c' && i == repeat - 1 &&
                        target < Document.TextLength && !char.IsWhiteSpace(Document.GetCharAt(target)))
                    {
                        target = NextWordBoundary(target);
                    }
                    else if (motion == 'e')
                    {
                        target = VimTextObjects.WordEnd(Document, target);
                    }
                    else
                    {
                        var direction = motion == 'b' ? LogicalDirection.Backward : LogicalDirection.Forward;
                        int nextWord = TextUtilities.GetNextCaretPosition(Document, target, direction, CaretPositioningMode.WordStartOrSymbol);
                        int destination = nextWord >= 0 ? nextWord : motion == 'b' ? 0 : Document.TextLength;
                        int lineEnd = LineAt(target).EndOffset;
                        target = motion == 'w' && operation != '\0' && i == repeat - 1
                            ? Math.Min(destination, lineEnd) : destination;
                    }
                }
                if (operation == '\0' && target == Document.TextLength)
                {
                    target = LastCaret(LineAt(target));
                }
                break;
            case '0':
                target = line.Offset;
                break;
            case '^':
                target = FirstNonBlank(line);
                break;
            case '$':
                var endLine = LineAtNumber(line.LineNumber + repeat - 1);
                target = operation == '\0' ? LastCaret(endLine) : endLine.EndOffset;
                break;
            case '%':
                target = VimTextObjects.FindMatchingBracket(Document, Caret) ?? Caret;
                if (target == Caret)
                {
                    return true;
                }
                if (operation != '\0')
                {
                    EditCharacters(Math.Min(Caret, target), Step(Math.Max(Caret, target), LogicalDirection.Forward), operation);
                    return true;
                }
                break;
            default:
                return false;
        }

        if (operation != '\0')
        {
            if (motion == 'e')
            {
                target = Step(target, LogicalDirection.Forward);
            }
            EditCharacters(Math.Min(Caret, target), Math.Max(Caret, target), operation);
        }
        else if (motion is 'G' or '%')
        {
            JumpTo(target);
        }
        else
        {
            MoveForMotion(target);
        }

        return true;
    }

    private int NextWordBoundary(int start)
    {
        int boundary = TextUtilities.GetNextCaretPosition(Document, start, LogicalDirection.Forward,
            CaretPositioningMode.WordBorderOrSymbol);
        return boundary < 0 ? LineAt(start).EndOffset : Math.Min(boundary, LineAt(start).EndOffset);
    }

    private void EditCharacters(int start, int end, char operation)
    {
        if (useClipboardRegister && start < end && copyToClipboard?.Invoke(Document.GetText(start, end - start)) != true)
        {
            return;
        }
        edits.EditCharacters(Document, start, end, operation);
        MoveTo(operation == 'd' ? Math.Min(start, LastCaret(LineAt(start))) : start);
        SetMode(operation == 'c' ? Mode.Insert : Mode.Normal);
    }

    private void EditLines(DocumentLine first, DocumentLine last, char operation)
    {
        if (useClipboardRegister)
        {
            string text = Document.GetText(first.Offset, last.Offset + last.TotalLength - first.Offset);
            if (copyToClipboard?.Invoke(last.DelimiterLength == 0 ? text + NewLine(last) : text) != true)
            {
                return;
            }
        }
        MoveTo(edits.EditLines(Document, first, last, operation));
        SetMode(operation == 'c' ? Mode.Insert : Mode.Normal);
    }
    private void JumpTo(int offset)
    {
        if (offset != Caret)
        {
            jumps.RecordJump(Document, Caret);
            MoveForMotion(offset);
        }
    }

    private VimRegister? GetPasteRegister()
    {
        if (!useClipboardRegister)
        {
            return edits.Register;
        }

        return readClipboard?.Invoke() is { Length: > 0 } text ? VimRegister.FromClipboard(text) : null;
    }

    private void ToggleVisualMode(Mode selectionMode)
    {
        if (mode == selectionMode)
        {
            MoveTo(Caret);
            SetMode(Mode.Normal);
            return;
        }
        if (selectionMode == Mode.VisualBlock)
        {
            visualBlockAnchor = editor.TextArea.Caret.Position;
        }
        else
        {
            visualAnchor = Caret;
        }
        SetMode(selectionMode);
        MoveForMotion(Caret);
    }

    private void MoveForMotion(int offset)
    {
        if (!IsVisual)
        {
            MoveTo(offset);
            return;
        }
        editor.CaretOffset = offset;
        if (mode == Mode.VisualBlock)
        {
            TextViewPosition current = editor.TextArea.Caret.Position;
            int anchorColumn = VisualColumn(visualBlockAnchor);
            int currentColumn = VisualColumn(current);
            int firstLine = Math.Min(visualBlockAnchor.Line, current.Line);
            int lastLine = Math.Max(visualBlockAnchor.Line, current.Line);
            int leftColumn = Math.Min(anchorColumn, currentColumn);
            int rightColumn = Math.Max(anchorColumn, currentColumn) + 1;
            var blockSelection = new RectangleSelection(editor.TextArea,
                PositionAtVisualColumn(firstLine, leftColumn),
                PositionAtVisualColumn(lastLine, rightColumn));
            editor.TextArea.Selection = blockSelection;
            editor.CaretOffset = offset;
            editor.TextArea.Caret.BringCaretToView();
            return;
        }

        int start = Math.Min(visualAnchor, offset);
        int end = Math.Max(visualAnchor, offset);
        if (mode == Mode.VisualLine)
        {
            start = LineAt(start).Offset;
            var last = LineAt(end);
            end = last.Offset + last.TotalLength;
        }
        else
        {
            end = Step(end, LogicalDirection.Forward);
        }
        editor.TextArea.Selection = ICSharpCode.AvalonEdit.Editing.Selection.Create(editor.TextArea,
            offset < visualAnchor ? end : start, offset < visualAnchor ? start : end);
        editor.TextArea.Caret.BringCaretToView();
    }

    private int VisualColumn(TextViewPosition position) =>
        position.VisualColumn >= 0 ? position.VisualColumn : position.Column - 1;

    private TextViewPosition PositionAtVisualColumn(int lineNumber, int visualColumn)
    {
        var line = LineAtNumber(lineNumber);
        int offset = line.Offset;
        int column = 0;
        while (offset < line.EndOffset && column < visualColumn)
        {
            char character = Document.GetCharAt(offset);
            int width = character == '\t'
                ? Math.Max(1, editor.Options.IndentationSize - column % editor.Options.IndentationSize)
                : 1;
            if (column + width > visualColumn)
            {
                break;
            }
            column += width;
            offset++;
        }
        return new TextViewPosition(lineNumber, offset - line.Offset + 1, visualColumn);
    }
    private void ResumeInsertAfterCommand()
    {
        if (resumeInsert && !IsVisual && !IsSearching && pendingOperator == '\0' && pendingCharacterCommand == '\0' && count == 0)
        {
            resumeInsert = false;
            SetMode(Mode.Insert);
        }
    }

    private void SetMode(Mode next)
    {
        if (mode != Mode.VisualBlock && next == Mode.VisualBlock)
        {
            previousVirtualSpace = editor.Options.EnableVirtualSpace;
            editor.Options.EnableVirtualSpace = true;
        }
        else if (mode == Mode.VisualBlock && next != Mode.VisualBlock)
        {
            editor.Options.EnableVirtualSpace = previousVirtualSpace;
        }
        if (mode == Mode.Insert && next != Mode.Insert && !resumeInsert && blockInsertSession is { } session)
        {
            try
            {
                CompleteBlockInsert(session);
            }
            finally
            {
                if (blockInsertUndoGroupOpen)
                {
                    Document.UndoStack.EndUndoGroup();
                    blockInsertUndoGroupOpen = false;
                }
                blockInsertSession = null;
            }
        }
        mode = next;
        ResetCommand();
        expectingRegister = false;
        useClipboardRegister = false;
        pendingCharacterCommand = '\0';
        preferredColumn = null;
        editor.TextArea.OverstrikeMode = IsEnabled ? mode != Mode.Insert : previousOverstrike;
        showMode(IsEnabled ? mode switch
        {
            Mode.Insert => "Vim: INSERT",
            Mode.Visual => "Vim: VISUAL",
            Mode.VisualLine => "Vim: VISUAL LINE",
            Mode.VisualBlock => "Vim: VISUAL BLOCK",
            _ => "Vim: NORMAL"
        } : null);
    }

    private void PasteBlock(VimRegister content, bool before)
    {
        string[] rows = content.Text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        int startLine = LineAt(Caret).LineNumber;
        int startColumn = editor.TextArea.Caret.Position.VisualColumn;
        if (startColumn < 0)
        {
            startColumn = Caret - LineAt(Caret).Offset;
        }
        if (!before)
        {
            var currentLine = LineAt(Caret);
            if (Caret < currentLine.EndOffset)
            {
                char current = Document.GetCharAt(Caret);
                startColumn += current == '\t'
                    ? Math.Max(1, editor.Options.IndentationSize - startColumn % editor.Options.IndentationSize)
                    : 1;
            }
        }

        int lastLine = startLine + rows.Length - 1;
        Document.UndoStack.StartUndoGroup();
        try
        {
            while (Document.LineCount < lastLine)
            {
                Document.Insert(Document.TextLength, NewLine(LineAtNumber(Document.LineCount)));
            }
            for (int row = rows.Length - 1; row >= 0; row--)
            {
                var line = LineAtNumber(startLine + row);
                int offset = OffsetAtVisualColumn(line, startColumn, pad: true);
                Document.Insert(offset, rows[row]);
            }
            MoveTo(OffsetAtVisualColumn(LineAtNumber(startLine), startColumn, pad: false));
        }
        finally
        {
            Document.UndoStack.EndUndoGroup();
        }
    }

    private void ResetCommand()
    {
        pendingOperator = '\0';
        pendingTextObject = '\0';
        operatorCount = 1;
        count = 0;
    }

    private DocumentLine LineAt(int offset) => Document.GetLineByOffset(offset);
    private DocumentLine LineAtNumber(int line) => Document.GetLineByNumber(Math.Clamp(line, 1, Document.LineCount));
    private int Step(int offset, LogicalDirection direction) => VimTextObjects.Step(Document, offset, direction);
    private int LastCaret(DocumentLine line) => line.Length == 0 ? line.Offset : Step(line.EndOffset, LogicalDirection.Backward);
    private string NewLine(DocumentLine line) => TextUtilities.GetNewLineFromDocument(Document, line.LineNumber);
    private int FirstNonBlank(DocumentLine line)
    {
        int offset = line.Offset;
        while (offset < LastCaret(line) && char.IsWhiteSpace(Document.GetCharAt(offset)))
        {
            offset++;
        }
        return offset;
    }

    private void MoveTo(int offset)
    {
        editor.Select(offset, 0);
        editor.CaretOffset = offset;
        editor.TextArea.Caret.BringCaretToView();
    }
}
