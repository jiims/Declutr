// Sends files to the Windows Recycle Bin, and refuses whenever Windows would erase them instead.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Declutr
{
    enum Fate { Recycled, Moved, Missing, Changed, NoBin, TooBig, BinFull, Failed }

    static class Recycle
    {
        public static string Explain(Fate f)
        {
            switch (f)
            {
                case Fate.Missing: return "It isn't there any more";
                case Fate.Changed: return "It changed after you swiped it, so look at it again";
                case Fate.NoBin: return "Windows can't put this in a Recycle Bin and would erase it for good";
                case Fate.TooBig: return "Too big for the Recycle Bin, so Windows would erase it for good";
                case Fate.BinFull: return "The Recycle Bin is full. Empty it in Windows, then try again";
                case Fate.Failed: return "Windows couldn't move it. It may be open in another app";
                default: return null;
            }
        }

        static Fate Check(Item i)
        {
            var f = new FileInfo(i.Path);
            if (!f.Exists) return Fate.Missing;
            return f.Length == i.Size && Store.Same(f.LastWriteTimeUtc, i.Written) ? Fate.Recycled : Fate.Changed;
        }

        /// <summary>Call from an STA thread.</summary>
        public static Fate Send(Item i)
        {
            try
            {
                Fate c = Check(i); if (c != Fate.Recycled) return c;
                Room room = Room.For(i.Path);
                if (!room.HasBin) return Fate.NoBin;
                c = Fits(i.Size, room.Used, room.Capacity); if (c != Fate.Recycled) return c;
                return Delete(i.Path);
            }
            catch (IOException) { return Fate.Failed; }
            catch (UnauthorizedAccessException) { return Fate.Failed; }
            catch (COMException) { return Fate.Failed; }
            catch (ArgumentException) { return Fate.Failed; }
        }

        // When the Recycle Bin runs over, Windows quietly erases the oldest things in it. Stop before that.
        public static Fate Fits(long size, long used, long capacity)
        {
            long usable = capacity - capacity / 50;
            return size > usable ? Fate.TooBig : used + size > usable ? Fate.BinFull : Fate.Recycled;
        }

        /// <summary>For drives without a Recycle Bin: into a folder beside the pictures, in the same subfolders. Nothing is overwritten.</summary>
        public static Fate MoveToPile(Item i, string root)
        {
            try
            {
                Fate c = Check(i); if (c != Fate.Recycled) return c;
                string r = root.TrimEnd('\\') + "\\";
                string rel = i.Path.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? i.Path.Substring(r.Length) : i.Name;
                string to = Path.Combine(r, Scanner.PileName, rel), dir = Path.GetDirectoryName(to), name = Path.GetFileNameWithoutExtension(to), ext = Path.GetExtension(to);
                Directory.CreateDirectory(dir);
                for (int n = 2; File.Exists(to); n++) to = Path.Combine(dir, name + " (" + n + ")" + ext);
                File.Move(i.Path, to);
                return Fate.Moved;
            }
            catch (IOException) { return Fate.Failed; }
            catch (UnauthorizedAccessException) { return Fate.Failed; }
        }

        /// <summary>For the Move key. Nothing is overwritten: a second file with the same name gets a number.</summary>
        public static Fate MoveTo(Item i, string folder, out string to)
        {
            to = null;
            try
            {
                Fate c = Check(i); if (c != Fate.Recycled) return c; if (!Directory.Exists(folder)) return Fate.Failed;
                string name = Path.GetFileNameWithoutExtension(i.Path), ext = Path.GetExtension(i.Path); to = Path.Combine(folder, name + ext); for (int n = 2; File.Exists(to); n++) to = Path.Combine(folder, name + " (" + n + ")" + ext);
                Patient(i.Path, to); return Fate.Moved;
            }
            catch (IOException) { return Fate.Failed; }
            catch (UnauthorizedAccessException) { return Fate.Failed; }
        }
        public static bool MoveBack(string from, string to)
        {
            try { if (!File.Exists(from) || File.Exists(to)) return false; Directory.CreateDirectory(Path.GetDirectoryName(to)); Patient(from, to); return true; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
        /// <summary>A preview or the player may still hold the file for a moment.</summary>
        static void Patient(string from, string to)
        {
            for (int n = 0; ; n++) try { File.Move(from, to); return; } catch (IOException e) { if ((e.HResult & 0xFFFF) != 32 || n >= 15) throw; System.Threading.Thread.Sleep(150); }
        }

        internal class Room
        {
            public bool HasBin; public long Capacity, Used;
            public static Room For(string path)
            {
                var none = new Room(); var root = new StringBuilder(1024);
                if (!GetVolumePathName(path, root, root.Capacity)) return none;
                string vol = root.ToString();
                if (GetDriveType(vol) != 3) return none;                         // 3 = fixed. Sticks, cards and network drives erase at once.
                foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                    using (var k = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer"))
                        if (k != null && Convert.ToInt64(k.GetValue("NoRecycleFiles", 0)) == 1) return none;

                ulong a, size, b; if (!GetDiskFreeSpaceEx(vol, out a, out size, out b)) return none;
                var o = new Room { HasBin = true, Capacity = (long)(size / 20) };  // Windows' own default is a little over 5%
                var guid = new StringBuilder(64);
                if (GetVolumeNameForVolumeMountPoint(vol, guid, guid.Capacity))
                {
                    string g = guid.ToString(); int at = g.IndexOf('{'), end = g.IndexOf('}');
                    if (at >= 0 && end > at)
                        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\" + g.Substring(at, end - at + 1)))
                            if (k != null)
                            {
                                if (Convert.ToInt64(k.GetValue("NukeOnDelete", 0)) == 1) return none;
                                object max = k.GetValue("MaxCapacity"); if (max != null) o.Capacity = Convert.ToInt64(max) * 1024 * 1024;
                            }
                }
                var info = new RbInfo(); info.cbSize = Marshal.SizeOf(typeof(RbInfo));
                if (SHQueryRecycleBin(vol, ref info) == 0) o.Used = info.i64Size;
                return o;
            }
        }

        static Fate Delete(string path)
        {
            var op = (IFileOperation)new FileOperation(); IShellItem item = null; uint cookie = 0;
            try
            {
                // undo + no "are you sure" (the app asked) + no progress or error windows + ask before erasing + always recycle
                op.SetOperationFlags(0x40 | 0x10 | 0x4 | 0x400 | 0x4000 | 0x80000);
                Guid iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item) != 0) return Fate.Failed;
                var sink = new Sink();
                op.Advise(sink, out cookie);
                op.DeleteItem(item, null);
                int hr = op.PerformOperations(); bool aborted; op.GetAnyOperationsAborted(out aborted);
                if (sink.Refused) return Fate.NoBin;
                return hr == 0 && !aborted && sink.Result >= 0 && !File.Exists(path) ? Fate.Recycled : Fate.Failed;
            }
            finally
            {
                if (cookie != 0) op.Unadvise(cookie);
                if (item != null) Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(op);
            }
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        class Sink : IFileOperationProgressSink
        {
            public bool Refused; public int Result = -1;
            // Windows says here whether it is about to recycle (0x80) or erase. Erasing is stopped.
            public int PreDeleteItem(uint flags, IShellItem item) { if ((flags & 0x80) != 0) return 0; Refused = true; return unchecked((int)0x80004004); }
            public int PostDeleteItem(uint flags, IShellItem item, int hr, IShellItem made) { Result = hr; return 0; }
            public int StartOperations() { return 0; }
            public int FinishOperations(int hr) { return 0; }
            public int PreRenameItem(uint f, IShellItem i, string n) { return 0; }
            public int PostRenameItem(uint f, IShellItem i, string n, int hr, IShellItem c) { return 0; }
            public int PreMoveItem(uint f, IShellItem i, IShellItem d, string n) { return 0; }
            public int PostMoveItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem c) { return 0; }
            public int PreCopyItem(uint f, IShellItem i, IShellItem d, string n) { return 0; }
            public int PostCopyItem(uint f, IShellItem i, IShellItem d, string n, int hr, IShellItem c) { return 0; }
            public int PreNewItem(uint f, IShellItem d, string n) { return 0; }
            public int PostNewItem(uint f, IShellItem d, string n, string t, uint a, int hr, IShellItem c) { return 0; }
            public int UpdateProgress(uint t, uint s) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }

        [StructLayout(LayoutKind.Sequential)] struct RbInfo { public int cbSize; public long i64Size, i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref RbInfo info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumePathName(string p, StringBuilder o, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetVolumeNameForVolumeMountPoint(string p, StringBuilder o, int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetDriveType(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetDiskFreeSpaceEx(string p, out ulong avail, out ulong total, out ulong free);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] internal static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid iid, out IShellItem item);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr bc, ref Guid h, ref Guid r, out IntPtr o);
        void GetParent(out IShellItem p);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        void GetAttributes(uint mask, out uint a);
        void Compare(IShellItem i, uint hint, out int order);
    }

    [ComImport, Guid("3ad05575-8857-4850-9277-11b85bdb8e09")] class FileOperation { }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string m);
        void SetProgressDialog(IntPtr d);
        void SetProperties(IntPtr p);
        void SetOwnerWindow(IntPtr w);
        void ApplyPropertiesToItem(IShellItem i);
        void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object i);
        void RenameItem(IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n, IFileOperationProgressSink s);
        void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object i, [MarshalAs(UnmanagedType.LPWStr)] string n);
        void MoveItem(IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, IFileOperationProgressSink s);
        void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object i, IShellItem d);
        void CopyItem(IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, IFileOperationProgressSink s);
        void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object i, IShellItem d);
        void DeleteItem(IShellItem i, IFileOperationProgressSink s);
        void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object i);
        void NewItem(IShellItem d, uint a, [MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string t, IFileOperationProgressSink s);
        [PreserveSig] int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport, ComVisible(true), Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hr);
        [PreserveSig] int PreRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n);
        [PreserveSig] int PostRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem c);
        [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n);
        [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem c);
        [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n);
        [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, int hr, IShellItem c);
        [PreserveSig] int PreDeleteItem(uint f, IShellItem i);
        [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int hr, IShellItem made);
        [PreserveSig] int PreNewItem(uint f, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n);
        [PreserveSig] int PostNewItem(uint f, IShellItem d, [MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string t, uint a, int hr, IShellItem c);
        [PreserveSig] int UpdateProgress(uint t, uint s);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
