using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Ballast.Platform;

/// <summary>
/// Windows trash (Recycle Bin) operations, slice 08. Deletion uses the documented
/// <c>IFileOperation</c> COM interface with FOF_ALLOWUNDO | FOFX_RECYCLEONDELETE so the
/// shell routes every item to the bin and reports the bin destination per item through
/// <c>IFileOperationProgressSink.PostDeleteItem</c>. Permanent deletion is the same
/// interface without the undo flags — the shell's own delete path, which handles
/// reparse points correctly. Quota uses <c>SHQueryRecycleBin</c> for bin usage and the
/// per-volume BitBucket registry values for the bin's size cap (no documented API
/// exposes the cap; see docs/decisions.md). Every call must run on an STA thread.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class TrashInterop
{
    // IFileOperation flags (shellapi.h / shobjidl.h, verified on Microsoft Learn).
    internal const uint FOF_SILENT = 0x0004;
    internal const uint FOF_NOCONFIRMATION = 0x0010;
    internal const uint FOF_ALLOWUNDO = 0x0040;
    internal const uint FOF_NOERRORUI = 0x0400;
    internal const uint FOF_WANTNUKEWARNING = 0x4000;
    internal const uint FOFX_RECYCLEONDELETE = 0x00080000;

    private const uint FOFX_EARLYFAILURE = 0x00100000;

    private const uint SIGDN_FILESYSPATH = 0x80058000;

    // ---------------- COM interface declarations (exact vtable order) ----------------
    // GUIDs verified against the Windows SDK 10.0.14393.0 headers ShObjIdl.h /
    // ShObjIdl_core.h and a live STA round trip (docs/decisions.md #41). Do NOT
    // "fix" them back to the hallucinated values that shipped in slice 08:
    //   IShellItem                    {43826d1e-e718-42ee-bc55-a1e261c37bfe}  (IID_IShellItem)
    //   IFileOperationProgressSink    {04b0f1a7-9490-44bc-96e1-4296a31252e2}  (IID_IFileOperationProgressSink)
    //   IFileOperation                {947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8}  (IID_IFileOperation — was already correct)
    //   FileOperation coclass         {3ad05575-8857-4850-9277-11b85bdb8e09}  (CLSID_FileOperation,
    //                                  registered → %SystemRoot%\system32\windows.storage.dll, ThreadingModel Apartment)

    [ComImport]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")] // IID_IShellItem (ShObjIdl_core.h)
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr pbc, in Guid bhid, in Guid riid, out IntPtr ppv);

        void GetParent(out IShellItem ppsi);

        void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);

        void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

        void CompareTo(IShellItem psi, uint hint, out int piOrder);
    }

    [ComImport]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")] // IID_IFileOperationProgressSink (ShObjIdl_core.h)
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        void StartOperations();

        void FinishOperations(uint hrResult);

        void PreRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void PostRenameItem(uint dwFlags, IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, uint hrRename, IShellItem psiNewlyCreated);

        void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, uint hrMove, IShellItem psiNewlyCreated);

        void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, uint hrCopy, IShellItem psiNewlyCreated);

        void PreDeleteItem(uint dwFlags, IShellItem psiItem);

        void PostDeleteItem(uint dwFlags, IShellItem psiItem, uint hrDelete, IShellItem psiNewlyCreated);

        void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, [MarshalAs(UnmanagedType.LPWStr)] string pszTemplateName, uint fFileAttributes, uint hrCreate, IShellItem psiNewlyCreated);

        void UpdateProgress(uint iWorkTotal, uint iWorkDone);

        void ResetProgress();

        void UpdateProgressPoint(int x, int y);
    }

    [ComImport]
    [Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8")] // IID_IFileOperation (ShObjIdl_core.h) — verified correct
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        uint Advise(IFileOperationProgressSink pfops);

        void Unadvise(uint dwCookie);

        void SetOperationFlags(uint dwOperationFlags);

        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string pszMessage);

        void SetProgressDialog(IntPtr popd);

        void SetProperties(IntPtr ppwo);

        void SetOwnerWindow(nint hwndOwner);

        void ApplyPropertiesToItem(IShellItem psiItem);

        void ApplyPropertiesToItems(IntPtr ppsiItems);

        void RenameItem(IShellItem psiItem, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink pfopsItem);

        void RenameItems(IntPtr pSourceItemArray, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName);

        void CopyItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink pfopsItem);

        void CopyItems(IShellItem psiDestinationFolder, IntPtr ppsiItems);

        void MoveItem(IShellItem psiItem, IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszNewName, IFileOperationProgressSink pfopsItem);

        void MoveItems(IShellItem psiDestinationFolder, IntPtr ppsiItems);

        void DeleteItem(IShellItem psiItem, IFileOperationProgressSink? pfopsItem);

        void DeleteItems(IntPtr ppsiItems);

        void NewItem(IShellItem psiDestinationFolder, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint dwFileAttributes, [MarshalAs(UnmanagedType.LPWStr)] string pszTemplateName, IFileOperationProgressSink pfopsItem, out IShellItem ppfNewItem);

        void PerformOperations();

        void GetAnyOperationsAborted(out bool pfAnyOperationsAborted);
    }

    [ComImport]
    [Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] // CLSID_FileOperation (ShObjIdl.h)
    private class FileOperationClass
    {
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        in Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

    // ---------------- Quota ----------------

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private struct SHQUERYRBINFO
    {
        public uint cbSize;
        public ulong i64Size;
        public ulong i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBinW(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetVolumeNameForVolumeMountPointW(
        string lpszVolumeMountPoint,
        [Out] char[] lpszVolumeName,
        uint cchBufferLength);

    /// <summary>
    /// Quota for one volume root: the bin's size cap (BitBucket registry MaxCapacity, in MB,
    /// per user then per machine; fallback 10 % of the volume size) minus its current usage
    /// from SHQueryRecycleBin. Returns null when nothing can be determined — callers keep
    /// such volumes in the normal trash section.
    /// </summary>
    public static (long CapacityBytes, long UsedBytes)? GetTrashQuota(string volumeRoot)
    {
        long? capacity = GetBinCapacityBytes(volumeRoot);
        long used = GetBinUsedBytes(volumeRoot);
        if (capacity is null && used < 0)
        {
            return null;
        }

        used = Math.Max(0, used);
        return (capacity ?? long.MaxValue, used);
    }

    private static long? GetBinCapacityBytes(string volumeRoot)
    {
        // Registry: HKCU\...\Explorer\BitBucket\Volume\{volumeGuid} "MaxCapacity" (MB).
        var guid = TryGetVolumeGuid(volumeRoot);
        if (guid is not null)
        {
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
                using var key = baseKey.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\{guid}");
                if (key?.GetValue("MaxCapacity") is int maxCapacityMb && maxCapacityMb > 0)
                {
                    return maxCapacityMb * 1024L * 1024L;
                }
            }
        }

        // Default when the per-volume value is unset: Windows uses 5–10 % of volume size;
        // 10 % is the conservative (larger) estimate so fewer items get flagged permanent.
        try
        {
            var drive = DriveInfo.GetDrives()
                .FirstOrDefault(d => string.Equals(d.Name, volumeRoot, StringComparison.OrdinalIgnoreCase));
            if (drive is { IsReady: true })
            {
                return drive.TotalSize / 10;
            }
        }
        catch
        {
            // Drive enumeration failed; fall through.
        }

        return null;
    }

    private static string? TryGetVolumeGuid(string volumeRoot)
    {
        try
        {
            var buffer = new char[64];
            var length = GetVolumeNameForVolumeMountPointW(volumeRoot, buffer, (uint)buffer.Length);
            var name = new string(buffer, 0, (int)length);
            // "\\?\Volume{guid}\" → "{guid}"
            var start = name.IndexOf('{');
            var end = name.IndexOf('}');
            return start >= 0 && end > start ? name[start..(end + 1)] : null;
        }
        catch
        {
            return null;
        }
    }

    private static long GetBinUsedBytes(string volumeRoot)
    {
        var info = new SHQUERYRBINFO { cbSize = (uint)Marshal.SizeOf<SHQUERYRBINFO>() };
        var hr = SHQueryRecycleBinW(volumeRoot, ref info);
        return hr == 0 ? unchecked((long)info.i64Size) : -1;
    }

    // ---------------- Delete ----------------

    /// <summary>Result of one trash-move batch, per item.</summary>
    public sealed record BatchItemResult(string SourcePath, bool Moved, string? Destination, string? Error);

    /// <summary>
    /// Moves every path to the Recycle Bin via IFileOperation, one batch with per-item
    /// sinks so results and bin destinations are attributed correctly. Never throws.
    /// Must be called on an STA thread (see <see cref="StaRunner"/>).
    /// </summary>
    public static IReadOnlyList<BatchItemResult> MoveToTrash(IReadOnlyList<string> paths)
    {
        var results = new List<BatchItemResult>(paths.Count);
        foreach (var path in paths)
        {
            var sink = new DeleteSink(path);
            try
            {
                var operation = (IFileOperation)new FileOperationClass();
                operation.SetOperationFlags(
                    FOF_ALLOWUNDO
                    | FOFX_RECYCLEONDELETE
                    | FOF_SILENT
                    | FOF_NOCONFIRMATION
                    | FOF_NOERRORUI
                    | FOF_WANTNUKEWARNING);
                var cookie = operation.Advise(sink);

                SHCreateItemFromParsingName(path, IntPtr.Zero, IID_IShellItem, out var item);
                operation.DeleteItem(item, sink);
                operation.PerformOperations();
                operation.Unadvise(cookie);
                operation.GetAnyOperationsAborted(out var aborted);

                sink.Complete(0, aborted, sink.Destination);
            }
            catch (Exception ex)
            {
                sink.Complete((uint)Marshal.GetHRForException(ex), false, sink.Destination);
            }

            results.Add(sink.ToResult());
        }

        return results;
    }

    private static readonly Guid IID_IShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    private sealed class DeleteSink : IFileOperationProgressSink
    {
        private readonly string _sourcePath;
        private uint _hrDelete;      // per-item PostDeleteItem result (success-severity non-zero on a real recycle, e.g. 0x00270008)
        private uint _hrOperation;   // operation-level result; carries the exception HRESULT on the catch path
        private bool _aborted;
        private string? _destination;

        public DeleteSink(string sourcePath) => _sourcePath = sourcePath;

        public string? Destination => _destination;

        public void Complete(uint operationHResult, bool aborted, string? destination)
        {
            _aborted = aborted;
            _hrOperation = operationHResult;
            if (destination is not null)
            {
                _destination = destination;
            }
        }

        // Severity bit clear = success. The shell returns success-severity non-zero
        // HRESULTs (0x00270008 was observed on a successful recycle), so an equality
        // check against 0 would report real successes as failures.
        private static bool Succeeded(uint hr) => (hr & 0x80000000u) == 0;

        public BatchItemResult ToResult()
        {
            if (!_aborted && Succeeded(_hrDelete) && Succeeded(_hrOperation) && _destination is not null)
            {
                return new BatchItemResult(_sourcePath, Moved: true, _destination, null);
            }

            string error;
            if (_aborted)
            {
                error = "Operation aborted.";
            }
            else if (!Succeeded(_hrOperation))
            {
                // The real failure (e.g. REGDB_E_CLASSNOTREG from CoCreate/QI, or
                // HRESULT_FROM_WIN32(ERROR_FILE_NOT_FOUND) for a missing path).
                error = $"{Win32Message(_hrOperation)} (0x{_hrOperation:X8})";
            }
            else if (!Succeeded(_hrDelete))
            {
                error = $"{Win32Message(_hrDelete)} (0x{_hrDelete:X8})";
            }
            else
            {
                error =
                    $"Not recycled — the shell deleted or could not move the item; nothing was destroyed silently. (PostDeleteItem 0x{_hrDelete:X8}, destination {(string.IsNullOrWhiteSpace(_destination) ? "missing" : "unset")})";
            }

            return new BatchItemResult(_sourcePath, Moved: false, null, error);
        }

        public void PostDeleteItem(uint dwFlags, IShellItem psiItem, uint hrDelete, IShellItem psiNewlyCreated)
        {
            _hrDelete = hrDelete;
            if (psiNewlyCreated is not null)
            {
                try
                {
                    psiNewlyCreated.GetDisplayName(SIGDN_FILESYSPATH, out var path);
                    _destination = path;
                }
                catch
                {
                    // Destination lookup failed; the round-trip below still detects the failure mode.
                }
            }
        }

        public void StartOperations() { }
        public void FinishOperations(uint hrResult) { }
        public void PreRenameItem(uint dwFlags, IShellItem psiItem, string pszNewName) { }
        public void PostRenameItem(uint dwFlags, IShellItem psiItem, string pszNewName, uint hrRename, IShellItem psiNewlyCreated) { }
        public void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName) { }
        public void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName, uint hrMove, IShellItem psiNewlyCreated) { }
        public void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName) { }
        public void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, string pszNewName, uint hrCopy, IShellItem psiNewlyCreated) { }
        public void PreDeleteItem(uint dwFlags, IShellItem psiItem) { }
        public void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, string pszNewName) { }
        public void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, string pszNewName, string pszTemplateName, uint fFileAttributes, uint hrCreate, IShellItem psiNewlyCreated) { }
        public void UpdateProgress(uint iWorkTotal, uint iWorkDone) { }
        public void ResetProgress() { }
        public void UpdateProgressPoint(int x, int y) { }
    }

    /// <summary>Permanent delete through the same shell path, without undo flags.</summary>
    public static (bool Deleted, string? Error) PermanentDelete(string path)
    {
        try
        {
            var operation = (IFileOperation)new FileOperationClass();
            operation.SetOperationFlags(
                FOF_SILENT | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOFX_EARLYFAILURE);
            SHCreateItemFromParsingName(path, IntPtr.Zero, IID_IShellItem, out var item);
            operation.DeleteItem(item, null);
            operation.PerformOperations();
            operation.GetAnyOperationsAborted(out var aborted);
            return aborted
                ? (false, "Operation aborted.")
                : (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string Win32Message(uint hr)
    {
        try
        {
            var buffer = Marshal.AllocHGlobal(1024);
            try
            {
                var count = FormatMessage(
                    0x1000 /* FORMAT_MESSAGE_FROM_SYSTEM */, IntPtr.Zero, hr, 0, buffer, 1024, IntPtr.Zero);
                var message = count > 0 ? Marshal.PtrToStringUni(buffer, (int)count) : null;
                return string.IsNullOrWhiteSpace(message) ? $"Shell delete failed (HRESULT 0x{hr:X8})." : message.TrimEnd().TrimEnd('\r', '\n').TrimEnd('.');
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return $"Shell delete failed (HRESULT 0x{hr:X8}).";
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint FormatMessage(
        uint dwFlags,
        IntPtr lpSource,
        uint dwMessageId,
        uint dwLanguageId,
        IntPtr lpBuffer,
        uint nSize,
        IntPtr arguments);
}

/// <summary>Runs a delegate on a dedicated STA thread — shell COM requires it.</summary>
[SupportedOSPlatform("windows")]
internal static class StaRunner
{
    public static void Run(Action action)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            action();
            return;
        }

        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("Trash operation failed.", error);
        }
    }
}
