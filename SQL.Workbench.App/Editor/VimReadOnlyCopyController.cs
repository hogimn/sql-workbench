using System.Windows.Input;

namespace SqlWorkbench.Editor;

internal enum VimReadOnlySelectionMode { Character, Line, Block }

internal readonly record struct VimReadOnlyVisualSelection(
    VimReadOnlySelectionMode Mode, int AnchorRow, int AnchorColumn, int Row, int Column);

internal enum VimYankKind { Motion, Line, TextObject, Visual }

internal readonly record struct VimYankRequest(
    VimYankKind Kind, char Command, char TextObject, bool Around, int Count, Key Key, ModifierKeys Modifiers,
    string Character = "");

internal sealed class VimReadOnlyCopyController(
    Func<(int Row, int Column)> getPosition,
    Func<VimYankRequest, VimRegister?> yankMotion,
    Func<VimReadOnlyVisualSelection, VimRegister?> yankVisual,
    Action<VimReadOnlyVisualSelection?> updateSelection,
    Func<string, bool> copyToClipboard,
    VimRegisterStore? sharedRegister = null)
{
    private readonly VimRegisterStore registerStore = sharedRegister ?? new VimRegisterStore();
    private bool pendingYank;
    private int operatorCount = 1;
    private int count;
    private char pendingTextObject;
    private char pendingCharacterCommand;
    private int pendingCharacterCount;
    private bool expectingRegister;
    private bool clipboardRegister;
    private VimReadOnlySelectionMode? visualMode;
    private int anchorRow;
    private int anchorColumn;

    public bool IsVisual => visualMode != null;
    public string RegisterText => registerStore.Register?.Text ?? "";

    public bool HandleKey(Key key, ModifierKeys modifiers)
    {
        if (VimEditorMode.IsEscapeShortcut(key, modifiers) || key == Key.C && modifiers == ModifierKeys.Control)
        {
            ResetCommand();
            ExitVisual();
            return true;
        }

        if (expectingRegister)
        {
            char selectedRegister = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
            if (selectedRegister != '\0' && modifiers is (ModifierKeys.None or ModifierKeys.Shift))
            {
                clipboardRegister = selectedRegister == '+';
                expectingRegister = false;
                return true;
            }
            return false;
        }
        if (pendingCharacterCommand != '\0')
        {
            return false;
        }

        if (key == Key.V && modifiers == ModifierKeys.Control)
        {
            ToggleVisual(VimReadOnlySelectionMode.Block);
            ResetCommand();
            return true;
        }
        if (modifiers == ModifierKeys.Control)
        {
            if (pendingYank && key is Key.F or Key.B or Key.D or Key.U)
            {
                CompleteYank(new VimYankRequest(VimYankKind.Motion, '\0', '\0', false,
                    CombinedCount(), key, modifiers));
                return true;
            }
            if (pendingYank)
            {
                ResetCommand();
                return true;
            }
            if (key is Key.R or Key.Z)
            {
                count = 0;
                return true;
            }
            count = 0;
            return false;
        }
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            ResetCommand();
            return false;
        }

        char command = VimEditorMode.ReadCommand(key, modifiers == ModifierKeys.Shift);
        if (command is >= '1' and <= '9' || command == '0' && count > 0)
        {
            count = Math.Min(9999, count * 10 + command - '0');
            return false;
        }
        if (command == '"' && !pendingYank)
        {
            expectingRegister = true;
            return true;
        }

        int repeat = CombinedCount();
        if (visualMode is { } mode)
        {
            if (command == 'y')
            {
                CompleteVisualYank(mode);
                return true;
            }
            if (command is 'v' or 'V')
            {
                ToggleVisual(command == 'V' ? VimReadOnlySelectionMode.Line : VimReadOnlySelectionMode.Character);
                count = 0;
                return true;
            }
            if (command is '/' or '?')
            {
                ExitVisual();
                ResetCommand();
                return false;
            }
            if (IsEditCommand(command, key))
            {
                count = 0;
                return true;
            }
            count = 0;
            return false;
        }

        if (pendingYank)
        {
            if (pendingTextObject != '\0')
            {
                CompleteYank(new VimYankRequest(VimYankKind.TextObject, '\0', command,
                    pendingTextObject == 'a', repeat, key, modifiers));
                return true;
            }
            if (command is 'i' or 'a')
            {
                operatorCount = repeat;
                count = 0;
                pendingTextObject = command;
                return true;
            }
            if (command is 'f' or 'F' or 't' or 'T')
            {
                pendingCharacterCommand = command;
                pendingCharacterCount = repeat;
                pendingYank = false;
                pendingTextObject = '\0';
                operatorCount = 1;
                count = 0;
                return true;
            }
            if (command == 'y')
            {
                CompleteYank(new VimYankRequest(VimYankKind.Line, 'y', '\0', true, repeat, key, modifiers));
                return true;
            }
            if (IsMotion(command, key))
            {
                CompleteYank(new VimYankRequest(VimYankKind.Motion, command, '\0', false, repeat, key, modifiers));
                return true;
            }
            ResetCommand();
            return true;
        }

        if (command == 'y')
        {
            pendingYank = true;
            operatorCount = Math.Max(1, count);
            count = 0;
            return true;
        }
        if (command == 'Y')
        {
            CompleteYank(new VimYankRequest(VimYankKind.Line, 'y', '\0', true,
                Math.Max(1, count), key, modifiers));
            return true;
        }
        if (command is 'v' or 'V')
        {
            ToggleVisual(command == 'V' ? VimReadOnlySelectionMode.Line : VimReadOnlySelectionMode.Character);
            count = 0;
            return true;
        }
        count = 0;
        return IsEditCommand(command, key);
    }

    public bool HandleCharacterInput(TextCompositionEventArgs e)
    {
        if (pendingCharacterCommand == '\0')
        {
            return false;
        }
        char command = pendingCharacterCommand;
        int repeat = pendingCharacterCount;
        pendingCharacterCommand = '\0';
        pendingCharacterCount = 0;
        e.Handled = true;
        if (e.Text.Length == 0)
        {
            ResetCommand();
            return true;
        }
        CompleteYank(new VimYankRequest(VimYankKind.Motion, command, '\0', false, repeat,
            Key.None, ModifierKeys.None, e.Text));
        return true;
    }

    public void PositionChanged()
    {
        if (visualMode is { } mode)
        {
            var (row, column) = getPosition();
            updateSelection(new VimReadOnlyVisualSelection(mode, anchorRow, anchorColumn, row, column));
        }
    }

    public void CancelSelection()
    {
        ResetCommand();
        ExitVisual();
    }

    private void ToggleVisual(VimReadOnlySelectionMode next)
    {
        if (visualMode == next)
        {
            ExitVisual();
            return;
        }
        var (row, column) = getPosition();
        anchorRow = row;
        anchorColumn = column;
        visualMode = next;
        PositionChanged();
    }

    private void CompleteVisualYank(VimReadOnlySelectionMode mode)
    {
        var (row, column) = getPosition();
        StoreYank(yankVisual(new VimReadOnlyVisualSelection(mode, anchorRow, anchorColumn, row, column)));
        ExitVisual();
    }

    private void CompleteYank(VimYankRequest request) => StoreYank(yankMotion(request));

    private void StoreYank(VimRegister? register)
    {
        if (register is { } yanked)
        {
            registerStore.Register = yanked;
            if (clipboardRegister)
            {
                copyToClipboard(yanked.Text);
            }
        }
        ResetCommand();
    }

    private int CombinedCount() => Math.Min(9999, operatorCount * Math.Max(1, count));

    private void ExitVisual()
    {
        if (visualMode == null)
        {
            return;
        }
        visualMode = null;
        updateSelection(null);
    }

    private void ResetCommand()
    {
        pendingYank = false;
        operatorCount = 1;
        count = 0;
        pendingTextObject = '\0';
        pendingCharacterCommand = '\0';
        pendingCharacterCount = 0;
        expectingRegister = false;
        clipboardRegister = false;
    }

    private static bool IsMotion(char command, Key key) =>
        command is 'h' or 'j' or 'k' or 'l' or 'w' or 'b' or 'e' or '0' or '^' or '$' or 'G' or '%' ||
        key is Key.Home or Key.End or Key.PageDown or Key.PageUp;

    private static bool IsEditCommand(char command, Key key) =>
        command is 'd' or 'c' or 'x' or 's' or 'D' or 'C' or 'p' or 'P' or 'i' or 'I' or 'a' or 'A' or
            'o' or 'O' or 'r' or 'J' or 'u' ||
        key is Key.Back or Key.Delete or Key.Enter or Key.Tab or Key.Insert;
}
