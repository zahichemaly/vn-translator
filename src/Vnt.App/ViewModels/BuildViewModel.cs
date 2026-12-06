using System.Globalization;
using Microsoft.UI.Xaml.Controls;
using Vnt.Core;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Workflows.Pipeline;
using Vnt.Workflows.Projects;

namespace Vnt.App.ViewModels;

/// <summary>
/// Build and install: import, check, build the patch and install it, in one go or one step at a time; uninstall; and
/// the test tools: the word-wrap calibration, the test patch and the patch that shows the scripts' names.
/// </summary>
public sealed partial class BuildViewModel : PageViewModel
{
    private const int ImportStage = 0;
    private const int CheckStage = 1;
    private const int BuildStage = 2;
    private const int InstallStage = 3;

    private readonly List<AsyncCommand> _changes = new();
    private Project? _project;
    private PatchState? _patch;
    private WrapTestInfo? _ruler;
    private bool _isWorking;
    private string _summary = "";
    private bool _isInstalled;
    private PageMessage? _oneClickMessage;
    private PageMessage? _stepMessage;
    private bool _hasOneClickProblems;
    private bool _hasStepProblems;
    private string _wrapText = "";
    private bool _isWrapOn;
    private double _rulerCount = double.NaN;
    private PageMessage? _calibrationMessage;
    private IReadOnlyList<string> _scripts = Array.Empty<string>();
    private int _scriptIndex;
    private PageMessage? _testMessage;

    public BuildViewModel(AppSession session)
        : base(session)
    {
        Stages = new[]
        {
            new StageViewModel(1, "Import"),
            new StageViewModel(2, "Check"),
            new StageViewModel(3, "Build patch"),
            new StageViewModel(4, "Install"),
        };
        BuildAndInstall = Change(BuildAndInstallAsync);
        Import = Change(ImportAsync);
        Check = Change(CheckAsync);
        BuildPatch = Change(BuildPatchAsync);
        Install = Change(InstallAsync);
        Uninstall = Change(UninstallAsync, () => IsInstalled);
        InstallRuler = Change(InstallRulerAsync, () => IsWrapOn);
        SaveWidth = Change(SaveWidthAsync, () => IsWrapOn && RulerCount >= 1);
        InstallTestPatch = Change(InstallTestPatchAsync, () => Scripts.Count > 0);
        EditTestRun = Change(EditTestRunAsync);
        InstallFlagged = Change(InstallFlaggedAsync, () => Scripts.Count > 0);
        ShowProblems = new RelayCommand(() => App.Shell.Navigate(AppPage.Review));
        OpenGameFolder = new RelayCommand(
            () => Ui.OpenFolder(_project!.Config.GameDirectory),
            () => _project is not null && Directory.Exists(_project.Config.GameDirectory));
        OpenBuildFolder = new RelayCommand(
            () => Ui.OpenFolder(_project!.BuildDirectory),
            () => _project is not null && Directory.Exists(_project.BuildDirectory));
        Steps = new[]
        {
            new ActionCardViewModel("Import", "Reads the files you edited in the translation folder back into the project.", "Import", Import),
            new ActionCardViewModel("Check", "Looks for problems such as broken codes and lines too long for the message window.", "Check", Check),
            new ActionCardViewModel("Build patch", "Writes the patch to the project's build folder, without touching the game.", "Build patch", BuildPatch),
            new ActionCardViewModel("Install", "Copies the patch into the game folder. Uninstall takes it out again.", "Install", Install, "Uninstall", Uninstall),
        };
    }

    /// <summary>"patch2.xp3 is installed in the game folder." and when.</summary>
    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public bool IsInstalled
    {
        get => _isInstalled;
        private set
        {
            if (Set(ref _isInstalled, value))
            {
                Uninstall.Refresh();
            }
        }
    }

    /// <summary>A change is running; the buttons wait for it.</summary>
    public bool IsWorking
    {
        get => _isWorking;
        private set
        {
            if (Set(ref _isWorking, value))
            {
                _changes.ForEach(c => c.Refresh());
            }
        }
    }

    public IReadOnlyList<StageViewModel> Stages { get; }

    public IReadOnlyList<ActionCardViewModel> Steps { get; }

