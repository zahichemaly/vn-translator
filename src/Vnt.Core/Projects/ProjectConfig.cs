using System.Text.Json.Nodes;
using Vnt.Core.Storage;
using Vnt.Core.Text;

namespace Vnt.Core.Projects;

/// <summary>The contents of a project's project.json. The project's name is its folder name.</summary>
public sealed record ProjectConfig : IVersionedFile
{
    public int FormatVersion { get; init; } = JsonFiles.CurrentFormatVersion;

    /// <summary>The engine ID, e.g. <c>kirikiri</c>.</summary>
    public required string Engine { get; init; }

    public required string GameDirectory { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Our patch's file name in the game folder, chosen at the first repack and kept from then on.</summary>
    public string? PatchFileName { get; init; }

    /// <summary>
    /// For engines whose patch replaces archives: the game archives the last repack built a patch for, one file each
    /// in <c>build/</c>. Projects built before a patch could replace several archives have only
    /// <see cref="PatchFileName"/>, which then names the one.
    /// </summary>
    public IReadOnlyList<string>? PatchFileNames { get; init; }

    /// <summary>The archives a patch that replaces archives (re)places: <see cref="PatchFileNames"/>, or the one older projects name.</summary>
    public IReadOnlyList<string> ReplacedArchives() =>
        PatchFileNames ?? (PatchFileName is { } one ? [one] : []);

    /// <summary>What <c>vnt install</c> put into the game folder; null when nothing is installed.</summary>
    public InstallRecord? Installed { get; init; }

    /// <summary>How translations are broken into lines at repack. Filled in from the game at init when possible.</summary>
    public WrapSettings? Wrap { get; init; }

    /// <summary>The AI model that <c>vnt translate</c> uses; null until one is chosen with <c>vnt config model</c>.</summary>
    public TranslationSettings? Translation { get; init; }

    /// <summary>The game's VNDB entry, such as <c>v17</c>, chosen with <c>vnt context</c>.</summary>
    public string? VndbId { get; init; }

    /// <summary>Per-game settings read by the engine.</summary>
    public JsonObject? Profile { get; init; }
}

public sealed record InstallRecord(DateTimeOffset InstalledAt, IReadOnlyList<InstalledFile> Files);

/// <summary>
/// A file installed into the game folder. <see cref="BackupFileName"/> is set when a game file of the same name
/// was there first; <c>vnt uninstall</c> puts it back.
/// </summary>
/// <param name="BackupInGameFolder">
/// The backup is <see cref="BackupFileName"/> (<c>NAME.BAK</c>) in the game folder, as for patches that replace an
/// archive; otherwise it's in the project's <c>backup/</c> folder.
/// </param>
public sealed record InstalledFile(string FileName, string? BackupFileName, bool BackupInGameFolder = false);
