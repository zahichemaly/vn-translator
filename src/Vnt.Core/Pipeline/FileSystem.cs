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

    /// <summary>Replaces <paramref name="target"/> with the fully prepared <paramref name="staging"/> folder.</summary>
    public static void ReplaceDirectory(string staging, string target)
    {
        DeleteDirectory(target);
        Directory.Move(staging, target);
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
