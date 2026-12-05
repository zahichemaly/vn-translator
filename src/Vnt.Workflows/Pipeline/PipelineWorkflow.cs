using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Translation;

namespace Vnt.Workflows.Pipeline;

/// <summary>What exporting did.</summary>
/// <param name="CreatedPrompt">prompt.md, the translation brief, was created from the template.</param>
public sealed record ExportOutcome(ExportResult Result, bool CreatedPrompt);

/// <summary>The cases of the test patch, from test-run.json.</summary>
/// <param name="Created">test-run.json was created with the default cases just now.</param>
public sealed record TestRun(IReadOnlyList<TestCase> Cases, bool Created);

/// <summary>
/// The pipeline steps whose work is in Vnt.Core: inspect, export, import, status, validate, repack, install and
/// uninstall, each with what it needs from the services.
/// </summary>
public static class PipelineWorkflow
{
    /// <summary><c>vnt inspect</c>: the game's archives, encryption and script formats.</summary>
    public static async Task<InspectionReport> InspectAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        IEngine engine = services.Engines.Get(project.Config.Engine);
        string gameDirectory = project.RequireGameDirectory();
        return await engine.InspectAsync(gameDirectory, project.Config.PatchFileName, project.Root, cancellationToken);
    }

    /// <summary><c>vnt export</c>: the translation files, and prompt.md the first time.</summary>
    public static async Task<ExportOutcome> ExportAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        ExportResult result = await Exporter.RunAsync(project, cancellationToken);
        bool created = await GoldenPrompt.EnsureAsync(project.Root, services.Paths.ToolDirectory, cancellationToken);
        return new ExportOutcome(result, created);
    }

    /// <summary><c>vnt import</c>: reads the translation files back.</summary>
    public static Task<ImportResult> ImportAsync(Project project, CancellationToken cancellationToken) =>
        Importer.RunAsync(project, cancellationToken);

    /// <summary><c>vnt status</c>: progress per script.</summary>
    public static Task<StatusResult> StatusAsync(Project project, CancellationToken cancellationToken) =>
        StatusReporter.RunAsync(project, cancellationToken);

    /// <summary><c>vnt validate</c>: problems in the translations.</summary>
    public static Task<ValidationResult> ValidateAsync(VntServices services, Project project, CancellationToken cancellationToken) =>
        new Validator(services.Engines).RunAsync(project, cancellationToken);

    /// <summary>The test patch's cases, creating test-run.json with the default ones the first time.</summary>
    public static async Task<TestRun> LoadTestRunAsync(VntServices services, Project project, CancellationToken cancellationToken)
    {
        bool created = await TestRunFile.EnsureAsync(project.Root, services.Paths.ToolDirectory, cancellationToken);
        TestRunFile file = await TestRunFile.ReadAsync(project.Root, cancellationToken);
        return new TestRun(file.Cases, created);
    }

    /// <summary><c>vnt repack</c>: the patch, a test patch or a word-wrap test patch.</summary>
    public static Task<RepackResult> RepackAsync(
        VntServices services, Project project, RepackOptions options, CancellationToken cancellationToken) =>
        new Repacker(services.Engines).RunAsync(project, options, cancellationToken);

    /// <summary><c>vnt install</c>: copies the patch into the game folder.</summary>
    public static Task<InstallResult> InstallAsync(VntServices services, Project project, CancellationToken cancellationToken) =>
        Installer.InstallAsync(project, services.Engines.Get(project.Config.Engine), cancellationToken);

    /// <summary><c>vnt uninstall</c>: removes the patch and restores the game's own files.</summary>
    public static Task<UninstallResult> UninstallAsync(Project project, CancellationToken cancellationToken) =>
        Installer.UninstallAsync(project, cancellationToken);
}
