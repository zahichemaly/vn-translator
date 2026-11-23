namespace Vnt.Core.Storage;

/// <summary>A process-scoped exclusive file handle. The file remains; the OS releases the lock on exit.</summary>
public static class OperationLock
{
    public static IDisposable Acquire(string directory, string name = ".vnt-operation.lock")
    {
        Directory.CreateDirectory(directory);
        try
        {
            return new FileStream(Path.Combine(directory, name), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new VntException("Another vnt operation is using this project or settings. Wait for it to finish and try again.", ex);
        }
    }
}
