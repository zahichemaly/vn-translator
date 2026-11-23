using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Core.Text;
using Vnt.Translation;
using Vnt.Translation.Context;
using Vnt.Workflows;

namespace Vnt.Application.ViewModels;

public partial class DialogueRow(TextUnit original) : ObservableObject
{
    public TextUnit Original { get; } = original;
    public string Id => Original.Id;
    public string Source => Original.Source;
    public string Speaker => Original.Speaker ?? "";
    public string Details => $"{Original.Kind} · {Original.Context.Label} · {Original.Origin?.Provider} {Original.Origin?.Model}";
    [ObservableProperty] public partial string Translation { get; set; } = original.Translation;
    [ObservableProperty] public partial bool Reviewed { get; set; } = original.Status == TranslationStatus.Reviewed;
    public string Status => Translation.Length == 0 ? "untranslated" : Reviewed || Translation.ReplaceLineEndings("\n") != Original.Translation.ReplaceLineEndings("\n")
        ? "reviewed" : Original.Status.ToString().ToLowerInvariant();
    public bool Dirty => Translation.ReplaceLineEndings("\n") != Original.Translation.ReplaceLineEndings("\n") || Reviewed != (Original.Status == TranslationStatus.Reviewed);
    partial void OnTranslationChanged(string value) { OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(Dirty)); }
    partial void OnReviewedChanged(bool value) { OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(Dirty)); }
    public TextUnit ToUnit() => Original with { Translation = Translation.ReplaceLineEndings("\n"),
        Status = Reviewed ? TranslationStatus.Reviewed : Original.Status };
}

public partial class TermRow(string source, string translation, string note = "") : ObservableObject
{
    [ObservableProperty] public partial string Source { get; set; } = source;
    [ObservableProperty] public partial string Translation { get; set; } = translation;
    [ObservableProperty] public partial string Note { get; set; } = note;
}

public sealed record ProjectItem(string Name, string Root) { public override string ToString() => Name; }

public partial class ShellViewModel : ObservableObject
{
    public DesktopWorkspace Backend { get; }
    private readonly Action<Action> _dispatch;
    private CancellationTokenSource? _cancellation;
    private TranslationDocument? _script;
    private EditableDocument? _textDocument;
    private EditableDocument? _namesDocument;
    private EditableDocument? _glossaryDocument;
    private string _namesOriginal = "", _glossaryOriginal = "";
    private (string Provider, string Model, string Url, string Json)? _settingsOriginal;
    public bool SettingsDirty => _settingsOriginal is { } saved &&
        (Provider != saved.Provider || Model != saved.Model || BaseUrl != saved.Url
            || SettingsJson.ReplaceLineEndings("\n") != saved.Json.ReplaceLineEndings("\n"));
    private readonly List<DialogueRow> _allLines = [];
    public Task? ActiveOperation { get; private set; }
    public ObservableCollection<ProjectItem> Projects { get; } = [];
    public ObservableCollection<ScriptStatus> Scripts { get; } = [];
    public ObservableCollection<ScriptStatus> VisibleScripts { get; } = [];
    public ObservableCollection<DialogueRow> Lines { get; } = [];
    public ObservableCollection<TermRow> Names { get; } = [];
    public ObservableCollection<TermRow> Glossary { get; } = [];
    public ObservableCollection<ValidationIssue> Issues { get; } = [];
    public ObservableCollection<VndbEntry> Matches { get; } = [];
    public ObservableCollection<ModelChoice> Models { get; } = [];
    public ObservableCollection<string> Activity { get; } = [];
    public IReadOnlyList<string> Providers { get; } = ["anthropic", "openai", "local"];
    public IReadOnlyList<string> Statuses { get; } = ["all", "untranslated", "machine", "reviewed", "refused", "failed"];
    public IReadOnlyList<string> Documents { get; } = ["prompt.md", "context/story.md", "context/characters.md"];

