using ICSharpCode.AvalonEdit.Highlighting;
using System.Windows.Media;
using SqlWorkbench.Editor;
using SqlWorkbench.QueryEditing;
using Xunit;

namespace SqlWorkbench.AppTests;

public sealed class SqlHighlightingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesReadableBlueColorsForSqlTokens(bool dark)
    {
        var definition = SqlHighlighting.Get(SqlDialectCatalog.Get("Oracle"), dark);
        Color background = ParseColor(dark ? "#171D27" : "#FFFFFF");

        foreach (string name in new[] { "Keyword", "String", "Identifier", "Comment", "Number" })
        {
            var brush = Assert.IsType<SimpleHighlightingBrush>(definition.GetNamedColor(name)!.Foreground);
            Color color = Assert.IsType<SolidColorBrush>(brush.GetBrush(null!)).Color;
            Assert.True(color.B > color.R, $"{name} should use a blue-family color.");
            Assert.True(ContrastRatio(color, background) >= 4.5, $"{name} should remain readable.");
            if (name == "String")
            {
                Assert.Equal(ParseColor(dark ? "#55D4FF" : "#007CB9"), color);
            }
            if (name == "Number")
            {
                Assert.Equal(ParseColor(dark ? "#C0A0FF" : "#6341B5"), color);
            }
        }
    }

    private static Color ParseColor(string value) => (Color)ColorConverter.ConvertFromString(value);

    private static double ContrastRatio(Color first, Color second)
    {
        double firstLuminance = Luminance(first);
        double secondLuminance = Luminance(second);
        return (Math.Max(firstLuminance, secondLuminance) + 0.05) /
            (Math.Min(firstLuminance, secondLuminance) + 0.05);
    }

    private static double Luminance(Color color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
