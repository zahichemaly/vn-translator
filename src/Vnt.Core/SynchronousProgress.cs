namespace Vnt.Core;

/// <summary>
/// Reports progress at once, on the thread that reports it, unlike <see cref="Progress{T}"/>, which posts each report
/// for later. The command line uses it so its lines come out in order. Reports from several threads are handled one at
/// a time, so the handler needn't be thread-safe.
/// </summary>
public sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
{
    private readonly Lock _gate = new();

    public void Report(T value)
    {
        lock (_gate)
        {
            handler(value);
        }
    }
}
