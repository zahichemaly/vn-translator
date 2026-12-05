using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Testing;

namespace Vnt.Workflows.Tests;

/// <summary>Which folder the desktop app shares with <c>vnt.exe</c>.</summary>
[TestClass]
public sealed class ToolFolderTests
{
    [TestMethod]
    public void AppBesideVntExe_UsesVntExesFolder()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Root, ToolFolder.CliFileName), "");
        string app = temp.CreateDirectory("app");

        Assert.AreEqual(Path.TrimEndingDirectorySeparator(temp.Root), ToolFolder.Find(app + Path.DirectorySeparatorChar, null));
    }

    [TestMethod]
    public void AppOnItsOwn_UsesItsOwnFolder()
    {
        using var temp = new TempDirectory();
        string app = temp.CreateDirectory("app");

        Assert.AreEqual(app, ToolFolder.Find(app, null));
    }

    [TestMethod]
    public void GivenFolder_Wins()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Root, ToolFolder.CliFileName), "");
        string app = temp.CreateDirectory("app");
        string given = temp.CreateDirectory("debug");

        Assert.AreEqual(given, ToolFolder.Find(app, given + Path.DirectorySeparatorChar));
    }
}