    [ObservableProperty] public partial ProjectItem? SelectedProject { get; set; }
    [ObservableProperty] public partial DialogueRow? SelectedLine { get; set; }
    [ObservableProperty] public partial bool Busy { get; set; }
    public bool Idle => !Busy;
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string ProjectDetails { get; set; } = "";
    [ObservableProperty] public partial string ResultText { get; set; } = "";
    [ObservableProperty] public partial string GameFolder { get; set; } = "";
    [ObservableProperty] public partial string ProjectName { get; set; } = "";
    [ObservableProperty] public partial string WorkspaceFolder { get; set; } = "";
    [ObservableProperty] public partial string ExtractedFolder { get; set; } = "";
    [ObservableProperty] public partial bool ExtractAll { get; set; }
    [ObservableProperty] public partial string ScriptSearch { get; set; } = "";
    [ObservableProperty] public partial string LineSearch { get; set; } = "";
    [ObservableProperty] public partial string StatusFilter { get; set; } = "all";
    [ObservableProperty] public partial string ScriptPatterns { get; set; } = "";
    [ObservableProperty] public partial string LineLimit { get; set; } = "";
    [ObservableProperty] public partial string ModelOverride { get; set; } = "";
    [ObservableProperty] public partial bool Retranslate { get; set; }
    [ObservableProperty] public partial bool IncludeReviewed { get; set; }
    [ObservableProperty] public partial bool UseCache { get; set; } = true;
    [ObservableProperty] public partial bool NamesOnly { get; set; }
    [ObservableProperty] public partial string Provider { get; set; } = "anthropic";
    [ObservableProperty] public partial string Model { get; set; } = "";
    [ObservableProperty] public partial string BaseUrl { get; set; } = "http://localhost:1234/v1";
    [ObservableProperty] public partial string SettingsJson { get; set; } = "{}";
    [ObservableProperty] public partial string KeyStatus { get; set; } = "";
    [ObservableProperty] public partial string ContextTitle { get; set; } = "";
    [ObservableProperty] public partial string VndbId { get; set; } = "";
    [ObservableProperty] public partial bool ReplaceContext { get; set; }
    [ObservableProperty] public partial string DocumentText { get; set; } = "";
    [ObservableProperty] public partial string DocumentName { get; set; } = "prompt.md";
    [ObservableProperty] public partial string WrapWidth { get; set; } = "";
    [ObservableProperty] public partial string WrapScale { get; set; } = "100";
    [ObservableProperty] public partial string CalibrationScript { get; set; } = "";
    [ObservableProperty] public partial bool HasProgress { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string BatchInfo { get; set; } = "";
    [ObservableProperty] public partial string RunStatus { get; set; } = "";
    public bool Dirty => SettingsDirty || _allLines.Any(l => l.Dirty) || (_textDocument is not null && _textDocument.HasChanges(DocumentText))
        || (_namesDocument is not null && SerializeTerms(true) != _namesOriginal)
        || (_glossaryDocument is not null && SerializeTerms(false) != _glossaryOriginal);

    public ShellViewModel(DesktopWorkspace backend, Action<Action> dispatch) { Backend = backend; _dispatch = dispatch; }
    partial void OnBusyChanged(bool value) { OnPropertyChanged(nameof(Idle)); ExecuteCommand.NotifyCanExecuteChanged(); }
    partial void OnScriptSearchChanged(string value) => FilterScripts();
    partial void OnLineSearchChanged(string value) => FilterLines();
    partial void OnStatusFilterChanged(string value) => FilterLines();
    partial void OnProviderChanged(string value) { Models.Clear(); RefreshKeyStatus(); }

    public void Log(string text) => _dispatch(() => { Activity.Add(text); if (Activity.Count > 300) Activity.RemoveAt(0); });
    public void ReportError(Exception ex) { Message = ex.Message; Log(ex.Message); }

    public async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (Busy) return;
        Busy = true; HasProgress = false; Progress = 0; Message = ""; RunStatus = "";
        using var cancellation = new CancellationTokenSource(); _cancellation = cancellation;
        try { ActiveOperation = action(cancellation.Token); await ActiveOperation; }
        catch (OperationCanceledException) { Message = Strings.Get("Cancelled"); Log(Message); }
        catch (Exception ex) when (ex is VntException or IOException or UnauthorizedAccessException or JsonException
            or ProviderException or HttpRequestException or FormatException or ArgumentException)
        { ReportError(ex); }
        finally { _cancellation = null; ActiveOperation = null; Busy = false; }
    }

    [RelayCommand] private void Cancel() => _cancellation?.Cancel();

