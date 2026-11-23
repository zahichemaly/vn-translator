namespace Vnt.Core.Pipeline;

internal static class FileSystem
{
    public static void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>
    /// Replaces <paramref name="target"/> with the fully prepared <paramref name="staging"/> folder. The old folder is
    /// set aside first and deleted only once the new one is in place, and put back if the move fails, so a failure
    /// never loses both. Moves are retried briefly: antivirus scanners and the search indexer can hold freshly
    /// written files for a moment.
    /// </summary>
    public static void ReplaceDirectory(string staging, string target)
    {
        string old = target + ".old";
        DeleteDirectory(old);
        bool hadOld = Directory.Exists(target);
        if (hadOld)
        {
            MoveWithRetry(target, old);
        }

        try
        {
            MoveWithRetry(staging, target);
        }
        catch
        {
            if (hadOld && !Directory.Exists(target))
            {
                MoveWithRetry(old, target);
            }

            throw;
        }

        try
        {
            DeleteDirectory(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The new folder is in place; the old copy is only left over, and goes on the next replace.
        }
    }

    private static void MoveWithRetry(string from, string to)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 5)
            {
                Thread.Sleep(200 * attempt);
            }
        }
    }

    public static void EnsureParentDirectory(string filePath)
    {
        string? parent = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(parent))
        {
            Directory.CreateDirectory(parent);
        }
    }

    public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count:N0} {noun}s";
}
