using System.Windows.Input;

namespace SqlWorkbench.Help;

internal enum ShortcutAction
{
    Open, Save, SaveAs, Rename, Run, RunWithStats, RunScript, Format, Explain, Complete,
    ToggleDiff, ReverseDiff, ToggleChangedColumns, Sort, Filter, FindExplorerObject, FetchAll, Export
}

internal enum ShortcutScope { Workspace, Editor, Results, Explorer }

internal readonly record struct ShortcutKey(Key Key, ModifierKeys Modifiers)
{
    public ShortcutKey(Key key) : this(key, ModifierKeys.None) { }
    public string Text => new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(Key, Modifiers))!;
}

internal sealed record ShortcutDefinition(ShortcutAction Id, ShortcutScope Scope, string Label, params ShortcutKey[] Defaults);

internal sealed class WorkbenchShortcuts
{
    private static readonly ModifierKeys Ctrl = ModifierKeys.Control;
    private static readonly ModifierKeys CtrlShift = Ctrl | ModifierKeys.Shift;
    internal static readonly IReadOnlyList<ShortcutDefinition> Definitions =
    [
        new(ShortcutAction.Open, ShortcutScope.Workspace, "Open SQL file", new ShortcutKey(Key.O, Ctrl)),
        new(ShortcutAction.Save, ShortcutScope.Workspace, "Save SQL file", new ShortcutKey(Key.S, Ctrl)),
        new(ShortcutAction.SaveAs, ShortcutScope.Workspace, "Save SQL file as", new ShortcutKey(Key.S, CtrlShift)),
        new(ShortcutAction.Rename, ShortcutScope.Workspace, "Rename tab", new ShortcutKey(Key.F2)),
        new(ShortcutAction.Run, ShortcutScope.Workspace, "Run SQL statement", new ShortcutKey(Key.Enter, Ctrl)),
        new(ShortcutAction.RunWithStats, ShortcutScope.Workspace, "Run with execution statistics", new ShortcutKey(Key.Enter, CtrlShift)),
        new(ShortcutAction.RunScript, ShortcutScope.Editor, "Run SQL script", new ShortcutKey(Key.X, ModifierKeys.Alt)),
        new(ShortcutAction.Format, ShortcutScope.Editor, "Format SQL", new ShortcutKey(Key.F, CtrlShift)),
        new(ShortcutAction.Explain, ShortcutScope.Editor, "Show estimated execution plan", new ShortcutKey(Key.F7)),
        new(ShortcutAction.Complete, ShortcutScope.Editor, "Show SQL completions", new ShortcutKey(Key.Space, Ctrl)),
        new(ShortcutAction.ToggleDiff, ShortcutScope.Results, "Toggle Diff mode", new ShortcutKey(Key.D, CtrlShift)),
        new(ShortcutAction.ReverseDiff, ShortcutScope.Results, "Switch comparison direction", new ShortcutKey(Key.R, CtrlShift)),
        new(ShortcutAction.ToggleChangedColumns, ShortcutScope.Results, "Toggle changed columns only", new ShortcutKey(Key.C, CtrlShift)),
        new(ShortcutAction.Sort, ShortcutScope.Results, "Sort by current column", new ShortcutKey(Key.O, CtrlShift)),
        new(ShortcutAction.Filter, ShortcutScope.Results, "Focus result filter", new ShortcutKey(Key.F, CtrlShift)),
        new(ShortcutAction.FindExplorerObject, ShortcutScope.Explorer, "Find table or view", new ShortcutKey(Key.F, CtrlShift)),
        new(ShortcutAction.FetchAll, ShortcutScope.Results, "Fetch all rows", new ShortcutKey(Key.A, CtrlShift)),
        new(ShortcutAction.Export, ShortcutScope.Results, "Export grid to Excel", new ShortcutKey(Key.E, CtrlShift))
    ];

    private static readonly Dictionary<ShortcutAction, ShortcutDefinition> ByAction =
        Definitions.ToDictionary(definition => definition.Id);
    private readonly Dictionary<ShortcutAction, ShortcutKey> overrides = [];
    public static WorkbenchShortcuts Default { get; } = new();

