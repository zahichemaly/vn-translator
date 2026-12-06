using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Vnt.App.ViewModels;

namespace Vnt.App.Views;

/// <summary>The projects page's cards: a project's card, or the dashed new project card.</summary>
public sealed partial class CardTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Project { get; set; }

    public DataTemplate? NewProject { get; set; }

    protected override DataTemplate SelectTemplateCore(object item) =>
        (item is NewProjectCardViewModel ? NewProject : Project) ?? throw new InvalidOperationException("The card templates are missing.");

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