    public async Task RefreshAsync(CancellationToken ct)
    {
        var workspace = await Backend.LoadAsync(ct);
        var projects = await workspace.LoadProjectsAsync(ct);
        string? selected = SelectedProject?.Name ?? workspace.ActiveProjectName;
        Projects.Clear(); foreach (var p in projects) Projects.Add(new(p.Name, p.Root));
        SelectedProject = Projects.FirstOrDefault(p => p.Name == selected) ?? Projects.FirstOrDefault();
        WorkspaceFolder = workspace.ProjectsDirectory;
        if (SelectedProject is not null) await LoadProjectAsync(SelectedProject, ct);
        else
        {
            Scripts.Clear(); VisibleScripts.Clear(); Lines.Clear(); _allLines.Clear(); Names.Clear(); Glossary.Clear();
            _script = null; _textDocument = null; _namesDocument = null; _glossaryDocument = null; _settingsOriginal = null;
            SelectedLine = null; Summary = Strings.Get("SelectProject"); ProjectDetails = ""; GameFolder = "";
            DocumentText = ""; SettingsJson = "{}"; Model = ""; BatchInfo = "";
        }
    }

    public async Task LoadProjectAsync(ProjectItem selected, CancellationToken ct)
    {
        SelectedProject = selected;
        var workspace = await Backend.LoadAsync(ct);
        await workspace.SetActiveProjectAsync(selected.Name, ct);
        var project = await Project.LoadAsync(selected.Root, ct);
        GameFolder = project.Config.GameDirectory;
        ContextTitle = Path.GetFileName(GameFolder); VndbId = project.Config.VndbId ?? "";
        ProjectDetails = $"{project.Config.Engine} · {GameFolder}\n{project.Root}\n"
            + (project.Config.Installed is { } installed
                ? string.Join("\n", installed.Files.Select(f => $"Installed: {f.FileName} · backup: {f.BackupFileName ?? "—"}"))
                : Strings.Get("NotInstalled"));
        var settings = project.Config.Translation ?? new TranslationSettings();
        Provider = settings.Provider ?? "anthropic"; Model = settings.Model ?? "";
        BaseUrl = settings.BaseUrl ?? "http://localhost:1234/v1";
        SettingsJson = JsonSerializer.Serialize(settings, VntJson.Context.TranslationSettings);
        _settingsOriginal = (Provider, Model, BaseUrl, SettingsJson);
        WrapWidth = project.Config.Wrap?.Width.ToString(CultureInfo.InvariantCulture) ?? "";
        WrapScale = (project.Config.Wrap?.MinScale ?? 100).ToString(CultureInfo.InvariantCulture);
        var job = BatchJobs.Load(project.Root);
        BatchInfo = job is null ? Strings.Get("NoBatch") : $"{job.Provider} / {job.Model} · {job.BatchId} · {job.Submitted.ToLocalTime():g}";
        Scripts.Clear(); VisibleScripts.Clear(); Lines.Clear(); _allLines.Clear(); SelectedLine = null; _script = null;
        try
        {
            var status = await Task.Run(() => StatusReporter.RunAsync(project, ct), ct);
            foreach (var script in status.Scripts) Scripts.Add(script);
            Summary = $"{status.Translated:N0} / {status.Lines:N0} · {status.Scripts.Sum(s => s.Reviewed):N0} reviewed · {status.Scripts.Sum(s => s.Machine):N0} machine";
        }
        catch (VntException) when (!ScriptFiles.Enumerate(project.StoreDirectory).Any()
            && !ScriptFiles.Enumerate(project.TranslationDirectory).Any()) { Summary = Strings.Get("PrepareFirst"); }
        FilterScripts(); RefreshKeyStatus();
        await LoadTermsAsync(project, ct);
        await LoadDocumentAsync(DocumentName, ct);
    }

    public async Task LoadScriptAsync(string script, CancellationToken ct)
    {
        if (SelectedProject is null) return;
        script = SafePaths.Normalize(script) ?? throw new VntException("Invalid script path.");
        _script = await TranslationDocument.OpenAsync(ScriptFiles.PathFor(Path.Combine(SelectedProject.Root, "translation"), script), ct);
        _allLines.Clear(); _allLines.AddRange(_script.Lines.Select(l => new DialogueRow(l))); FilterLines();
        SelectedLine = Lines.FirstOrDefault();
    }
    private void FilterScripts()
    { VisibleScripts.Clear(); foreach (var s in Scripts.Where(s => s.Script.Contains(ScriptSearch, StringComparison.OrdinalIgnoreCase))) VisibleScripts.Add(s); }
    private void FilterLines()
    {
        Lines.Clear(); foreach (var l in _allLines.Where(l => (StatusFilter == "all" || l.Status == StatusFilter)
            && (l.Source.Contains(LineSearch, StringComparison.OrdinalIgnoreCase) || l.Translation.Contains(LineSearch, StringComparison.OrdinalIgnoreCase)
                || l.Speaker.Contains(LineSearch, StringComparison.OrdinalIgnoreCase) || l.Id.Contains(LineSearch, StringComparison.OrdinalIgnoreCase)))) Lines.Add(l);
    }