    public PageMessage? OneClickMessage
    {
        get => _oneClickMessage;
        private set => Set(ref _oneClickMessage, value);
    }

    /// <summary>What the last step did.</summary>
    public PageMessage? StepMessage
    {
        get => _stepMessage;
        private set => Set(ref _stepMessage, value);
    }

    /// <summary>The one-click build's check found problems, which the review page lists.</summary>
    public bool HasOneClickProblems
    {
        get => _hasOneClickProblems;
        private set => Set(ref _hasOneClickProblems, value);
    }

    /// <summary>The Check step found problems.</summary>
    public bool HasStepProblems
    {
        get => _hasStepProblems;
        private set => Set(ref _hasStepProblems, value);
    }

    /// <summary>"Now 612 px with font8_24.tft, checked in the game."</summary>
    public string WrapText
    {
        get => _wrapText;
        private set => Set(ref _wrapText, value);
    }

    public bool IsWrapOn
    {
        get => _isWrapOn;
        private set
        {
            if (Set(ref _isWrapOn, value))
            {
                InstallRuler.Refresh();
                SaveWidth.Refresh();
            }
        }
    }

    /// <summary>The characters on the ruler's first row, as counted in the game; NaN until typed.</summary>
    public double RulerCount
    {
        get => _rulerCount;
        set
        {
            if (Set(ref _rulerCount, value))
            {
                SaveWidth.Refresh();
            }
        }
    }

    public PageMessage? CalibrationMessage
    {
        get => _calibrationMessage;
        private set => Set(ref _calibrationMessage, value);
    }

    /// <summary>The test patch's script: the first story script, then every script.</summary>
    public IReadOnlyList<string> Scripts
    {
        get => _scripts;
        private set
        {
            Set(ref _scripts, value);
            InstallTestPatch.Refresh();
            InstallFlagged.Refresh();
        }
    }

    public int ScriptIndex
    {
        get => _scriptIndex;
        set => Set(ref _scriptIndex, value);
    }

    /// <summary>What the test patch or the flagged patch did.</summary>
    public PageMessage? TestMessage
    {
        get => _testMessage;
        private set => Set(ref _testMessage, value);
    }

    public AsyncCommand BuildAndInstall { get; }

    public AsyncCommand Import { get; }

    public AsyncCommand Check { get; }

    public AsyncCommand BuildPatch { get; }

    public AsyncCommand Install { get; }

    public AsyncCommand Uninstall { get; }

    public AsyncCommand InstallRuler { get; }

    public AsyncCommand SaveWidth { get; }

    public AsyncCommand InstallTestPatch { get; }

    public AsyncCommand EditTestRun { get; }

    public AsyncCommand InstallFlagged { get; }

    public RelayCommand ShowProblems { get; }

    public RelayCommand OpenGameFolder { get; }

    public RelayCommand OpenBuildFolder { get; }

    public async Task LoadAsync()
    {
        try
        {
            _project = await Session.ReloadProjectAsync();
            await ShowPatchAsync();
            ShowWrap();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
            return;
        }

        // The scripts for the test patch: those unpacked.
        try
        {
            Project project = _project;
            StatusResult status = await AppSession.ReadAsync(ct => PipelineWorkflow.StatusAsync(project, ct));
            var scripts = new List<string> { "The first story script" };
            scripts.AddRange(status.Scripts.Select(s => s.Script));
            Scripts = scripts;
            ScriptIndex = 0;
        }
        catch (VntException ex) when (ex.Fix?.Action == VntFixAction.Unpack)
        {
            Scripts = Array.Empty<string>();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Message = PageMessage.Error(ex);
        }
    }

    public override string Describe() => Summary;

    private AsyncCommand Change(Func<Task> action, Func<bool>? canExecute = null)
    {
        var command = new AsyncCommand(
            async () =>
            {
                IsWorking = true;
                try
                {
                    await action();
                }
                finally
                {
                    IsWorking = false;
                }
            },
            () => !IsWorking && _project is not null && (canExecute?.Invoke() ?? true));
        _changes.Add(command);
        return command;
    }

