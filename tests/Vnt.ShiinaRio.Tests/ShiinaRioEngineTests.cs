using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core;
using Vnt.Core.Engines;
using Vnt.Testing;

namespace Vnt.ShiinaRio.Tests;

[TestClass]
public sealed class ShiinaRioEngineTests
{
    private const string Ini =
        "[椎名里緒 v2.48]\r\nReg=software\\Maker\\GAME\r\nWindowWidth=800\r\nWindowHeight=600\r\nScn=start.scn\r\n" +
        "Arc=G_S.WAR\r\n;1.01a/1.01b\r\nWideMode=-1\r\n";

    private static ShiinaRioEngine Engine(RegisteredInstall? install = null) => new(_ => install);

    private static string WriteIni(string folder, string text)
    {
        string path = Path.Combine(folder, RioIni.FileName);
        File.WriteAllBytes(path, RioText.ShiftJis.GetBytes(text));
        return path;
    }

    [TestMethod]
    public void RioIni_ReadsTheEngineVersionAndSettings()
    {
        RioIni ini = RioIni.Parse(RioText.ShiftJis.GetBytes(Ini));

        Assert.IsTrue(ini.IsShiinaRio);
        Assert.AreEqual("椎名里緒 v2.48", ini.Section);
        Assert.AreEqual("2.48", ini.Version);
        Assert.AreEqual(2480, ini.SchemeVersion);
        Assert.AreEqual(@"software\Maker\GAME", ini.RegistryKey);
        Assert.AreEqual("G_S.WAR", ini.StartArchive);
        Assert.AreEqual(800, ini.WindowWidth);
        Assert.AreEqual(600, ini.WindowHeight);
        Assert.AreEqual("-1", ini.Get("WideMode"), "A comment line doesn't end the section.");
    }

    [TestMethod]
    public void RioIni_ReadsTheEnglishSectionOfEnglishReleases()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        WriteIni(game, "[Rio Shiina v2.50]\r\nWindowWidth=1280\r\nWindowHeight=720\r\nArc=LIBRAeS_S.WAR\r\n");

        RioIni ini = RioIni.Load(game)!;