    public async Task LoadDocumentAsync(string name, CancellationToken ct)
    {
        if (SelectedProject is null) return;
        if (!Documents.Contains(name)) throw new VntException("Unknown document.");
        DocumentName = name;
        _textDocument = await EditableDocument.OpenAsync(SafePaths.Combine(SelectedProject.Root, name), ct);
        DocumentText = _textDocument.Text;
    }

    private async Task LoadTermsAsync(Project project, CancellationToken ct)
    {
        _namesDocument = await EditableDocument.OpenAsync(Path.Combine(project.TranslationDirectory, NamesFile.FileName), ct);
        _glossaryDocument = await EditableDocument.OpenAsync(Path.Combine(project.Root, GlossaryFile.FileName), ct);
        Names.Clear(); Glossary.Clear();
        if (_namesDocument.Text.Length > 0)
        {
            var file = JsonSerializer.Deserialize(_namesDocument.Text, VntJson.Context.NamesFile)!;
            if (file.FormatVersion > JsonFiles.CurrentFormatVersion) throw new VntException("Update vnt to edit this newer names format.");
            foreach (var n in file.Names) Names.Add(new(n.Source, n.Translation, n.Lines.ToString(CultureInfo.InvariantCulture)));
        }
        if (_glossaryDocument.Text.Length > 0)
        {
            var file = JsonSerializer.Deserialize(_glossaryDocument.Text, VntJson.Context.GlossaryFile)!;
            if (file.FormatVersion > JsonFiles.CurrentFormatVersion) throw new VntException("Update vnt to edit this newer glossary format.");
            foreach (var t in file.Terms) Glossary.Add(new(t.Source, t.Translation, t.Note ?? ""));
        }
        _namesOriginal = SerializeTerms(true); _glossaryOriginal = SerializeTerms(false);
    }

    private string SerializeTerms(bool names) => names
        ? JsonSerializer.Serialize(new NamesFile { Names = Names.Select(n => new NameEntry(n.Source, n.Translation,
            int.Parse(n.Note, CultureInfo.InvariantCulture))).ToList() }, VntJson.Context.NamesFile)
        : JsonSerializer.Serialize(new GlossaryFile { Terms = Glossary.Select(t => new GlossaryTerm(t.Source, t.Translation,
            string.IsNullOrEmpty(t.Note) ? null : t.Note)).ToList() }, VntJson.Context.GlossaryFile);

    public async Task SaveAsync(CancellationToken ct)
    {
        if (SelectedProject is null) return;
        using var lease = OperationLock.Acquire(SelectedProject.Root);
        if (SettingsDirty) await SaveSettingsAsync(await Project.LoadAsync(SelectedProject.Root, ct), ct);
        if (_script is not null && _allLines.Any(l => l.Dirty))
        {
            await _script.Document.SaveAsync(_script.Serialize(_allLines.Select(l => l.ToUnit()).ToList()), ct);
            string path = _script.Document.Path; _script = await TranslationDocument.OpenAsync(path, ct);
            string? id = SelectedLine?.Id; _allLines.Clear(); _allLines.AddRange(_script.Lines.Select(l => new DialogueRow(l)));
            FilterLines(); SelectedLine = Lines.FirstOrDefault(l => l.Id == id);
        }
        if (_textDocument is not null && _textDocument.HasChanges(DocumentText)) await _textDocument.SaveAsync(DocumentText.ReplaceLineEndings("\n"), ct);
        if (_namesDocument is not null && SerializeTerms(true) != _namesOriginal)
        { await _namesDocument.SaveAsync(SerializeTerms(true), ct); _namesOriginal = SerializeTerms(true); }
        if (_glossaryDocument is not null && SerializeTerms(false) != _glossaryOriginal)
        { await _glossaryDocument.SaveAsync(SerializeTerms(false), ct); _glossaryOriginal = SerializeTerms(false); }
        await RefreshStatusAsync(ct);
        Log(Strings.Get("Saved"));
    }

