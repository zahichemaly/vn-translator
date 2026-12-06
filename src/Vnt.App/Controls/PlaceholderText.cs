using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Vnt.Core.Text;

namespace Vnt.App.Controls;

/// <summary>
/// A TextBlock's text with its <c>{placeholders}</c>, the codes the game needs, shown apart in the accent color:
/// <c>controls:PlaceholderText.Text="{x:Bind Source}"</c> instead of <c>Text</c>.
/// </summary>
public static partial class PlaceholderText
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(PlaceholderText), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element) => element.GetValue(TextProperty) as string;

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBlock block)
        {
            return;
        }

        block.Inlines.Clear();
        Brush? accent = Application.Current.Resources.TryGetValue("AccentTextFillColorPrimaryBrush", out object? found) ? found as Brush : null;
        foreach ((string piece, bool isPlaceholder) in Placeholders.Split(e.NewValue as string ?? ""))
        {
            var run = new Run { Text = piece };
            if (isPlaceholder)
            {
                run.FontWeight = FontWeights.SemiBold;
                if (accent is not null)
                {
                    run.Foreground = accent;
                }
            }

            block.Inlines.Add(run);
        }
    }
}
