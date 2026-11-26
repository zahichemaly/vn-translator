using Microsoft.Win32;

namespace Vnt.ShiinaRio;

/// <summary>
/// Where the game's installer said it lives: the <c>InstPath</c> and <c>DataPath</c> values of the registry key
/// that RIO.INI's <c>Reg</c> names, under HKEY_CURRENT_USER. The game reads its archives from <c>InstPath</c>, not
/// from the folder it starts from, so a copied game keeps reading the original install (dev-docs/games/bloody-rondo.md).
/// </summary>
/// <param name="Key">The key as RIO.INI gives it, such as <c>software\3rdEye\GAME</c>.</param>
public sealed record RegisteredInstall(string Key, string? InstallPath, string? DataPath)
{
    /// <summary>Reads the game's registry key; null when RIO.INI names none, the key is missing, or not on Windows.</summary>
    public static RegisteredInstall? Read(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !OperatingSystem.IsWindows())
        {
            return null;
        }

        using RegistryKey? found = Registry.CurrentUser.OpenSubKey(key.Trim());
        return found is null
            ? null
            : new RegisteredInstall(key.Trim(), found.GetValue("InstPath") as string, found.GetValue("DataPath") as string);
    }

    /// <summary>Whether <see cref="InstallPath"/> names a different folder from <paramref name="gameDirectory"/>.</summary>
    public bool PointsElsewhere(string gameDirectory) =>
        !string.IsNullOrWhiteSpace(InstallPath) && !SameFolder(InstallPath, gameDirectory);

    private static bool SameFolder(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);
}