    public async Task SaveCopiesAsync(CancellationToken ct)
    {
        if (_script is not null && _allLines.Any(l => l.Dirty)) Log(await _script.Document.SaveCopyAsync(_script.Serialize(_allLines.Select(l => l.ToUnit()).ToList()), ct));
        if (_textDocument is not null && _textDocument.HasChanges(DocumentText)) Log(await _textDocument.SaveCopyAsync(DocumentText.ReplaceLineEndings("\n"), ct));
        if (_namesDocument is not null && SerializeTerms(true) != _namesOriginal) Log(await _namesDocument.SaveCopyAsync(SerializeTerms(true), ct));
        if (_glossaryDocument is not null && SerializeTerms(false) != _glossaryOriginal) Log(await _glossaryDocument.SaveCopyAsync(SerializeTerms(false), ct));
    }

    public async Task SaveLineAsync(CancellationToken ct)
    {
        if (SelectedProject is null || SelectedLine is null || _script is null) return;
        using var lease = OperationLock.Acquire(SelectedProject.Root);
        string selectedId = SelectedLine.Id;
        var drafts = _allLines.ToDictionary(l => l.Id, l => l.ToUnit(), StringComparer.Ordinal);
        var oneLine = _script.Lines.Select(l => l.Id == selectedId ? drafts[l.Id] : l).ToList();
        await _script.Document.SaveAsync(_script.Serialize(oneLine), ct);
        _script = await TranslationDocument.OpenAsync(_script.Document.Path, ct);
        _allLines.Clear();
        foreach (var line in _script.Lines)
        {
            var row = new DialogueRow(line);
            if (line.Id != selectedId && drafts.TryGetValue(line.Id, out var draft))
            { row.Translation = draft.Translation; row.Reviewed = draft.Status == TranslationStatus.Reviewed; }
            _allLines.Add(row);
        }
        FilterLines(); SelectedLine = Lines.FirstOrDefault(l => l.Id == selectedId);
        await RefreshStatusAsync(ct); Log(Strings.Get("Saved"));
    }

    private async Task RefreshStatusAsync(CancellationToken ct)
    {
        if (SelectedProject is null) return;
        var project = await Project.LoadAsync(SelectedProject.Root, ct);
        if (ScriptFiles.Enumerate(project.StoreDirectory).Count == 0 && ScriptFiles.Enumerate(project.TranslationDirectory).Count == 0)
        { Summary = Strings.Get("PrepareFirst"); return; }
        var status = await Task.Run(() => StatusReporter.RunAsync(project, ct), ct);
        Scripts.Clear(); foreach (var script in status.Scripts) Scripts.Add(script);
        FilterScripts();
        Summary = $"{status.Translated:N0} / {status.Lines:N0} · {status.Scripts.Sum(s => s.Reviewed):N0} reviewed · {status.Scripts.Sum(s => s.Machine):N0} machine";
    }

    private TranslateOptions Options()
    {
        int? limit = null;
        if (!string.IsNullOrWhiteSpace(LineLimit)) limit = int.TryParse(LineLimit, out int n) && n > 0 ? n : throw new VntException("Line limit must be positive.");
        if (IncludeReviewed && !Retranslate) throw new VntException("Enable retranslation before including reviewed lines.");
        return new(limit, Empty(ScriptPatterns), Retranslate, IncludeReviewed, UseCache);
    }
    private static string? Empty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private bool CanExecute() => Idle;

    [RelayCommand(CanExecute = nameof(CanExecute))]
    private Task ExecuteAsync(string operation) => RunAsync(ct => ExecuteCoreAsync(operation, ct));

