using System.Runtime.InteropServices;
using Vnt.Core;

namespace Vnt.Workflows;

/// <summary>Moves a folder to the Recycle Bin, as File Explorer's Delete does, so a deleted project can be restored.</summary>
public static class RecycleBin
{
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;
    private const ushort FofWantNukeWarning = 0x4000;

    /// <summary>
    /// Moves <paramref name="path"/> to the Recycle Bin. Where it can't go there (a network drive, or a folder too big
    /// for it), Windows asks whether to delete it for good instead: false when the user says no, and it stays.
    /// </summary>
    public static bool Move(string path)
    {
        string fullPath = Path.GetFullPath(path);
        bool moved = false;
        Exception? failure = null;

        // The shell expects a single-threaded apartment, which thread-pool threads aren't.
        var thread = new Thread(() =>
        {
            try
            {
                moved = MoveOnThisThread(fullPath);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }

        thread.Start();
        thread.Join();

        return failure is null ? moved : throw failure;
    }

    private static bool MoveOnThisThread(string fullPath)
    {
        var operation = new ShFileOperation
        {
            Function = FoDelete,
            // A list of paths, each ending in a null, and the list in another.
            From = fullPath + "\0\0",
            Flags = (ushort)(FofAllowUndo | FofNoConfirmation | FofWantNukeWarning | FofNoErrorUi | FofSilent),
        };

        int error = SHFileOperationW(ref operation);
        if (operation.AnyOperationsAborted)
        {
            return false;
        }

        if (error != 0 || Directory.Exists(fullPath))
        {
            throw new VntException(
                $"{fullPath} couldn't be moved to the Recycle Bin (error 0x{error:X}). Close any program using its files, "
                + "such as File Explorer or an editor, then try again.");
        }

        return true;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOperation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool AnyOperationsAborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHFileOperationW(ref ShFileOperation operation);
}
