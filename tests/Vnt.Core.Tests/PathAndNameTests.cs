using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Projects;
using Vnt.Core.Storage;

namespace Vnt.Core.Tests;

[TestClass]
public sealed class PathAndNameTests
{
    [TestMethod]
    [DataRow("scn/1_01.ks.scn", "scn/1_01.ks.scn")]
    [DataRow(@"scn\1_01.ks.scn", "scn/1_01.ks.scn")]
    [DataRow("./main//custom.ks", "main/custom.ks")]
    [DataRow("/leading.ks", "leading.ks")]
    [DataRow("fgimage/いろは１/いろは１_1.tlg", "fgimage/いろは１/いろは１_1.tlg")]
    public void Normalize_AcceptsSafePaths(string input, string expected)
    {
        Assert.AreEqual(expected, SafePaths.Normalize(input));
    }

    [TestMethod]
    [DataRow("../outside.ks")]
    [DataRow("a/../../b.ks")]
    [DataRow("C:/Windows/evil.ks")]
    [DataRow("what?.ks")]
    [DataRow("trailing.")]
    [DataRow("trailing ")]
    [DataRow("")]
    [DataRow("/")]
    [DataRow("a/\u0001.ks")]
    public void Normalize_RejectsUnsafePaths(string input)
    {
        Assert.IsNull(SafePaths.Normalize(input));
    }

    [TestMethod]
    public void Normalize_RejectsOverlongNames()
    {
        Assert.IsNull(SafePaths.Normalize(new string('a', 256) + ".txt"));
    }

    [TestMethod]
    [DataRow("patch2.xp3", true)]
    [DataRow("folder/patch.xp3", false)]
    [DataRow(@"..\patch.xp3", false)]
    [DataRow("patch.", false)]
    public void IsPlainFileName(string name, bool expected)
    {
        Assert.AreEqual(expected, SafePaths.IsPlainFileName(name));
    }

    [TestMethod]
    [DataRow("Some Game", "Some Game")]
    [DataRow("ひこうき雲の向こう側", "ひこうき雲の向こう側")]
    [DataRow("a:b*c", "a_b_c")]
    [DataRow("  name.  ", "name")]
    [DataRow("", "project")]
    [DataRow("..", "project")]
    public void ProjectNames_FromUserInput(string input, string expected)
    {
        Assert.AreEqual(expected, ProjectNames.FromUserInput(input));
    }

    [TestMethod]
    [DataRow("Some Game", true)]
    [DataRow("..", false)]
    [DataRow(@"a\b", false)]
    [DataRow("", false)]
    public void ProjectNames_IsValid(string name, bool expected)
    {
        Assert.AreEqual(expected, ProjectNames.IsValid(name));
    }
}
