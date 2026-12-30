using System.Windows;
using System.Windows.Controls;

namespace SqlWorkbench.Connections;

internal static class PasswordBinding
{
    public static readonly DependencyProperty PasswordProperty = DependencyProperty.RegisterAttached(
        "Password", typeof(string), typeof(PasswordBinding),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, PasswordChanged));

    public static string GetPassword(DependencyObject target) => (string)target.GetValue(PasswordProperty);

    public static void SetPassword(DependencyObject target, string value) => target.SetValue(PasswordProperty, value);

    private static void PasswordChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not PasswordBox box)
        {
            return;
        }

        box.PasswordChanged -= OnPasswordChanged;
        if (box.Password != (string?)args.NewValue)
        {
            box.Password = (string?)args.NewValue ?? "";
        }
        box.PasswordChanged += OnPasswordChanged;
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs args)
    {
        if (sender is PasswordBox box && GetPassword(box) != box.Password)
        {
            box.SetCurrentValue(PasswordProperty, box.Password);
        }
    }
}
