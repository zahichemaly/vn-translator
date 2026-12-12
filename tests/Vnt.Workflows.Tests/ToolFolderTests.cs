using System.Reflection;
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

    [TestMethod]
    public void CliVersion_IsReadFromVntExe_WithoutTheSourceRevision()
    {
        using var temp = new TempDirectory();
        Assert.IsNull(ToolFolder.CliVersion(temp.Root), "No vnt.exe in the folder.");

        // Any file with a version resource will do: this test assembly's own, renamed.
        Assembly assembly = typeof(ToolFolderTests).Assembly;
        File.Copy(assembly.Location, Path.Combine(temp.Root, ToolFolder.CliFileName));
        string expected = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

        Assert.AreEqual(expected, ToolFolder.CliVersion(temp.Root));
    }

    [TestMethod]
    public void CliVersion_OfAFileWithoutOne_IsNull()
    {
        using var temp = new TempDirectory();
        File.WriteAllText(Path.Combine(temp.Root, ToolFolder.CliFileName), "");

        Assert.IsNull(ToolFolder.CliVersion(temp.Root));
    }
}
