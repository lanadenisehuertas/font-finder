using System.Runtime.InteropServices;

namespace FontFinder.Core.Index;

public enum Recycled { Yes, Failed, NoBin }

/// <summary>
/// Moves one file to the Recycle Bin. Windows says before each deletion whether it will keep the file.
/// When it would delete for good, for example because the bin is off for that drive, the deletion is stopped.
/// Call this from a single-threaded apartment.
/// </summary>
internal static class RecycleBin
{
    private const uint AllowUndo = 0x40, NoConfirmation = 0x10, NoErrorWindow = 0x400, Silent = 0x4, WarnBeforeDestroying = 0x4000, WillRecycle = 0x80;
    private const int Abort = unchecked((int)0x80004004);

    /// <param name="undo">Tests pass false to ask for a permanent deletion, which must then be refused.</param>
    public static Recycled Move(string path, bool undo = true)
    {
        var operation = (IFileOperation)Activator.CreateInstance(System.Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), true)!)!;
        var guard = new Guard(); var item = IntPtr.Zero;
        try
        {
            operation.SetOperationFlags((undo ? AllowUndo : 0) | NoConfirmation | NoErrorWindow | Silent | WarnBeforeDestroying);
            var kind = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref kind, out item) != 0) return Recycled.Failed;
            operation.DeleteItem(item, guard);
            var done = operation.PerformOperations() == 0;
            if (guard.Refused) return Recycled.NoBin;
            return done && !operation.GetAnyOperationsAborted() && !File.Exists(path) ? Recycled.Yes : Recycled.Failed;
        }
        catch (COMException) { return guard.Refused ? Recycled.NoBin : Recycled.Failed; }
        finally { if (item != IntPtr.Zero) Marshal.Release(item); Marshal.ReleaseComObject(operation); }
    }

    private sealed class Guard : IProgressSink
    {
        public bool Refused { get; private set; }
        public int PreDeleteItem(uint flags, IntPtr item) { if ((flags & WillRecycle) != 0) return 0; Refused = true; return Abort; }
        public int StartOperations() => 0; public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint f, IntPtr i, IntPtr n) => 0; public int PostRenameItem(uint f, IntPtr i, IntPtr n, int r, IntPtr c) => 0;
        public int PreMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n) => 0; public int PostMoveItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr c) => 0;
        public int PreCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n) => 0; public int PostCopyItem(uint f, IntPtr i, IntPtr d, IntPtr n, int r, IntPtr c) => 0;
        public int PostDeleteItem(uint f, IntPtr i, int r, IntPtr c) => 0;
        public int PreNewItem(uint f, IntPtr d, IntPtr n) => 0; public int PostNewItem(uint f, IntPtr d, IntPtr n, IntPtr t, uint a, int r, IntPtr c) => 0;
        public int UpdateProgress(uint total, uint done) => 0; public int ResetTimer() => 0; public int PauseTimer() => 0; public int ResumeTimer() => 0;
    }

    // The members keep the order Windows defines, including the ones that are not used.
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        uint Advise(IntPtr sink); void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(IntPtr text); void SetProgressDialog(IntPtr dialog); void SetProperties(IntPtr properties); void SetOwnerWindow(IntPtr window);
        void ApplyPropertiesToItem(IntPtr item); void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IntPtr item, IntPtr name, IntPtr sink); void RenameItems(IntPtr items, IntPtr name);
        void MoveItem(IntPtr item, IntPtr folder, IntPtr name, IntPtr sink); void MoveItems(IntPtr items, IntPtr folder);
        void CopyItem(IntPtr item, IntPtr folder, IntPtr name, IntPtr sink); void CopyItems(IntPtr items, IntPtr folder);
        void DeleteItem(IntPtr item, IProgressSink sink); void DeleteItems(IntPtr items);
        void NewItem(IntPtr folder, uint attributes, IntPtr name, IntPtr template, IntPtr sink);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProgressSink
    {
        [PreserveSig] int StartOperations(); [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, IntPtr item, IntPtr name); [PreserveSig] int PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created);
        [PreserveSig] int PreMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name); [PreserveSig] int PostMoveItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
        [PreserveSig] int PreCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name); [PreserveSig] int PostCopyItem(uint flags, IntPtr item, IntPtr folder, IntPtr name, int result, IntPtr created);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item); [PreserveSig] int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created);
        [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name); [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created);
        [PreserveSig] int UpdateProgress(uint total, uint done); [PreserveSig] int ResetTimer(); [PreserveSig] int PauseTimer(); [PreserveSig] int ResumeTimer();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid kind, out IntPtr item);
}