    public async Task ExecuteCoreAsync(string operation, CancellationToken ct)
    {
        if (operation == "refresh") { await RefreshAsync(ct); return; }
        if (operation == "create")
        {
            var p = await Task.Run(() => Backend.InitializeAsync(GameFolder, Empty(ProjectName), Log, ct), ct);
            SelectedProject = new(p.Name, p.Root); await RefreshAsync(ct); return;
        }
        if (operation == "workspace")
        {
            string folder = Path.GetFullPath(WorkspaceFolder);
            Directory.CreateDirectory(folder); await (await Backend.LoadAsync(ct)).SetProjectsDirectoryAsync(folder, ct);
            SelectedProject = null; await RefreshAsync(ct); return;
        }
        if (SelectedProject is null) throw new VntException(Strings.Get("SelectProject"));
        if (Dirty) throw new VntException(Strings.Get("SaveFirst"));
        string root = SelectedProject.Root;
        var progress = new Progress<TranslationProgress>(p => _dispatch(() =>
        {
            HasProgress = true; Progress = p.TotalRequests == 0 ? 0 : 100d * p.CompletedRequests / p.TotalRequests;
            RunStatus = $"{p.CompletedRequests:N0} / {p.TotalRequests:N0} requests · {p.TranslatedLines:N0} lines · "
                + $"{p.Usage.InputTokens:N0} input / {p.Usage.OutputTokens:N0} output tokens · USD {p.Cost?.ToString("0.00", CultureInfo.InvariantCulture) ?? "—"}";
        }));
        ResultText = ""; Issues.Clear();
        await Task.Run(() => Backend.WithProjectAsync(root, async (project, token) =>
        {
            switch (operation)
            {
                case "inspect":
                    var report = await Backend.InspectAsync(project, token);
                    SetResult(string.Join("\n", report.Sections.SelectMany(s => new[] { s.Title }.Concat(s.Rows.Select(r => $"{r.Label}: {r.Value}"))))
                        + "\n" + string.Join("\n", report.Findings)); break;
                case "unpack":
                    var unpack = await Backend.UnpackAsync(project, Empty(ExtractedFolder), ExtractAll, Log, token);
                    SetResult($"{unpack.FileCount:N0} files · {unpack.UnitCount:N0} lines · {unpack.ScriptCount:N0} scripts\n{string.Join("\n", unpack.Warnings)}\n{unpack.PatchEncryption?.Message}"); break;
                case "export":
                    var exported = await Backend.ExportAsync(project, token);
                    SetResult($"{exported.FileCount:N0} files · {exported.UnitCount:N0} lines · {exported.TranslatedCount:N0} translated\n{project.TranslationDirectory}"); break;
                case "import":
                    var imported = await Importer.RunAsync(project, token);
                    SetResult($"{imported.TranslatedCount:N0} / {imported.TotalCount:N0} lines imported\n{string.Join("\n", imported.Warnings)}"); break;
                case "validate":
                    var validation = await new Validator(Backend.Engines).RunAsync(project, token);
                    _dispatch(() => { foreach (var issue in validation.Issues) Issues.Add(issue); });
                    SetResult($"{validation.Errors:N0} errors · {validation.Warnings:N0} warnings · {validation.Untranslated:N0} untranslated"); break;
                case "repack": ShowRepack(await new Repacker(Backend.Engines).RunAsync(project, token)); break;
                case "build": ShowRepack(await Backend.BuildAsync(project, token)); break;
                case "calibrate": ShowRepack(await new Repacker(Backend.Engines).RunAsync(project, new(true, Empty(CalibrationScript)), token)); break;
                case "install":
                    var installed = await Installer.InstallAsync(project, token);
                    SetResult($"{installed.GameDirectory}\nInstalled: {string.Join(", ", installed.Installed)}\nBacked up: {string.Join(", ", installed.BackedUp)}"); break;
                case "uninstall":
                    var removed = await Installer.UninstallAsync(project, token);
                    SetResult($"{removed.GameDirectory}\nRemoved: {string.Join(", ", removed.Removed)}\nRestored: {string.Join(", ", removed.Restored)}"); break;
                case "wrap-auto": await ProjectWorkflow.DetectWrapAsync(Backend.Engines.Get(project.Config.Engine), project, Log, token); break;
                case "wrap-off": await project.UpdateAsync(c => c with { Wrap = (c.Wrap ?? new()) with { Mode = WrapMode.Off } }, token); break;
                case "wrap-save":
                    if (!double.TryParse(WrapWidth, NumberStyles.Float, CultureInfo.InvariantCulture, out double width) || !double.IsFinite(width) || width <= 0
                        || !int.TryParse(WrapScale, out int scale) || scale < TextFitter.SmallestScale || scale > 100) throw new VntException("Enter a positive width and a valid minimum scale.");
                    if (project.Config.Wrap is not { Mode: not WrapMode.Off } wrap) throw new VntException("Detect word wrap first.");
                    await project.UpdateAsync(c => c with { Wrap = wrap with { Width = width, MinScale = scale, Calibrated = true } }, token); break;
                case "relocate":
                    if (!Directory.Exists(GameFolder)) throw new VntException("Game folder not found.");
                    await project.UpdateAsync(c => c with { GameDirectory = Path.GetFullPath(GameFolder) }, token); break;
                case "settings":
                    await SaveSettingsAsync(project, token); break;
                case "models":
                    var models = await Backend.Providers.Get(Provider).ListModelsAsync(Backend.Connection(Provider,
                        project.Config.Translation is { } old ? old with { BaseUrl = BaseUrl } : new() { BaseUrl = BaseUrl }), token);
                    _dispatch(() => { Models.Clear(); foreach (var model in models.Where(m => m.Translates)) Models.Add(model); }); break;
                case "search":
                    var matches = await Backend.Vndb.SearchAsync(ContextTitle, token);
                    _dispatch(() => { Matches.Clear(); foreach (var match in matches) Matches.Add(match); }); break;
                case "fetch":
                    var context = await Backend.FetchContextAsync(project, VndbId, ReplaceContext, token);
                    SetResult($"{context.Title}\nContext replaced: {context.Written}\nNames filled: {context.Names?.Filled.Count ?? 0}\n"
                        + $"Ambiguous: {string.Join(", ", context.Names?.Ambiguous ?? [])}"); break;
                case "preview": SetResult(await Backend.PreviewAsync(project, Options(), NamesOnly, Log, token)); break;
                case "translate": case "estimate": case "check": case "batch": case "batch-status":
                    var setup = await Backend.PrepareAsync(project, Empty(ModelOverride), Log, token, operation != "estimate");
                    if (operation == "estimate")
                    {
                        var estimate = await CostEstimator.EstimateAsync(setup, Options(), token);
                        SetResult($"{estimate.Lines:N0} lines · {estimate.Requests:N0} requests\nInput: {estimate.InputTokens:N0} tokens · Output: {estimate.OutputTokens:N0} tokens\n"
                            + $"Cost USD: {estimate.Cost?.ToString("0.00", CultureInfo.InvariantCulture) ?? "unknown"} · Batch USD: {estimate.BatchCost?.ToString("0.00", CultureInfo.InvariantCulture) ?? "unknown"}\n"
                            + $"Time: {estimate.Time?.ToString() ?? "unknown"}\n"
                            + (estimate.CountedByProvider ? "The provider's token counter received sample requests. No translation was requested." : "Nothing was sent."));
                    }
                    else if (operation == "check")
                    {
                        var check = await TranslationRunner.CheckAsync(setup, token);
                        SetResult($"{check.Elapsed}\n{check.Problem}\n{check.Refusal}\n{string.Join("\n", check.Texts)}");
                    }
                    else if (operation.StartsWith("batch", StringComparison.Ordinal))
                    {
                        var batch = await Backend.BatchAsync(setup, Options(), operation == "batch-status", Log, token);
                        SetResult(batch.Job is null ? "No pending batch or lines to submit." : $"{batch.Job.BatchId} · {batch.Job.Provider} / {batch.Job.Model}\n"
                            + (batch.Status is null ? "Submitted. Check again later." : $"{batch.Status.Done:N0} / {batch.Status.Total:N0} requests · Finished: {batch.Status.Ended}\n")
                            + (batch.Result is null ? "" : $"Collected: {batch.Result.Translated:N0} lines\nRefused: {string.Join(", ", batch.Result.Refused)}\nFailed: {string.Join(", ", batch.Result.Failed)}"));
                    }
                    else
                    {
                        Log(setup.Provider.IsLocal ? $"Translation endpoint: {setup.Connection.BaseUrl}" : $"Sending script text to {setup.Provider.DisplayName}.");
                        var runner = new TranslationRunner(setup, UseCache, Log, structuredProgress: progress);
                        if (NamesOnly)
                        {
                            var names = await runner.TranslateNamesAsync(token);
                            SetResult($"{names.Translated:N0} / {names.Selected:N0} names translated\nLeft: {string.Join(", ", names.Left)}\nCost USD: {names.Cost}");
                        }
                        else
                        {
                            var result = await runner.RunAsync(Options(), token);
                            SetResult($"{result.Translated:N0} translated · {result.Requests:N0} requests · {result.CacheHits:N0} cache hits\n"
                                + $"Cost: {result.Cost?.ToString("C", CultureInfo.GetCultureInfo("en-US")) ?? "unknown"} · Budget stop: {result.StoppedAtMaxCost}\n"
                                + $"Refused: {string.Join(", ", result.Refused)}\nFailed: {string.Join(", ", result.Failed)}");
                        }
                    }
                    break;
                default: throw new VntException("Unknown operation.");
            }
            return true;
        }, ct), ct);
        if (operation is not ("models" or "search" or "preview" or "check" or "estimate" or "validate" or "inspect" or "batch-status"))
            await LoadProjectAsync(SelectedProject, ct);
        Log(Strings.Get("OperationFinished"));
    }