        Assert.IsTrue(ini.IsShiinaRio);
        Assert.AreEqual("2.50", ini.Version);
        Assert.AreEqual(2500, ini.SchemeVersion);
        Assert.AreEqual(1.0, Engine().Detect(game));
    }

    [TestMethod]
    [DataRow("[椎名里緒 v2.5]", "2.5", 2500)]
    [DataRow("[椎名里緒 v2.50]", "2.50", 2500)]
    [DataRow("[椎名里緒]", null, null)]
    public void RioIni_ReadsVersions(string section, string? version, int? scheme)
    {
        RioIni ini = RioIni.Parse(RioText.ShiftJis.GetBytes(section + "\r\nArc=A.WAR\r\n"));

        Assert.IsTrue(ini.IsShiinaRio);
        Assert.AreEqual(version, ini.Version);
        Assert.AreEqual(scheme, ini.SchemeVersion);
    }

    [TestMethod]
    public void Detect_IsSureWithRioIni_AndNearlySureWithWarcArchives()
    {
        using var temp = new TempDirectory();
        string withIni = temp.CreateDirectory("ini");
        WriteIni(withIni, Ini);
        string withArchive = temp.CreateDirectory("archive");
        new WarcTestBuilder().AddStored("A.TXT", [1]).Write(Path.Combine(withArchive, "G_T.WAR"));
        string other = temp.CreateDirectory("other");
        File.WriteAllText(Path.Combine(other, "fake.war"), "not an archive");
        WriteIni(other, "[Settings]\r\nA=1\r\n");

        Assert.AreEqual(1.0, Engine().Detect(withIni));
        Assert.AreEqual(0.9, Engine().Detect(withArchive));
        Assert.AreEqual(0.0, Engine().Detect(other));
        Assert.AreEqual(0.0, Engine().Detect(temp.Combine("missing")));
    }

    [TestMethod]
    public void FindArchives_ReadsTheBakInsteadOfOurPatch()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        new WarcTestBuilder().AddStored("A.TXT", [1]).Write(Path.Combine(game, "G_T.WAR"));
        new WarcTestBuilder().AddStored("A.TXT", [2]).Write(Path.Combine(game, "G_T.WAR.BAK"));
        new WarcTestBuilder().AddStored("B.SCN", [3]).Write(Path.Combine(game, "G_S.WAR"));
        File.WriteAllText(Path.Combine(game, "notes.war"), "not an archive");

        IReadOnlyList<string> archives = Engine().FindArchives(game, "G_T.WAR");

        CollectionAssert.AreEqual(
            new[] { "G_S.WAR", "G_T.WAR.BAK" },
            archives.Select(Path.GetFileName).ToArray());
        Assert.AreEqual("G_T.WAR", ShiinaRioEngine.ArchiveName(archives[1]));
    }

    /// <summary>
    /// Interface pictures: the data archive's .S25 files, and those a system script loads by name from any archive,
    /// such as a patch's TITLE2.S25; not thumbnails, glyphs or fills, nor story art the scripts don't name.
    /// </summary>
    [TestMethod]
    public void IsUiImage_TakesTheDataArchive_AndPicturesTheSystemScriptsLoad()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        byte[] start = [0x8E, 0x03, 0x10, .. "d\\title2.s25\0"u8, 0x10, .. "u1\\WORDDIC2.S25\0"u8, 0x10, .. "d\\title.png\0"u8, 0x6C, 0x02];
        new WarcTestBuilder().AddStored("START.SCN", start).Write(Path.Combine(game, "G_S.WAR"));
        string data = Path.Combine(game, "G_D.WAR");
        string patch = Path.Combine(game, "G_P1.WAR");
        new WarcTestBuilder().AddStored("TITLE.S25", [1]).Write(data);
        new WarcTestBuilder().AddStored("TITLE2.S25", [2]).AddStored("WORDDIC2.S25", [3]).AddStored("EV01.S25", [4]).Write(patch);
        ShiinaRioEngine engine = Engine();
        IEngine asEngine = engine;

        Assert.IsTrue(asEngine.IsUiImage(data, "TITLE.S25"));
        Assert.IsTrue(asEngine.IsUiImage(data + ".BAK", "ERRORE.S25"), "The data archive, also while our patch replaces it.");
        Assert.IsTrue(asEngine.IsUiImage(patch, "TITLE2.S25"), "Named by START.SCN.");
        Assert.IsTrue(asEngine.IsUiImage(patch, "worddic2.s25"), "Names match in any case.");
        Assert.IsFalse(asEngine.IsUiImage(patch, "EV01.S25"), "Story art no system script names.");
        Assert.IsFalse(asEngine.IsUiImage(null, "TITLE.S25"), "Files from a folder can't be told apart.");
        foreach (string left in new[] { "THCG.S25", "THSAVE.S25", "RUBY.S25", "GAIJIE.S25", "BLACK.S25", "BGWHITE.S25", "DUMMY2.S25", "TITLE.PNG" })
        {
            Assert.IsFalse(asEngine.IsUiImage(data, left), left);
        }

        CollectionAssert.AreEquivalent(new[] { "title2.s25", "WORDDIC2.S25" }, engine.PicturesTheScriptsLoad(game).ToArray());
    }

    [TestMethod]
    public void ChoosePatchFileName_IsTheArchiveWithTheTxtScripts()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        new WarcTestBuilder().AddStored("START.SCN", [1]).Write(Path.Combine(game, "G_S.WAR"));
        new WarcTestBuilder().AddStored("OP001.TXT", [2]).Write(Path.Combine(game, "G_T.WAR"));
        new WarcTestBuilder().AddStored("OP001.TXT", [2]).Write(Path.Combine(game, "G_T.WAR.BAK"));
        string empty = temp.CreateDirectory("empty");
        new WarcTestBuilder().AddStored("START.SCN", [1]).Write(Path.Combine(empty, "G_S.WAR"));

        Assert.AreEqual("G_T.WAR", Engine().ChoosePatchFileName(game));
        Assert.ThrowsExactly<VntException>(() => Engine().ChoosePatchFileName(empty));
    }

    [TestMethod]
    public async Task Inspect_ReportsTheEngineArchivesAndScripts()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        WriteIni(game, Ini);
        new WarcTestBuilder()
            .AddStored("OP001A.TXT", [1, 2])
            .Add("OP001.TXT", new byte[40], 40, 0x80000003)
            .Add("MONTBL.BIN", new byte[40], 40, 0x80000003)
            .Write(Path.Combine(game, "G_T.WAR"));
        new WarcTestBuilder().Add("START.SCN", new byte[40], 40, 0x80000003).Write(Path.Combine(game, "G_S.WAR"));

        InspectionReport report = await Engine(new RegisteredInstall(@"software\Maker\GAME", game, null))
            .InspectAsync(game, null, CancellationToken.None);

        Assert.AreEqual("Shiina Rio 2.48 (from RIO.INI)", report.Engine);
        Assert.AreEqual("WARC 1.7, 3 files (2 encrypted): 2 .txt, 1 .bin", Row(report, "Archives", "G_T.WAR"));
        Assert.AreEqual("2 in G_T.WAR (1 encrypted)", Row(report, "Scripts", ".TXT story scripts"));
        Assert.AreEqual("1 in G_S.WAR (1 encrypted)", Row(report, "Scripts", ".SCN system scripts"));
        Assert.AreEqual($"{game} (this folder)", Row(report, "Game folder", "Installed in"));
        Assert.IsTrue(report.Findings.Any(f => f.Contains("1 of the 2 .TXT scripts are encrypted", StringComparison.Ordinal)
            && f.Contains("--from-folder", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task Inspect_SaysWhenTheRegistryNamesAnotherFolder()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("copy");
        WriteIni(game, Ini);
        string installed = temp.CreateDirectory("installed");

        InspectionReport report = await Engine(new RegisteredInstall(@"software\Maker\GAME", installed, null))
            .InspectAsync(game, null, CancellationToken.None);

        Assert.AreEqual($"{installed} (another folder)", Row(report, "Game folder", "Installed in"));
        Assert.IsTrue(report.Findings.Any(f => f.Contains($"vnt config game \"{installed}\"", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task SuggestWrap_For1280WideWindows_Is52ColumnsAnd4Rows()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("game");
        WriteIni(game, "[Rio Shiina v2.50]\r\nWindowWidth=1280\r\nWindowHeight=720\r\n");

        Vnt.Core.Text.WrapSettings? wrap = await Engine().SuggestWrapAsync(game, "project", null, CancellationToken.None);

        Assert.AreEqual(52, wrap!.Width);
        Assert.AreEqual(4, wrap.MaxLines);
        Assert.AreEqual(100, wrap.MinScale);
    }

    [TestMethod]
    public async Task SuggestWrap_Is48ColumnsAnd3Rows_WithoutShrinking()
    {
        Vnt.Core.Text.WrapSettings? wrap = await Engine().SuggestWrapAsync("game", "project", null, CancellationToken.None);

        Assert.AreEqual(Vnt.Core.Text.WrapMode.Fixed, wrap!.Mode);
        Assert.AreEqual(48, wrap.Width);
        Assert.AreEqual(3, wrap.MaxLines);
        Assert.AreEqual(100, wrap.MinScale);
    }

    [TestMethod]
    public void CheckGameFolder_NamesTheRegisteredInstall_WhenItIsElsewhere()
    {
        using var temp = new TempDirectory();
        string game = temp.CreateDirectory("copy");
        WriteIni(game, Ini);
        string installed = temp.CreateDirectory("installed");

        string? elsewhere = Engine(new RegisteredInstall(@"software\Maker\GAME", installed, null)).CheckGameFolder(game);
        string? here = Engine(new RegisteredInstall(@"software\Maker\GAME", game + Path.DirectorySeparatorChar, null)).CheckGameFolder(game);

        StringAssert.Contains(elsewhere, $"vnt config game \"{installed}\"");
        Assert.IsNull(here);
        Assert.IsNull(Engine().CheckGameFolder(game), "No registry entry: nothing to say.");
        Assert.AreEqual(PatchKind.ReplacesArchive, Engine().Patch);
    }

    private static string Row(InspectionReport report, string section, string label) =>
        report.Sections.Single(s => s.Title == section).Rows.Single(r => r.Label == label).Value;
}