    public static Key EffectiveKey(KeyEventArgs args) => args.Key switch
    {
        Key.System => args.SystemKey,
        Key.ImeProcessed => args.ImeProcessedKey,
        _ => args.Key
    };

    public IReadOnlyList<ShortcutKey> Keys(ShortcutAction action) =>
        overrides.TryGetValue(action, out var key) ? [key] : ByAction[action].Defaults;

    public bool Matches(ShortcutAction action, Key key, ModifierKeys modifiers)
    {
        var input = new ShortcutKey(key, modifiers);
        return overrides.TryGetValue(action, out var assigned)
            ? assigned == input
            : Array.IndexOf(ByAction[action].Defaults, input) >= 0;
    }

    public ShortcutAction? ResolveResult(Key key, ModifierKeys modifiers)
    {
        foreach (var definition in Definitions)
        {
            if (definition.Scope == ShortcutScope.Results && Matches(definition.Id, key, modifiers))
                return definition.Id;
        }
        return null;
    }

    public string Display(ShortcutAction action) => string.Join(" / ", Keys(action).Select(key =>
        key.Key == Key.Enter ? key.Text.Replace("Return", "Enter", StringComparison.Ordinal) : key.Text));

    public void Load(IReadOnlyDictionary<string, string>? saved)
    {
        overrides.Clear();
        if (saved == null)
            return;

        foreach (var definition in Definitions)
        {
            if (!saved.TryGetValue(definition.Id.ToString(), out string? text) || string.IsNullOrWhiteSpace(text))
                continue;
            try
            {
                if (new KeyGestureConverter().ConvertFromInvariantString(text) is KeyGesture gesture)
                {
                    var key = new ShortcutKey(gesture.Key, gesture.Modifiers);
                    if (CanAssign(key))
                        overrides[definition.Id] = key;
                }
            }
            catch (Exception error) when (error is FormatException or ArgumentException or NotSupportedException)
            {
                // Use the built-in binding when a saved gesture cannot be read.
            }
        }
    }

    public Dictionary<string, string> Save() =>
        overrides.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.Text);

    public string? Assign(ShortcutAction action, ShortcutKey key)
    {
        if (!CanAssign(key))
            return "Use a function key or a combination with Ctrl or Alt. F1 and fixed navigation keys are reserved.";
        string? conflict = Conflict(action, [key]);
        if (conflict != null)
            return conflict;
        overrides[action] = key;
        return null;
    }

    public string? Reset(ShortcutAction action)
    {
        string? conflict = Conflict(action, ByAction[action].Defaults);
        if (conflict == null)
            overrides.Remove(action);
        return conflict;
    }

    public void ResetAll() => overrides.Clear();

    private string? Conflict(ShortcutAction action, IReadOnlyList<ShortcutKey> keys)
    {
        var scope = ByAction[action].Scope;
        foreach (var candidate in Definitions)
        {
            if (candidate.Id == action ||
                candidate.Scope != scope && candidate.Scope != ShortcutScope.Workspace && scope != ShortcutScope.Workspace)
                continue;
            if (Keys(candidate.Id).Any(keys.Contains))
                return $"That shortcut is assigned to {candidate.Label}.";
        }
        return null;
    }

    private static bool CanAssign(ShortcutKey key)
    {
        if ((key.Modifiers & ModifierKeys.Windows) != 0 || key.Key is Key.F1 or Key.Escape or Key.Tab or
            Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.None)
            return false;
        if (key.Modifiers == Ctrl && key.Key is Key.W or Key.C or Key.V or Key.X or Key.A or Key.OemPlus or
            Key.OemMinus or Key.Add or Key.Subtract or Key.I or Key.D or Key.U or Key.B or Key.F or Key.R or
            Key.O or Key.OemOpenBrackets)
            return false;
        if (key.Key == Key.OemPlus && key.Modifiers == CtrlShift)
            return false;
        return key.Key is >= Key.F2 and <= Key.F24 || (key.Modifiers & (Ctrl | ModifierKeys.Alt)) != 0;
    }
}
