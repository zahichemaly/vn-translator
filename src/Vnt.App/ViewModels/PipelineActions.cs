using Vnt.Workflows.Pipeline;

namespace Vnt.App.ViewModels;

/// <summary>Pipeline steps more than one page runs.</summary>
internal static class PipelineActions
{
    /// <summary>Writes the files to translate (<c>vnt export</c>): what it wrote, or the error.</summary>
    public static async Task<PageMessage> ExportAsync(AppSession session)
    {
        if (session.Project is not { } project)
        {
            return PageMessage.Warning("Open a project first.");
        }

        try
        {
            ExportOutcome outcome = await session.RunAsync(ct => PipelineWorkflow.ExportAsync(session.Services, project, ct));
            return PageMessage.Success(PipelineText.Lines(PipelineText.Exported(project, outcome)));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            return PageMessage.Error(ex);
        }
    }
}