    private async Task ShowPatchAsync()
    {
        if (_project is not { } project)
        {
            return;
        }

        PatchState patch = await AppSession.ReadAsync(_ => Task.FromResult(OverviewWorkflow.Patch(Services, project)));
        _patch = patch;
        IsInstalled = patch.Installed is not null;
        string name = patch.PatchName ?? "The patch";
        Summary = patch switch
        {
            { Installed: { } installed } =>
                $"{string.Join(", ", installed.Files.Select(f => f.FileName))} is installed in the game folder, since {Date(installed.InstalledAt.LocalDateTime)}.",
            { BuiltAt: { } built } => $"{name} was built {Date(built)}; it isn't installed.",
            { PatchName: { } patchName } => $"The patch, {patchName}, isn't built or installed yet.",
            _ => "The patch isn't built or installed yet.",
        };
        OpenGameFolder.Refresh();
        OpenBuildFolder.Refresh();
        _changes.ForEach(c => c.Refresh());
    }

    private void ShowWrap()
    {
        WrapSettings? wrap = _project?.Config.Wrap;
        IsWrapOn = wrap is { Mode: not WrapMode.Off };
        WrapText = wrap switch
        {
            null => "Word wrap isn't set up: detect it in Project settings first.",
            { Mode: WrapMode.Off } => "Word wrap is off: turn it on in Project settings first.",
            { Calibrated: true } => $"Now {wrap.Describe()}, checked in the game.",
            _ => $"Now {wrap.Describe()}, detected from the game and not checked in it yet.",
        };
    }

    private async Task BuildAndInstallAsync()
    {
        Project project = _project!;
        foreach (StageViewModel stage in Stages)
        {
            stage.Show(StageStatus.Waiting, "");
        }

        OneClickMessage = null;
        HasOneClickProblems = false;
        int running = ImportStage;
        var progress = new Progress<(int Stage, StageStatus Status, string Text)>(report =>
        {
            running = report.Stage;
            Stages[report.Stage].Show(report.Status, report.Text);
        });
        IProgress<(int, StageStatus, string)> report = progress;
        try
        {
            OneClick outcome = await Session.RunAsync(async ct =>
            {
                report.Report((ImportStage, StageStatus.Running, "Reading the translation…"));
                ImportResult imported = await PipelineWorkflow.ImportAsync(project, ct);
                report.Report((ImportStage, StageStatus.Done, $"{imported.TranslatedCount:N0} of {PipelineText.Count(imported.TotalCount, "line")} translated"));

                report.Report((CheckStage, StageStatus.Running, "Checking…"));
                ValidationResult validation = await PipelineWorkflow.ValidateAsync(Services, project, ct);
                if (validation.Errors > 0)
                {
                    report.Report((CheckStage, StageStatus.Failed, PipelineText.Count(validation.Errors, "error")));
                    return new OneClick(imported, validation, null, null);
                }

                report.Report((CheckStage, StageStatus.Done, validation.Warnings > 0 ? $"No errors, {PipelineText.Count(validation.Warnings, "warning")}" : "No errors"));
                report.Report((BuildStage, StageStatus.Running, "Building…"));
                RepackResult built = await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(), ct);
                report.Report((BuildStage, StageStatus.Done, $"{string.Join(", ", built.PatchPaths.Select(p => Path.GetFileName(p)))} built"));

                report.Report((InstallStage, StageStatus.Running, "Installing…"));
                InstallResult installed = await PipelineWorkflow.InstallAsync(Services, project, ct);
                report.Report((InstallStage, StageStatus.Done, "Installed"));
                return new OneClick(imported, validation, built, installed);
            });

            HasOneClickProblems = outcome.Validation.Issues.Count > 0;
            if (outcome.Installed is not { } installed)
            {
                OneClickMessage = new PageMessage(
                    InfoBarSeverity.Error,
                    $"The check found {PipelineText.Count(outcome.Validation.Errors, "error")}, so nothing was built. Fix them in the files to translate, then build again.");
                return;
            }

            var lines = new List<string>
            {
                $"{string.Join(", ", installed.Installed)} is installed. Start the game to see the translation; uninstall the patch when you're done testing.",
            };
            lines.AddRange(PipelineText.Built(outcome.Built!).Where(line => !line.StartsWith("Built ", StringComparison.Ordinal)));
            if (outcome.Validation.Warnings > 0)
            {
                lines.Add($"The check found {PipelineText.Count(outcome.Validation.Warnings, "warning")}, listed in Review.");
            }

            lines.AddRange(outcome.Imported.Warnings);
            OneClickMessage = PageMessage.Success(PipelineText.Lines(lines));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            Stages[running].Show(StageStatus.Failed, "Stopped");
            OneClickMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    private async Task ImportAsync()
    {
        Project project = _project!;
        await StepAsync(async () =>
        {
            ImportResult result = await Session.RunAsync(ct => PipelineWorkflow.ImportAsync(project, ct));
            List<string> lines = PipelineText.Imported(result).ToList();
            lines.AddRange(result.Warnings);
            return result.Warnings.Count > 0 ? PageMessage.Warning(PipelineText.Lines(lines)) : PageMessage.Success(PipelineText.Lines(lines));
        });
    }

    private async Task CheckAsync()
    {
        Project project = _project!;
        await StepAsync(async () =>
        {
            ValidationResult result = await Session.RunAsync(ct => PipelineWorkflow.ValidateAsync(Services, project, ct));
            HasStepProblems = result.Issues.Count > 0;
            string text = PipelineText.Lines(PipelineText.Validated(result));
            return result.Errors > 0 ? new PageMessage(InfoBarSeverity.Error, text)
                : result.Warnings > 0 ? PageMessage.Warning(text)
                : PageMessage.Success(text);
        });
    }

    private async Task BuildPatchAsync()
    {
        Project project = _project!;
        await StepAsync(async () =>
        {
            RepackResult result = await Session.RunAsync(ct => PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(), ct));
            return PageMessage.Success(PipelineText.Lines(PipelineText.Built(result)));
        });
    }

