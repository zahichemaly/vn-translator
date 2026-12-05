namespace Vnt.Core;

/// <summary>
/// An error caused by the user's input, files or game, with a message meant to be shown to the user as-is.
/// </summary>
/// <remarks>
/// An error the user can fix with a vnt command carries a <see cref="VntFix"/>: the message is then the problem and the
/// fix's text, as the command line shows it, and <see cref="Problem"/> is the problem alone, for the desktop app,
/// which shows the fix as a button instead.
/// </remarks>
public sealed class VntException : Exception
{
    private readonly string? _problem;

    public VntException(string message)
        : base(message)
    {
    }

    public VntException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public VntException(string problem, VntFix fix)
        : base($"{problem} {fix.Text}")
    {
        _problem = problem;
        Fix = fix;
    }

    public VntException(string problem, VntFix fix, Exception innerException)
        : base($"{problem} {fix.Text}", innerException)
    {
        _problem = problem;
        Fix = fix;
    }

    public VntException()
    {
    }

    /// <summary>The problem without the fix: the whole message when there's no fix.</summary>
    public string Problem => _problem ?? Message;

    /// <summary>What the user can do about it, when it's something vnt does.</summary>
    public VntFix? Fix { get; }
}

/// <summary>
/// What the user can do about a problem: <see cref="Text"/> says it with a vnt command, for the command line, and
/// <see cref="Action"/> names it, for the desktop app.
/// </summary>
/// <param name="Action">What to do.</param>
/// <param name="Text">The sentence the command line shows after the problem, such as "Run 'vnt export' first.".</param>
public sealed record VntFix(VntFixAction Action, string Text)
{
    /// <summary>What the action needs, when it isn't the project: the provider, or the folder to use.</summary>
    public string? Value { get; init; }
}

/// <summary>The things a <see cref="VntFix"/> can ask the user to do.</summary>
public enum VntFixAction
{
    /// <summary>Point the project at the game's folder again (<c>vnt config game</c>); <see cref="VntFix.Value"/> may suggest one.</summary>
    SetGameFolder,

    /// <summary>Create a project (<c>vnt init</c>).</summary>
    CreateProject,

    /// <summary>Pick one of the projects (<c>vnt projects</c>, <c>vnt use</c>).</summary>
    ChooseProject,

    /// <summary>Check the game (<c>vnt inspect</c>).</summary>
    Inspect,

    /// <summary>Detect the word-wrap settings from the game again (<c>vnt config wrap auto</c>).</summary>
    DetectWrap,

    /// <summary>Unpack the game (<c>vnt unpack</c>).</summary>
    Unpack,

    /// <summary>Let vnt work out the archives' keys (<c>vnt unpack --decrypt</c>).</summary>
    Decrypt,

    /// <summary>Unpack files extracted by another tool (<c>vnt unpack --from-folder</c>).</summary>
    UnpackFromFolder,

    /// <summary>Write the translation files (<c>vnt export</c>).</summary>
    Export,

    /// <summary>Read the translation files back (<c>vnt import</c>).</summary>
    Import,

    /// <summary>Build the patch (<c>vnt repack</c>).</summary>
    Repack,

    /// <summary>Choose the AI model (<c>vnt config model</c>).</summary>
    ChooseModel,

    /// <summary>Save the provider's API key (<c>vnt config api-key</c>); <see cref="VntFix.Value"/> is the provider.</summary>
    SetApiKey,

    /// <summary>Translate again, to carry on where the run stopped (<c>vnt translate</c>).</summary>
    Translate,
}
