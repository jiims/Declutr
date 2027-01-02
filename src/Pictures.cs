// Loads pictures on background threads: small ones for lists, large ones for cards.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Declutr
{
    class Pictures
    {
        class Job { public Item Item; public int Size, Page; public Action<BitmapSource> Then; public Func<bool> Wanted; }
        readonly LinkedList<Job> jobs = new LinkedList<Job>(), papers = new LinkedList<Job>();      // documents have their own threads: drawing one can take a second, and photos mustn't wait for it
        readonly Dictionary<string, LinkedListNode<KeyValuePair<string, BitmapSource>>> cache = new Dictionary<string, LinkedListNode<KeyValuePair<string, BitmapSource>>>();
        readonly LinkedList<KeyValuePair<string, BitmapSource>> recent = new LinkedList<KeyValuePair<string, BitmapSource>>();
        long cached; const long CacheLimit = 250L << 20;
        readonly Dispatcher ui;
        public const int Card = 1600, Thumb = 256;

        public Pictures(Dispatcher d)
        {
            ui = d;
            for (int n = Math.Max(3, Math.Min(6, Environment.ProcessorCount / 2)); n > 0; n--) Start(jobs, 0);
            for (int n = 0; n < 2; n++) Start(papers, 16 << 20);
        }

        void Start(LinkedList<Job> from, int stack) { var t = new Thread(() => Work(from), stack); t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.SetApartmentState(ApartmentState.STA); t.Start(); }

        static string Id(Item i, int size, int page) { return size + "|" + page + "|" + i.Written.Ticks + "|" + i.Path; }

        /// <summary>The newest request goes first. "wanted" lets a row or card that has left the screen drop out.</summary>
        public void Get(Item i, int size, Action<BitmapSource> then, Func<bool> wanted, bool last = false, int page = 0)
        {
            BitmapSource hit = Cached(Id(i, size, page));
            if (hit != null) { then(hit); return; }
            var j = new Job { Item = i, Size = size, Page = page, Then = then, Wanted = wanted }; var to = i.Paper != null ? papers : jobs;
            lock (to) { if (last) to.AddLast(j); else to.AddFirst(j); Monitor.Pulse(to); }
        }

        BitmapSource Cached(string id)
        {
            lock (cache)
            {
                LinkedListNode<KeyValuePair<string, BitmapSource>> n;
                if (!cache.TryGetValue(id, out n)) return null;
                recent.Remove(n); recent.AddFirst(n); return n.Value.Value;
            }
        }
        static long Weight(BitmapSource b) { return b.PixelWidth * 4L * b.PixelHeight; }

        void Work(LinkedList<Job> jobs)
        {
            while (true)
            {
                Job j;
                lock (jobs) { while (jobs.Count == 0) Monitor.Wait(jobs); j = jobs.First.Value; jobs.RemoveFirst(); }
                BitmapSource b = null;
                try
                {
                    if (!j.Wanted()) continue;
                    string id = Id(j.Item, j.Size, j.Page);
                    b = Cached(id);
                    if (b == null)
                    {
                        if (!File.Exists(j.Item.Path)) j.Item.Missing = true;
                        else b = j.Item.Paper != null ? Paper.Page(j.Item, j.Page, j.Size) : j.Size > Thumb && !j.Item.Video && !Media.NeedsShell(j.Item.Path) ? Large(j.Item.Path, j.Size) ?? Shell(j.Item.Path, j.Size) : Shell(j.Item.Path, j.Size);
                        if (b != null) lock (cache) if (!cache.ContainsKey(id))
                        {
                            cache[id] = recent.AddFirst(new KeyValuePair<string, BitmapSource>(id, b)); cached += Weight(b);
                            while (cached > CacheLimit && recent.Count > 4) { var old = recent.Last; cached -= Weight(old.Value.Value); cache.Remove(old.Value.Key); recent.RemoveLast(); }
                        }
                    }
                }
                catch (Exception) { b = null; }      // a broken file must not stop the loader; the card says it can't be shown
                var got = b; var then = j.Then;
                ui.BeginInvoke(DispatcherPriority.Normal, new Action(() => then(got)));
            }
        }

        [ThreadStatic] public static bool Quiet;      // for a check in the background, see Polite
        static FileStream Open(string p) { var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); if (Quiet) Polite.Read(f, true); return f; }

        /// <summary>For comparing photos. Also says how big the photo really is, or 0 when only a preview could be had.</summary>
        public static BitmapSource Decode(string path, int max, out int w, out int h, out long taken) { w = h = 0; taken = 0; return (Media.NeedsShell(path) ? null : Large(path, max, out w, out h, out taken)) ?? Shell(path, max); }
        static BitmapSource Large(string path, int max) { int w, h; long taken; return Large(path, max, out w, out h, out taken); }
        static BitmapSource Large(string path, int max, out int w, out int h, out long taken)
        {
            w = h = 0; taken = 0;
            try
            {
                int turn = 1;
                using (var f = Open(path))
                {
                    var frame = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                    w = frame.PixelWidth; h = frame.PixelHeight;
                    try { var m = frame.Metadata as BitmapMetadata; if (m != null) { object o = m.GetQuery("System.Photo.Orientation"); if (o != null) turn = Convert.ToInt32(o); o = m.GetQuery("System.Photo.DateTaken"); if (o is System.Runtime.InteropServices.ComTypes.FILETIME) { var at = (System.Runtime.InteropServices.ComTypes.FILETIME)o; taken = DateTime.FromFileTimeUtc((long)at.dwHighDateTime << 32 | (uint)at.dwLowDateTime).Ticks; } } }
                    catch (Exception) { }           // many formats have no such note
                }
                var b = new BitmapImage();
                using (var f = Open(path))
                {
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    if (Math.Max(w, h) > max) { if (w >= h) b.DecodePixelWidth = max; else b.DecodePixelHeight = max; }
                    b.StreamSource = f; b.EndInit(); 
                }
                b.Freeze();
                var t = new TransformGroup();
                if (turn == 2 || turn == 4 || turn == 5 || turn == 7) t.Children.Add(new ScaleTransform(-1, 1));
                double a = turn == 3 || turn == 4 ? 180 : turn == 6 || turn == 7 ? 90 : turn == 8 || turn == 5 ? 270 : 0;
                if (a != 0) t.Children.Add(new RotateTransform(a));
                if (a == 90 || a == 270) { int x = w; w = h; h = x; }
                if (t.Children.Count == 0) return b;
                var r = new CachedBitmap(new TransformedBitmap(b, t), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); r.Freeze(); return r;
            }
            catch (Exception) { return null; }       // Windows may still have a preview for it
        }

        static BitmapSource Shell(string path, int size)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID; IShellItemImageFactory f; IntPtr bmp = IntPtr.Zero;
            if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f) != 0) return null;
            try
            {
                if (f.GetImage(new SizeI { W = size, H = size }, 0x8 /* a preview, never an icon */, out bmp) != 0) return null;
                var b = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze(); return b;
            }
            finally { if (bmp != IntPtr.Zero) DeleteObject(bmp); Marshal.ReleaseComObject(f); }
        }

        [StructLayout(LayoutKind.Sequential)] struct SizeI { public int W, H; }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SizeI s, int flags, out IntPtr bmp); }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid iid, out IShellItemImageFactory f);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    }

    static class FolderPicker
    {
        public static string Ask(Window owner, string start, string title = "Choose a folder")
        {
            var d = (IFileOpenDialog)new FileOpenDialog();
            try
            {
                uint o; d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40);       // folders only, real ones only
                d.SetTitle(title);
                IShellItem at; Guid iid = typeof(IShellItem).GUID;
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start) && Recycle.SHCreateItemFromParsingName(start, IntPtr.Zero, ref iid, out at) == 0) d.SetFolder(at);
                if (d.Show(new WindowInteropHelper(owner).Handle) != 0) return null;
                IShellItem r; string p; d.GetResult(out r); r.GetDisplayName(0x80058000, out p); return p;
            }
            finally { Marshal.ReleaseComObject(d); }
        }
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialog { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint n, IntPtr t); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i);
            void Advise(IntPtr e, out uint c); void Unadvise(uint c);
            void SetOptions(uint o); void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string n); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string n);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string t); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string t); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string t);
            void GetResult(out IShellItem i);
        }
    }
}
