namespace Vnt.Cli;

/// <summary>Process exit codes returned by <c>vnt</c>.</summary>
public static class ExitCodes
{
    public const int Success = 0;

    /// <summary>The command ran but failed.</summary>
    public const int Error = 1;

    /// <summary>The command line was invalid.</summary>
    public const int Usage = 2;

    /// <summary>Stopped with Ctrl+C (the usual shell convention: 128 + SIGINT).</summary>
    public const int Cancelled = 130;
}
