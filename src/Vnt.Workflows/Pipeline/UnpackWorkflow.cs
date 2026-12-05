using Vnt.Core.Engines;
using Vnt.Core.Pipeline;
using Vnt.Core.Projects;
using Vnt.Workflows.Projects;

namespace Vnt.Workflows.Pipeline;

/// <summary>What to unpack.</summary>
/// <param name="FromFolder">Files extracted by another tool, used instead of the game's archives.</param>
/// <param name="All">Every file, not just scripts and interface images.</param>
/// <param name="FindKeys">The user agreed that vnt works out the keys of encrypted archives, which takes a while.</param>
public sealed record UnpackRequest(string? FromFolder = null, bool All = false, bool FindKeys = false);

/// <summary>What unpacking reports while it works.</summary>
public abstract record UnpackProgress;

/// <summary>The archives are encrypted, and vnt is working out their keys.</summary>
/// <param name="Encryption">What the archives' encryption is, as found by the check.</param>
public sealed record FindingKeys(string Encryption) : UnpackProgress;

/// <summary>The keys were worked out and saved in the project.</summary>
public sealed record KeysFound(string Message) : UnpackProgress;

/// <summary>What unpacking did, or the decision it needs first.</summary>
/// <param name="NeedsKeys">
/// Set when the archives are encrypted with keys vnt can work out, and the request didn't agree to that: it says what
/// the encryption is, and nothing was unpacked. Ask the user, then run again with
/// <see cref="UnpackRequest.FindKeys"/>.
/// </param>
/// <param name="Result">What was unpacked; null when <paramref name="NeedsKeys"/> is set.</param>
/// <param name="Wrap">
/// Word-wrap settings detected from files that couldn't be read when the project was created: the extracted files, or
/// the archives decrypted with the keys just worked out. Null when there was nothing new to detect them from.
/// </param>
public sealed record UnpackOutcome(string? NeedsKeys, UnpackResult? Result, WrapSetup? Wrap);

/// <summary><c>vnt unpack</c>: the archives' keys when they're encrypted, the unpacking, then word wrap.</summary>
public static class UnpackWorkflow
{
    public static async Task<UnpackOutcome> RunAsync(
        VntServices services,
        Project project,
        UnpackRequest request,
        IProgress<UnpackProgress>? progress,
        CancellationToken cancellationToken)
    {
        string? fromFolder = request.FromFolder is { } folder ? Path.GetFullPath(folder) : null;
        IEngine engine = services.Engines.Get(project.Config.Engine);
        ProjectConfig config = project.Config;

        // Archives encrypted with keys vnt can work out from the game's own files: the search takes a while, so the
        // user agrees to it first.
        bool keysFound = false;
        if (fromFolder is null
            && await engine.CheckArchiveKeysAsync(config.GameDirectory, config.PatchFileName, project.Root, cancellationToken) is { } encrypted)
        {
            if (!request.FindKeys)
            {
                return new UnpackOutcome(encrypted, null, null);
            }

            progress?.Report(new FindingKeys(encrypted));
            string found = await engine.FindArchiveKeysAsync(config.GameDirectory, config.PatchFileName, project.Root, cancellationToken);
            progress?.Report(new KeysFound(found));
            keysFound = true;
        }

        UnpackResult result = await new Unpacker(services.Engines)
            .RunAsync(project, new UnpackOptions(fromFolder, request.All), cancellationToken);

        // Games whose archives can't be read get no wrap settings at init; the extracted files, or the archives read
        // with the keys just found, may have them.
        WrapSetup? wrap = (fromFolder is not null || keysFound) && project.Config.Wrap is null
            ? await SettingsWorkflow.DetectWrapAsync(engine, project, fromFolder, cancellationToken)
            : null;
        return new UnpackOutcome(null, result, wrap);
    }
}
