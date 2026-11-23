using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Cli.Tests.Fakes;
using Vnt.Core;
using Vnt.Core.Models;
using Vnt.Core.Projects;
using Vnt.Core.Storage;
using Vnt.Testing;
using Vnt.Workflows;

namespace Vnt.Cli.Tests;

/// <summary>Prepared for step 5; these tests do not call providers or touch installed games.</summary>
[TestClass]
public sealed class DesktopWorkflowTests
{
    [TestMethod]
    public async Task Editor_LineEndingNormalizationIsNotAnEdit()
    {
        using var temp = new TempDirectory();
        var document = await EditableDocument.OpenAsync(temp.WriteFile("prompt.md", "first\r\nsecond\nthird"), CancellationToken.None);
        Assert.IsFalse(document.HasChanges("first\rsecond\rthird"));
        Assert.IsTrue(document.HasChanges("first\rchanged\rthird"));
        Assert.IsTrue(document.HasChanges("first\rsecond\rthird\r"));
    }

    [TestMethod]
    public async Task Editor_RefusesExternalChanges_AndCanSaveACopy()
    {
        using var temp = new TempDirectory();
        string path = temp.WriteFile("prompt.md", "original");
        var document = await EditableDocument.OpenAsync(path, CancellationToken.None);
        await File.WriteAllTextAsync(path, "external");
        await Assert.ThrowsAsync<DocumentConflictException>(() => document.SaveAsync("mine", CancellationToken.None));
        Assert.AreEqual("external", await File.ReadAllTextAsync(path));
        string copy = await document.SaveCopyAsync("mine", CancellationToken.None);
        Assert.AreEqual("mine", await File.ReadAllTextAsync(copy));
    }

    [TestMethod]
    public async Task Editor_PreservesMetadataRemovedEntriesAndUnknownFields()
    {
        using var temp = new TempDirectory();
        var unit = new TextUnit { Id = "a#1", Source = "source {tag}", Translation = "old {tag}",
            Status = TranslationStatus.Machine, Context = new(0), Origin = new("fake", "model", DateTimeOffset.UtcNow) };
        var file = new TranslationFile { Script = "a.ks", Units = [unit], Removed = [unit with { Id = "removed" }] };
        var json = JsonNode.Parse(JsonSerializer.Serialize(file, VntJson.Context.TranslationFile))!.AsObject();
        json["custom"] = "keep"; json["units"]![0]!["extra"] = "keep too";
        string path = temp.WriteFile("a.json", json.ToJsonString());
        var document = await TranslationDocument.OpenAsync(path, CancellationToken.None);
        string edited = document.Serialize([unit with { Translation = "new {tag}" }]);
        var result = JsonNode.Parse(edited)!;
        Assert.AreEqual("reviewed", result["units"]![0]!["status"]!.GetValue<string>());
        Assert.AreEqual("keep", result["custom"]!.GetValue<string>());
        Assert.AreEqual("keep too", result["units"]![0]!["extra"]!.GetValue<string>());
        Assert.AreEqual("source {tag}", result["units"]![0]!["source"]!.GetValue<string>());
        Assert.AreEqual("removed", result["removed"]![0]!["id"]!.GetValue<string>());
        Assert.IsNotNull(result["units"]![0]!["origin"]);
    }

    [TestMethod]
    public async Task Editor_ClearingATranslationClearsStatusAndOrigin()
    {
        using var temp = new TempDirectory();
        var unit = new TextUnit { Id = "1", Source = "source", Translation = "old", Status = TranslationStatus.Machine,
            Context = new(0), Origin = new("fake", "model", DateTimeOffset.UtcNow) };
        string path = temp.WriteFile("a.json", JsonSerializer.Serialize(new TranslationFile { Script = "a.ks", Units = [unit] }, VntJson.Context.TranslationFile));
        var document = await TranslationDocument.OpenAsync(path, CancellationToken.None);
        var result = JsonNode.Parse(document.Serialize([unit with { Translation = "" }]))!;
        Assert.AreEqual("untranslated", result["units"]![0]!["status"]!.GetValue<string>());
        Assert.IsNull(result["units"]![0]!["origin"]);
    }

    [TestMethod]
    public void OperationLock_RejectsSecondWriter_AndReleasesOnDispose()
    {
        using var temp = new TempDirectory();
        using (OperationLock.Acquire(temp.Root))
            Assert.Throws<VntException>(() => OperationLock.Acquire(temp.Root));
        using var acquiredAgain = OperationLock.Acquire(temp.Root);
    }

    [TestMethod]
    public async Task Workspace_UpdatesDoNotOverwriteAnotherInstancesNewWorkspace()
    {
        using var temp = new TempDirectory();
        var paths = new VntPaths(temp.CreateDirectory("tool"), temp.CreateDirectory("appdata"), temp.CreateDirectory("documents"));
        var first = await Workspace.LoadAsync(paths, CancellationToken.None);
        var stale = await Workspace.LoadAsync(paths, CancellationToken.None);
        string moved = temp.CreateDirectory("moved");
        await first.SetProjectsDirectoryAsync(moved, CancellationToken.None);
        await stale.SetActiveProjectAsync("example", CancellationToken.None);
        var latest = await Workspace.LoadAsync(paths, CancellationToken.None);
        Assert.AreEqual(moved, latest.ProjectsDirectory);
        Assert.AreEqual("example", latest.ActiveProjectName);
    }

    [TestMethod]
    public async Task Cli_RespectsTheDesktopProjectLock()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        using var lease = OperationLock.Acquire(cli.ProjectDirectory("Some Game"));
        var result = await cli.RunAsync("unpack");
        Assert.AreEqual(ExitCodes.Error, result.Code);
        StringAssert.Contains(result.Err, "Another vnt operation");
    }

    [TestMethod]
    public async Task EditorSavedFiles_AreAcceptedByTheNormalCliPipeline()
    {
        using var cli = new TestCli();
        await cli.RunOkAsync("init", FakeGame.Create(cli.Temp));
        await cli.RunOkAsync("unpack"); await cli.RunOkAsync("export");
        string path = ScriptFiles.Enumerate(Path.Combine(cli.ProjectDirectory("Some Game"), "translation"))[0];
        var document = await TranslationDocument.OpenAsync(path, CancellationToken.None);
        // Keeping the original text preserves any fake-format placeholders for this parity check.
        await document.Document.SaveAsync(document.Serialize(document.Lines.Select(l => l with { Translation = l.Source }).ToList()), CancellationToken.None);
        await cli.RunOkAsync("import"); await cli.RunOkAsync("validate"); await cli.RunOkAsync("repack");
    }
}