    private void SetResult(string text) => _dispatch(() => ResultText = text);
    private void ShowRepack(RepackResult result)
    {
        string text = string.Format(CultureInfo.CurrentCulture, Strings.Get("PatchBuilt"), result.PatchPath,
            result.ScriptCount, result.LineCount, result.NameCount, result.ShrunkLines, result.SmallestScale);
        if (result.WrapTest is { } calibration)
            text += "\n" + string.Format(CultureInfo.CurrentCulture, Strings.Get("CalibrationBuilt"), calibration.Script, calibration.DigitWidth);
        if (result.Encryption is { } encryption) text += "\n" + encryption;
        SetResult(text);
    }
    private async Task SaveSettingsAsync(Project project, CancellationToken ct)
    {
        string current = JsonSerializer.Serialize(project.Config.Translation ?? new(), VntJson.Context.TranslationSettings);
        if (_settingsOriginal is { } saved && current.ReplaceLineEndings("\n") != saved.Json.ReplaceLineEndings("\n"))
            throw new VntException("Translation settings changed outside the app. Copy your draft and reload before saving.");
        var settings = JsonSerializer.Deserialize(SettingsJson, VntJson.Context.TranslationSettings) ?? new();
        if (project.Config.Translation?.Provider != Provider || project.Config.Translation?.Model != Model.Trim())
        {
            var choice = Models.FirstOrDefault(m => m.Id == Model.Trim()) ?? new ModelChoice(Model.Trim());
            var selected = TranslationPreparation.SaveChoice(project, Backend.Providers.Get(Provider),
                Provider == "local" ? BaseUrl.Trim() : null, choice, settings.ModelInfo?.ContextTokens);
            settings = selected with { BatchLines = settings.BatchLines, ContextLines = settings.ContextLines,
                MaxCost = settings.MaxCost, Quotes = settings.Quotes, Concurrency = settings.Concurrency,
                Options = settings.Options, ApiKeyEnv = settings.ApiKeyEnv, StructuredOutput = settings.StructuredOutput };
        }
        settings = settings with { Provider = Provider, Model = Model.Trim(), BaseUrl = Provider == "local" ? BaseUrl.Trim() : null };
        DesktopWorkspace.ValidateSettings(settings); Backend.Providers.Get(Provider);
        await project.UpdateAsync(c => c with { Translation = settings }, ct);
        // Snapshot the persisted JSON so a later external change cannot be overwritten by a stale form.
        string json = JsonSerializer.Serialize(settings, VntJson.Context.TranslationSettings);
        _dispatch(() => { SettingsJson = json; _settingsOriginal = (Provider, Model, BaseUrl, json); });
    }
    public void RefreshKeyStatus()
    {
        try
        {
            var p = Backend.Providers.Get(Provider); var key = Backend.Keys.Find(p.Id, p.ApiKeyVariable);
            KeyStatus = key is null ? Strings.Get("NoKey") : $"{key.Source} {key.Masked}";
        }
        catch (VntException ex) { KeyStatus = ex.Message; }
    }
    public void SaveKey(string value) { Backend.Keys.Save(Provider, value); RefreshKeyStatus(); }
    public void RemoveKey() { Backend.Keys.Remove(Provider); RefreshKeyStatus(); }
    [RelayCommand] private void AddTerm() => Glossary.Add(new("", ""));
    [RelayCommand] private void RemoveTerm(TermRow row) => Glossary.Remove(row);
}
