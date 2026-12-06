using Vnt.Core;

namespace Vnt.App;

/// <summary>
/// The fixes the app has a page for, shown as a button next to the problem. The others are shown in the command
/// line's words until their pages exist.
/// </summary>
internal static class Fixes
{
    /// <summary>The fix button's text; null when the app has no page for the fix yet.</summary>
    public static string? ButtonText(VntFixAction action) => action switch
    {
        VntFixAction.SetGameFolder => "Set the game folder",
        VntFixAction.DetectWrap => "Word-wrap settings",
        VntFixAction.ChooseModel => "Choose the model",
        VntFixAction.SetApiKey => "Add the API key",
        VntFixAction.CreateProject => "New project",
        VntFixAction.ChooseProject => "Projects",
        _ => null,
    };

    /// <summary>The page where the fix is made; null when the app has none yet.</summary>
    public static AppPage? Page(VntFixAction action) => action switch
    {
        VntFixAction.SetGameFolder or VntFixAction.DetectWrap or VntFixAction.ChooseModel => AppPage.ProjectSettings,
        VntFixAction.SetApiKey => AppPage.Settings,
        VntFixAction.CreateProject => AppPage.NewProject,
        VntFixAction.ChooseProject => AppPage.Projects,
        _ => null,
    };
}
