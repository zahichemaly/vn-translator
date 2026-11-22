namespace Vnt.Core;

/// <summary>
/// An error caused by the user's input, files or game, with a message meant to be shown to the user as-is.
/// </summary>
public sealed class VntException : Exception
{
    public VntException(string message)
        : base(message)
    {
    }

    public VntException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public VntException()
    {
    }
}
