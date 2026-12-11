using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Testing;

namespace Vnt.Workflows.Tests;

/// <summary>
/// Errors that tell the user to run a vnt command should carry a <see cref="Core.VntFix"/>: the desktop app shows the
/// fix as a button, and an error without one only as text.
/// </summary>
[TestClass]
public sealed partial class FixCoverageTests
{
    /// <summary>
    /// The errors still without a fix, per file. Give a new error a <see cref="Core.VntFix"/> (adding an action when
    /// none fits) instead of raising a count here; when you give one to an error listed here, lower its count.
    /// </summary>
    private static readonly Dictionary<string, int> WithoutFix = new(StringComparer.Ordinal)
    {
        ["src/Vnt.Core/Pipeline/Repacker.cs"] = 1,
        ["src/Vnt.Core/Pipeline/TestPatch.cs"] = 1,
        ["src/Vnt.KiriKiri/Xp3/Cxdec.cs"] = 1,
        ["src/Vnt.KiriKiri/Xp3/Xp3PatchKey.cs"] = 1,
        ["src/Vnt.ShiinaRio/Scn/RioScnScriptFormat.cs"] = 2,
        ["src/Vnt.ShiinaRio/Txt/RioTxtScriptFormat.cs"] = 2,
        ["src/Vnt.Translation/Context/VndbClient.cs"] = 1,
        ["src/Vnt.Translation/TranslationRunner.cs"] = 1,
    };

    private static readonly string[] Libraries = ["Vnt.Core", "Vnt.Translation", "Vnt.KiriKiri", "Vnt.ShiinaRio", "Vnt.SystemNNN", "Vnt.Workflows"];

    [TestMethod]
    public void ErrorsThatNameACommand_CarryAFix()
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string library in Libraries)
        {
            string folder = Path.Combine(TestGames.RepositoryRoot, "src", library);
            foreach (string file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                int count = Errors().Matches(File.ReadAllText(file))
                    .Count(m => m.Value.Contains("'vnt ", StringComparison.Ordinal) && !m.Value.Contains("new VntFix(", StringComparison.Ordinal));
                if (count > 0)
                {
                    found[Path.GetRelativePath(TestGames.RepositoryRoot, file).Replace('\\', '/')] = count;
                }
            }
        }

        string Describe(Dictionary<string, int> counts) =>
            string.Join("\n", counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"[\"{c.Key}\"] = {c.Value},"));
        Assert.AreEqual(Describe(WithoutFix), Describe(found), "Errors that name a vnt command without a VntFix, per file.");
    }

    /// <summary>A <c>new VntException(…)</c>, up to the end of its statement.</summary>
    [GeneratedRegex(@"new VntException\([^;]*;")]
    private static partial Regex Errors();
}
