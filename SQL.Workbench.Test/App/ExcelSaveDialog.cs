using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;

namespace SqlWorkbench.AppTests;

public sealed partial class WorkbenchSmokeTests
{
    private static Task SaveWorkbookThroughDialogAsync(Window window, string path)
    {
        nint owner = new WindowInteropHelper(window).Handle;
        uint thread = GetCurrentThreadId();
        return Task.Run(async () =>
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                nint dialog = FindOwnedDialog(owner, thread);
                if (dialog != 0 && TrySaveWorkbook(dialog, path))
                {
                    return;
                }

                await Task.Delay(50, timeout.Token);
            }
        });
    }

    private static nint FindOwnedDialog(nint owner, uint thread)
    {
        const uint getOwner = 4;
        nint dialog = 0;
        EnumThreadWindows(thread, (handle, _) =>
        {
            if (GetWindow(handle, getOwner) != owner)
            {
                return true;
            }
            dialog = handle;
            return false;
        }, 0);

        return dialog;
    }

    private static bool TrySaveWorkbook(nint dialog, string path)
    {
        try
        {
            var root = AutomationElement.FromHandle(dialog);
            var filename = FindDialogControl(root, ControlType.Edit, "1001");
            var save = FindDialogControl(root, ControlType.Button, "1");
            if (filename?.GetCurrentPattern(ValuePattern.Pattern) is not ValuePattern value ||
                save?.GetCurrentPattern(InvokePattern.Pattern) is not InvokePattern invoke)
            {
                return false;
            }

            value.SetValue(path);
            invoke.Invoke();
            return true;
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
    }

    private static AutomationElement? FindDialogControl(AutomationElement root, ControlType controlType, string automationId) =>
        root.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, controlType),
            new PropertyCondition(AutomationElement.AutomationIdProperty, automationId)));
}
