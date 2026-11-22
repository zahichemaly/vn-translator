using System.Diagnostics;
using Vnt.Core.Engines;
using Vnt.Core.Projects;
using Vnt.KiriKiri;

namespace Vnt.Cli.Commands;

/// <summary>Everything commands depend on, so tests can swap in temporary folders, a fake engine and a fake shell.</summary>
public sealed record CommandServices(VntPaths Paths, EngineRegistry Engines, IShell Shell)
{
    public static CommandServices CreateDefault() => new(
        new VntPaths(
            AppContext.BaseDirectory,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
        new EngineRegistry([new KiriKiriEngine()]),
        new SystemShell());
}

/// <summary>Things that open windows on the user's desktop.</summary>
public interface IShell
{
    void OpenFolder(string path);
}

internal sealed class SystemShell : IShell
{
    public void OpenFolder(string path)
    {
        using Process? process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    }
}
