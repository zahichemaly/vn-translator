using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>What deleting a project did, for the page's notice.</summary>
public sealed record DeletionOutcome(bool Deleted, PageMessage Message);

/// <summary>
/// Deleting a project, from its card or its settings: the question first, then its patch uninstalled and its folder
/// moved to the Recycle Bin.
/// </summary>
internal static class ProjectDeletion
{
    /// <param name="ask">Shows the question; true to delete.</param>
    /// <returns>Null when the user said no.</returns>
    public static async Task<DeletionOutcome?> RunAsync(AppSession session, string name, Func<DeletePlan, Task<bool>>? ask)
    {
        session.RequireIdle();
        DeletePlan plan = await AppSession.ReadAsync(ct => ProjectWorkflow.PlanDeleteAsync(session.Services, name, ct));
        if (ask is null || !await ask(plan))
        {
            return null;
        }

        DeleteResult result = await session.RunAsync(ct => ProjectWorkflow.DeleteAsync(session.Services, name, ct));
        string uninstalled = result.Uninstalled is null ? "" : " Its patch was uninstalled first.";
        if (!result.Deleted)
        {
            return new DeletionOutcome(false, PageMessage.Warning(
                $"{result.Name} was kept: its folder couldn't go to the Recycle Bin.{uninstalled}"
                + (result.Uninstalled is null ? "" : " Install it again on Build and install.")));
        }

        session.CloseProject(result.Name);
        return new DeletionOutcome(true, PageMessage.Success(
            $"Deleted {result.Name}.{uninstalled} Its folder is in the Recycle Bin, if you want it back."));
    }

    /// <summary>The question's text: what goes to the Recycle Bin, and what happens to the game.</summary>
    public static string Describe(DeletePlan plan)
    {
        var lines = new List<string>
        {
            plan.Progress is { } progress
                ? $"Its folder goes to the Recycle Bin, with its translations ({progress.Translated:N0} of {progress.Lines:N0} lines translated):"
                : "Its folder goes to the Recycle Bin:",
            plan.Project.Root,
            "",
        };

        if (plan.PatchInstalled)
        {
            lines.Add(plan.GameFolderFound
                ? "Its patch is uninstalled first, and the game files it replaced are put back."
                : $"Its patch is still installed, but the game folder wasn't found, so the patch can't be uninstalled first: {plan.Project.Config.GameDirectory}");
        }

        lines.Add("The game itself isn't deleted.");
        if (plan.IsActive)
        {
            lines.Add("It's vnt.exe's active project, so no project will be active.");
        }

        return string.Join("\n", lines);
    }
}
