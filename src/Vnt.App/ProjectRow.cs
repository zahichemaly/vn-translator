using Microsoft.UI.Xaml;

namespace Vnt.App;

/// <summary>One project in the list.</summary>
public sealed partial record ProjectRow(string Name, string Engine, string GameDirectory, bool IsActive)
{
    public Visibility ActiveVisibility => IsActive ? Visibility.Visible : Visibility.Collapsed;
}
