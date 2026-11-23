using Microsoft.VisualStudio.TestTools.UnitTesting;
using Vnt.Core.Pipeline;
using Vnt.Testing;

namespace Vnt.Core.Tests;

[TestClass]
public sealed class FileSystemTests
{
    [TestMethod]
    public void ReplaceDirectory_SwapsInTheNewFolder()
    {
        using var temp = new TempDirectory();
        temp.WriteFile("raw/old.txt", "old");
        temp.WriteFile("raw.tmp/new.txt", "new");

        FileSystem.ReplaceDirectory(temp.Combine("raw.tmp"), temp.Combine("raw"));

        Assert.IsTrue(File.Exists(temp.Combine("raw", "new.txt")));
        Assert.IsFalse(File.Exists(temp.Combine("raw", "old.txt")));
        Assert.IsFalse(Directory.Exists(temp.Combine("raw.tmp")));
        Assert.IsFalse(Directory.Exists(temp.Combine("raw.old")), "The old copy is deleted once the new one is in place.");
    }

    [TestMethod]
    public void ReplaceDirectory_KeepsTheOldFolderWhenTheNewOneCantMove()
    {
        using var temp = new TempDirectory();
        temp.WriteFile("raw/old.txt", "old");
        string locked = temp.WriteFile("raw.tmp/new.txt", "new");

        // An open file blocks moving its folder on Windows, as an antivirus scan can.
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsExactly<IOException>(() => FileSystem.ReplaceDirectory(temp.Combine("raw.tmp"), temp.Combine("raw")));
        }

        Assert.IsTrue(File.Exists(temp.Combine("raw", "old.txt")), "The old folder is back.");
        Assert.IsTrue(File.Exists(locked), "The staging folder is left for the caller to clean up.");
    }
}
