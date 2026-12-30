using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace SqlWorkbench.Appearance;

internal static class WorkbenchTheme
{
    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("WorkbenchCanvas", "#F3F5F8", "#141821"),
        ("WorkbenchSurface", "#FFFFFF", "#1C222D"),
        ("WorkbenchInput", "#FFFFFF", "#171D27"),
        ("WorkbenchBorder", "#DCE2EA", "#364255"),
        ("WorkbenchGridLine", "#E9EDF2", "#2D3747"),
        ("WorkbenchAlternateRow", "#F7F9FC", "#202938"),
        ("WorkbenchHeader", "#F0F3F8", "#293447"),
        ("WorkbenchText", "#182333", "#E8EEF7"),
        ("WorkbenchMutedText", "#46566B", "#A9B9CD"),
        ("WorkbenchTargetText", "#25494A", "#94D6D3"),
        ("WorkbenchSuccessText", "#17603D", "#83D9A7"),
        ("WorkbenchDangerText", "#8E2635", "#FFA4B0"),
        ("WorkbenchSelection", "#CCE4FF", "#2A4E79"),
        ("WorkbenchSearchMatch", "#FFE399", "#685322")
    ];

    public static bool IsDark { get; private set; }

    public static bool WindowsPrefersDarkMode() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "AppsUseLightTheme", 1) is 0;

    public static void Apply(bool dark)
    {
        ApplicationThemeManager.Apply(dark ? ApplicationTheme.Dark : ApplicationTheme.Light, WindowBackdropType.None);
        var resources = Application.Current.Resources;
        foreach (var (key, light, night) in Palette)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            resources[key] = brush;
        }
        IsDark = dark;
    }
}