    private async Task InstallAsync()
    {
        Project project = _project!;
        await StepAsync(async () => PageMessage.Success(PipelineText.Lines(await InstallLinesAsync(project))));
    }

    private async Task UninstallAsync()
    {
        Project project = _project!;
        await StepAsync(async () =>
        {
            UninstallResult result = await Session.RunAsync(ct => PipelineWorkflow.UninstallAsync(project, ct));
            List<string> leftAlone = PipelineText.LeftAlone(result).ToList();
            string text = PipelineText.Lines(PipelineText.Uninstalled(result).Concat(leftAlone));
            return leftAlone.Count > 0 ? PageMessage.Warning(text) : PageMessage.Success(text);
        });
    }

    /// <summary>Runs a step, shows what it did under the steps, and the patch's state again.</summary>
    private async Task StepAsync(Func<Task<PageMessage>> step)
    {
        StepMessage = null;
        HasStepProblems = false;
        try
        {
            StepMessage = await step();
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            StepMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    private async Task<IEnumerable<string>> InstallLinesAsync(Project project)
    {
        InstallResult result = await Session.RunAsync(ct => PipelineWorkflow.InstallAsync(Services, project, ct));
        return PipelineText.Installed(project, result, Services.Engines.Get(project.Config.Engine).Patch);
    }

    private string? ChosenScript() => ScriptIndex > 0 && ScriptIndex < Scripts.Count ? Scripts[ScriptIndex] : null;

    /// <summary>The ruler patch: built with the test script and installed, with what to look at in the game.</summary>
    private async Task InstallRulerAsync()
    {
        Project project = _project!;
        CalibrationMessage = null;
        try
        {
            RepackResult result = await Session.RunAsync(async ct =>
            {
                RepackResult built = await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(WrapTest: true), ct);
                await PipelineWorkflow.InstallAsync(Services, project, ct);
                return built;
            });
            WrapTestInfo info = result.WrapTest!;
            _ruler = info;
            var lines = new List<string>
            {
                $"Installed the ruler patch{PipelineText.EncryptionNote(result)}. Start a new game: the first lines of {info.Script} are replaced.",
                "The first line is a ruler of repeated \"1234567890\" that the game breaks wherever its window ends. Count the characters on its " +
                "first row: complete groups × 10 plus the last digit (a final 0 counts as 10), and type the count below.",
                $"The second line is a sample wrapped with the current settings (at most {info.Settings.MaxLines} lines), to check the result.",
            };
            if (info.ShrinkScale is { } scale)
            {
                lines.Add($"The third line is too long for the window at the normal size, so it's drawn at {scale}%: it should fit in {info.Settings.MaxLines} lines.");
            }

            CalibrationMessage = PageMessage.Info(PipelineText.Lines(lines));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            CalibrationMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    /// <summary>Saves the width the ruler measured, then builds and installs the real patch with it.</summary>
    private async Task SaveWidthAsync()
    {
        Project project = _project!;
        int count = (int)Math.Round(RulerCount);
        CalibrationMessage = null;
        try
        {
            WrapTestInfo? ruler = _ruler;
            (WrapSettings saved, string? buildProblem) = await Session.RunAsync(async ct =>
            {
                // The ruler's digit width, when the ruler was installed before the app last started.
                ruler ??= (await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(WrapTest: true), ct)).WrapTest!;
                WrapSettings settings = await SettingsWorkflow.SetWrapWidthAsync(project, count * ruler.DigitWidth, ct);
                try
                {
                    await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(), ct);
                    await PipelineWorkflow.InstallAsync(Services, project, ct);
                    return (settings, (string?)null);
                }
                catch (VntException ex)
                {
                    return (settings, ex.Message);
                }
            });
            _ruler = ruler;
            ShowWrap();
            string width = (count * ruler!.DigitWidth).ToString("0.##", CultureInfo.InvariantCulture);
            CalibrationMessage = buildProblem is null
                ? PageMessage.Success($"Saved the width: {width} {PipelineText.RulerUnit(saved)} ({saved.Describe()}). Built and installed the real patch with it: check the wrapped lines in the game.")
                : PageMessage.Warning($"Saved the width: {width} {PipelineText.RulerUnit(saved)} ({saved.Describe()}). The real patch wasn't built: {buildProblem}");
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            CalibrationMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    /// <summary>The test patch from test-run.json, installed, with where each case went.</summary>
    private async Task InstallTestPatchAsync()
    {
        Project project = _project!;
        TestMessage = null;
        try
        {
            string? script = ChosenScript();
            (TestRun run, RepackResult result) = await Session.RunAsync(async ct =>
            {
                TestRun cases = await PipelineWorkflow.LoadTestRunAsync(Services, project, ct);
                RepackResult built = await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(TestScript: script, Test: cases.Cases), ct);
                await PipelineWorkflow.InstallAsync(Services, project, ct);
                return (cases, built);
            });
            TestMessage = PageMessage.Info(PipelineText.Lines(TestReport(run, result)));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            TestMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    private async Task EditTestRunAsync()
    {
        Project project = _project!;
        try
        {
            TestRun run = await Session.RunAsync(ct => PipelineWorkflow.LoadTestRunAsync(Services, project, ct));
            Ui.OpenFile(Path.Combine(project.Root, TestRunFile.FileName));
            if (run.Created)
            {
                TestMessage = PageMessage.Info($"Created {TestRunFile.FileName} with the default cases. Each case's text goes into the test patch exactly as written.");
            }
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            TestMessage = PageMessage.Error(ex);
        }
    }

    /// <summary>The real patch with each script's name on its first dialogue line, installed.</summary>
    private async Task InstallFlaggedAsync()
    {
        Project project = _project!;
        TestMessage = null;
        try
        {
            RepackResult result = await Session.RunAsync(async ct =>
            {
                RepackResult built = await PipelineWorkflow.RepackAsync(Services, project, new RepackOptions(FlagScripts: true), ct);
                await PipelineWorkflow.InstallAsync(Services, project, ct);
                return built;
            });
            List<string> lines = PipelineText.Built(result).Where(line => !line.StartsWith("Built ", StringComparison.Ordinal)).ToList();
            lines.Add($"Installed the flagged patch{PipelineText.EncryptionNote(result)}. Start a new game: the first name you see is the script it opens with.");
            lines.Add("When you're done, build and install the real patch again, or uninstall.");
            TestMessage = PageMessage.Info(PipelineText.Lines(lines));
        }
        catch (Exception ex) when (PageMessage.IsExpected(ex))
        {
            TestMessage = PageMessage.Error(ex);
        }
        finally
        {
            await ShowPatchAsync();
        }
    }

    /// <summary>Where each case of the test patch went, and what to check in the game.</summary>
    private static IEnumerable<string> TestReport(TestRun run, RepackResult result)
    {
        TestPatchReport report = result.Test!;
        if (run.Created)
        {
            yield return $"Created {TestRunFile.FileName} with the default cases. Edit it to change the test lines.";
        }

        yield return $"Installed a test patch{PipelineText.EncryptionNote(result)}. It replaces the real patch until you build and install that again.";

        IEnumerable<string> Group(string title, IEnumerable<TestCaseReport> cases, Func<TestCaseReport, string> where)
        {
            List<TestCaseReport> list = cases.ToList();
            return list.Count == 0 ? Enumerable.Empty<string>() : list.Select(c => $"   {Label(c.Case)}: {where(c)}").Prepend(title);
        }

        foreach (string line in Group(
            $"In {report.Script} (start a new game), from its first line, one after another:",
            report.Cases.Where(c => c.Outcome == TestCaseOutcome.Placed).OrderBy(c => c.Unit!.Context.Order),
            c => $"{c.Unit!.Id[c.Script!.Length..]}  {c.Detail}"))
        {
            yield return line;
        }

        foreach (string line in Group("Elsewhere (save before it):", report.Cases.Where(c => c.Outcome == TestCaseOutcome.Elsewhere), c => $"{c.Unit!.Id}  {c.Detail}"))
        {
            yield return line;
        }

        foreach (string line in Group("Not in this game:", report.Cases.Where(c => c.Outcome == TestCaseOutcome.NotInGame), c => c.Detail))
        {
            yield return line;
        }

        foreach (string line in Group(
            "Skipped:",
            report.Cases.Where(c => c.Outcome == TestCaseOutcome.Skipped),
            c => c.Unit is null ? c.Detail : $"{c.Unit.Id}: {c.Detail}"))
        {
            yield return line;
        }

        yield return "Also check the backlog, a save slot, and skip and auto mode.";

        // The marker a case's text starts with, such as "T1" in "T1: …" or "T13 Menu", in front of its name.
        static string Label(TestCase testCase)
        {
            string text = testCase.Text;
            int end = text.Length > 1 && text[0] == 'T' ? 1 + text.AsSpan(1).IndexOfAnyExcept("0123456789") : 0;
            bool marker = end > 1 && end < text.Length && text[end] is ':' or ' ';
            return marker ? $"{text[..end]} {testCase.Id}" : testCase.Id;
        }
    }

    private static string Date(DateTime when) => when.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>What the one-click build did; Built and Installed are null when the check found errors.</summary>
    private sealed record OneClick(ImportResult Imported, ValidationResult Validation, RepackResult? Built, InstallResult? Installed);
}

/// <summary>Where a stage of the one-click build stands.</summary>
public enum StageStatus
{
    Waiting,
    Running,
    Done,
    Failed,
}

/// <summary>A stage of the one-click build: import, check, build patch, install.</summary>
public sealed partial class StageViewModel : ObservableObject
{
    private StageStatus _status;
    private string _state = "";

    public StageViewModel(int number, string title)
    {
        Number = number.ToString(CultureInfo.InvariantCulture);
        Title = title;
        Show(StageStatus.Waiting, "");
    }

    public string Number { get; }

    public string Title { get; }

    /// <summary>"Not run yet", "Running…", "No errors".</summary>
    public string State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    public bool IsWaiting => _status == StageStatus.Waiting;

    public bool IsRunning => _status == StageStatus.Running;

    public bool IsDone => _status == StageStatus.Done;

    public bool IsFailed => _status == StageStatus.Failed;

    public void Show(StageStatus status, string state)
    {
        _status = status;
        State = state.Length > 0 ? state : status == StageStatus.Waiting ? "Not run yet" : state;
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsDone));
        OnPropertyChanged(nameof(IsFailed));
    }
}

/// <summary>A card with a step and its buttons.</summary>
public sealed partial class ActionCardViewModel
{
    public ActionCardViewModel(string title, string description, string actionText, AsyncCommand action, string? otherText = null, AsyncCommand? other = null)
    {
        Title = title;
        Description = description;
        ActionText = actionText;
        Action = action;
        OtherText = otherText ?? "";
        Other = other;
    }

    public string Title { get; }

    public string Description { get; }

    public string ActionText { get; }

    public AsyncCommand Action { get; }

    public string OtherText { get; }

    public AsyncCommand? Other { get; }

    public bool HasOther => Other is not null;
}
