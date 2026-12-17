// Uses the documented Shell interfaces (not ListView messages or process memory).
// Coordinates exposed by this library are physical screen pixels. Call on an STA thread.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DesktopAlign
{
    public sealed class IntPoint
    {
        public int X { get; set; }
        public int Y { get; set; }
        public IntPoint() { }
        public IntPoint(int x, int y) { X = x; Y = y; }
    }

    public sealed class IntRect
    {
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public bool Contains(int x, int y) { return x >= Left && x < Right && y >= Top && y < Bottom; }
    }

    public sealed class DisplayInfo
    {
        public string DeviceName { get; set; }
        public string DeviceId { get; set; }
        public bool IsPrimary { get; set; }
        public IntRect Bounds { get; set; }
        public IntRect WorkArea { get; set; }
        public uint DpiX { get; set; }
        public uint DpiY { get; set; }
    }

    public sealed class DesktopItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string ParsingName { get; set; }
        public IntPoint Position { get; set; }
        public IntPoint ViewPosition { get; set; }
        public bool IsWorkShortcut { get; set; }
    }

    public sealed class DesktopSnapshot
    {
        public List<DesktopItem> Items { get; set; }
        public List<DisplayInfo> Displays { get; set; }
        public DisplayInfo Primary { get; set; }
        public IntPoint ViewOrigin { get; set; }
        public IntPoint RawSpacing { get; set; }
        public uint ViewDpi { get; set; }
        public IntPoint Spacing { get; set; }
        public IntPoint GridOffset { get; set; }
        public int IconSize { get; set; }
        public int LogicalIconSize { get; set; }
        public bool AutoArrange { get; set; }
        public uint FolderFlags { get; set; }
        public uint ViewMode { get; set; }
    }

    public sealed class DesktopPlacement
    {
        public string Id { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
    }

    public sealed class DesktopGridMetrics
    {
        public IntPoint Spacing { get; private set; }
        public int IconSize { get; private set; }
        public IntPoint GridOffset { get; private set; }

        // GetSpacing describes the Shell view's DPI, which can remain at its startup/system
        // DPI after a monitor or scaling change. Desktop item positions already use screen
        // pixels: normalize only the grid metrics, never the captured/applied item positions.
        public static DesktopGridMetrics FromView(IntPoint rawSpacing, int logicalIconSize,
            uint viewDpi, uint monitorDpiX, uint monitorDpiY)
        {
            if (rawSpacing == null) throw new ArgumentNullException("rawSpacing");
            if (rawSpacing.X <= 0 || rawSpacing.Y <= 0 || logicalIconSize <= 0)
                throw new ArgumentOutOfRangeException("rawSpacing", "Icon and grid dimensions must be positive.");
            if (viewDpi == 0 || monitorDpiX == 0 || monitorDpiY == 0)
                throw new ArgumentOutOfRangeException("viewDpi", "View and monitor DPI must be positive.");
            int sx = ScaleMetric(rawSpacing.X, viewDpi, monitorDpiX);
            int sy = ScaleMetric(rawSpacing.Y, viewDpi, monitorDpiY);
            int icon = ScaleMetric(logicalIconSize, 96, monitorDpiX);
            if (sx <= 0 || sy <= 0 || icon <= 0 || icon > sx || icon > sy)
                throw new InvalidOperationException("Explorer reported inconsistent icon size and grid spacing.");
            return new DesktopGridMetrics {
                Spacing = new IntPoint(sx, sy), IconSize = icon,
                GridOffset = new IntPoint(Math.Max(0, (sx - icon) / 2), Math.Max(1, ScaleMetric(1, 96, monitorDpiY)))
            };
        }

        private static int ScaleMetric(int value, uint sourceDpi, uint targetDpi)
        {
            // Match positive Windows MulDiv rounding, including half-pixel values.
            return checked((int)Math.Round(value * (double)targetDpi / sourceDpi, MidpointRounding.AwayFromZero));
        }
    }

    public static class DesktopShortcutClassifier
    {
        private static readonly HashSet<string> DocumentExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".pdf", ".doc", ".docx", ".docm", ".dot", ".dotx", ".odt", ".rtf", ".txt", ".md", ".tex", ".bib",
            ".xls", ".xlsx", ".xlsm", ".xlsb", ".ods", ".csv", ".tsv", ".ppt", ".pptx", ".pptm", ".odp",
            ".one", ".onepkg", ".vsd", ".vsdx", ".mpp", ".xmind", ".mm", ".epub", ".djvu",
            ".sln", ".csproj", ".vcxproj", ".fsproj", ".vbproj", ".code-workspace", ".ipynb", ".rproj",
            ".dwg", ".dxf", ".sldprt", ".sldasm", ".slddrw", ".step", ".stp", ".iges", ".igs", ".stl",
            ".catpart", ".catproduct", ".prt", ".asm", ".cae", ".inp", ".3dm", ".blend", ".f3d", ".f3z",
            ".psd", ".ai", ".indd", ".afdesign", ".afphoto", ".afpub", ".prproj", ".aep", ".drp",
            ".song", ".flp", ".als", ".rpp", ".cpr", ".logicx", ".band", ".ptx", ".dawproject", ".aup3",
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".svg", ".heic",
            ".wav", ".mp3", ".flac", ".aac", ".m4a", ".ogg", ".mid", ".midi", ".mp4", ".mov", ".mkv", ".avi",
            ".zip", ".7z", ".rar", ".json", ".yaml", ".yml", ".xml", ".mat", ".h5", ".hdf5", ".dat"
        };
        private static readonly HashSet<string> ProgramExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
            ".msi", ".msp", ".msc", ".scr", ".cpl", ".dll", ".sys", ".lnk", ".url", ".appref-ms", ".application",
            ".hta", ".reg", ".py", ".pyw", ".sh", ".bash", ".zsh", ".fish", ".pl", ".rb", ".r", ".m", ".lua", ".jar"
        };

        // Pure classification: no existence checks, environment expansion, network access, or execution.
        // isDirectory comes from the shortcut's saved target attributes, never Directory.Exists(target).
        public static bool IsWorkTarget(string target, bool isDirectory)
        {
            if (String.IsNullOrWhiteSpace(target)) return false;
            string path = target.Trim();
            if (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"') path = path.Substring(1, path.Length - 2);
            if (String.IsNullOrWhiteSpace(path) || path.IndexOf('"') >= 0 || path.IndexOfAny(new[] { '\0', '\r', '\n', '*', '?', '<', '>', '|' }) >= 0) return false;
            // Permit a Windows drive prefix, but reject protocols, Shell namespaces, and alternate data streams.
            int colon = path.IndexOf(':');
            if (colon >= 0 && (colon != 1 || !Char.IsLetter(path[0]) || path.IndexOf(':', colon + 1) >= 0)) return false;
            string extension;
            try { extension = Path.GetExtension(path.TrimEnd('\\', '/')); }
            catch (ArgumentException) { return false; }
            // A folder may legitimately have a suffix such as .js; its saved directory flag wins.
            if (isDirectory) return true;
            if (ProgramExtensions.Contains(extension)) return false;
            return DocumentExtensions.Contains(extension);
        }

        // Called only for each item already enumerated in the desktop root. Never recursively enumerates.
        internal static bool IsWorkShortcut(string shortcutPath)
        {
            if (String.IsNullOrWhiteSpace(shortcutPath) || !shortcutPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
            // Do not read shortcuts themselves from UNC paths or mapped network drives.
            if (shortcutPath.Length < 3 || !Char.IsLetter(shortcutPath[0]) || shortcutPath[1] != ':' || shortcutPath[2] != '\\') return false;
            uint driveType = GetDriveType(shortcutPath.Substring(0, 3));
            if (driveType != 2 && driveType != 3 && driveType != 6) return false;
            object linkObject = null;
            try
            {
                if ((File.GetAttributes(shortcutPath) & FileAttributes.ReparsePoint) != 0) return false;
                byte[] header = new byte[28];
                using (var stream = new FileStream(shortcutPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length < 76) return false;
                    int read = 0;
                    while (read < header.Length)
                    {
                        int n = stream.Read(header, read, header.Length - read);
                        if (n == 0) return false;
                        read += n;
                    }
                }
                byte[] clsid = new byte[16];
                Array.Copy(header, 4, clsid, 0, clsid.Length);
                Guid shellLinkId = new Guid("00021401-0000-0000-C000-000000000046");
                if (BitConverter.ToUInt32(header, 0) != 76 || new Guid(clsid) != shellLinkId) return false;
                bool isDirectory = (BitConverter.ToUInt32(header, 24) & 0x10) != 0;
                linkObject = Activator.CreateInstance(Type.GetTypeFromCLSID(shellLinkId, true));
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)linkObject).Load(shortcutPath, 0); // STGM_READ
                var target = new StringBuilder(32768);
                // Null WIN32_FIND_DATA suppresses extra target information. Never call Resolve or Save.
                int result = ((IShellLinkPath)linkObject).GetPath(target, target.Capacity, IntPtr.Zero, 4); // SLGP_RAWPATH
                return result == 0 && IsWorkTarget(target.ToString(), isDirectory);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
            catch (COMException) { return false; }
            catch (ArgumentException) { return false; }
            finally { if (linkObject != null && Marshal.IsComObject(linkObject)) Marshal.ReleaseComObject(linkObject); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetDriveType(string root);

        // IShellLinkW's first method is enough for reading the stored target.
        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellLinkPath
        {
            [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int count, IntPtr findData, uint flags);
        }
    }

    public static class DesktopShell
    {
        // Reading a snapshot has no desktop mutation side effects.
        public static DesktopSnapshot Capture()
        {
            RequireSta();
            using (var dpi = new DpiScope())
            using (var shell = new ShellSession())
            {
                DesktopSnapshot snapshot = CaptureSettings(shell);
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int count;
                Check(shell.View.ItemCount(2, out count)); // SVGIO_ALLVIEW
                for (int index = 0; index < count; ++index)
                {
                    IntPtr pidl = IntPtr.Zero;
                    object itemObject = null;
                    try
                    {
                        Check(shell.View.Item(index, out pidl));
                        itemObject = shell.GetItemFromPidl(pidl);
                        var item = (IShellItem)itemObject;
                        string parsing = DisplayName(item, 0x80028000); // SIGDN_DESKTOPABSOLUTEPARSING
                        if (String.IsNullOrEmpty(parsing) || !ids.Add(parsing))
                            throw new InvalidOperationException("Desktop contains an item without a unique parsing identity.");
                        NativePoint point;
                        Check(shell.View.GetItemPosition(pidl, out point));
                        snapshot.Items.Add(new DesktopItem {
                            Id = parsing, ParsingName = parsing, Name = DisplayName(item, 0),
                            ViewPosition = new IntPoint(point.X, point.Y),
                            Position = new IntPoint(point.X + snapshot.ViewOrigin.X, point.Y + snapshot.ViewOrigin.Y),
                            IsWorkShortcut = DesktopShortcutClassifier.IsWorkShortcut(parsing)
                        });
                    }
                    finally
                    {
                        if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
                        Release(itemObject);
                    }
                }
                // Preserve the existing native grid phase where it is observable.
                // Only positions on the current primary display contribute to this estimate.
                snapshot.GridOffset = EstimateGridOffset(snapshot);
                return snapshot;
            }
        }

        // All requested IDs must still exist; all destinations must be on the primary work area.
        // Partial plans are allowed. Caller owns collision checks, backup, and post-apply verification.
        // No files are moved, opened, renamed, or deleted.
        public static void Apply(IList<DesktopPlacement> placements, bool disableAutoArrange)
        {
            Apply(placements, disableAutoArrange, null);
        }

        // Passing the planning snapshot also rejects a changed monitor/DPI/grid before mutation.
        public static void Apply(IList<DesktopPlacement> placements, bool disableAutoArrange, DesktopSnapshot expected)
        {
            RequireSta();
            if (placements == null) throw new ArgumentNullException("placements");
            if (placements.Count == 0) return;
            using (var dpi = new DpiScope())
            using (var shell = new ShellSession())
            {
                var current = CaptureSettings(shell);
                if (expected != null && !SameConfiguration(current, expected))
                    throw new InvalidOperationException("The display or desktop grid changed. Capture a new snapshot and plan again.");
                if (current.AutoArrange && !disableAutoArrange)
                    throw new InvalidOperationException("Desktop auto-arrange is enabled. Disable it before arranging icons.");
                var wanted = new Dictionary<string, DesktopPlacement>(StringComparer.OrdinalIgnoreCase);
                foreach (DesktopPlacement p in placements)
                {
                    if (p == null || String.IsNullOrEmpty(p.Id) || wanted.ContainsKey(p.Id))
                        throw new ArgumentException("Every placement must have a unique nonempty ID.", "placements");
                    if (!current.Primary.WorkArea.Contains(p.X, p.Y) ||
                        !current.Primary.WorkArea.Contains(checked(p.X + current.IconSize - 1), checked(p.Y + current.IconSize - 1)))
                        throw new InvalidOperationException("Destination is outside the primary display work area: " + p.Id);
                    wanted.Add(p.Id, p);
                }
                var pidls = new List<IntPtr>();
                var points = new List<NativePoint>();
                try
                {
                    int count;
                    Check(shell.View.ItemCount(2, out count));
                    for (int index = 0; index < count; ++index)
                    {
                        object itemObject = null;
                        IntPtr pidl = IntPtr.Zero;
                        try
                        {
                            Check(shell.View.Item(index, out pidl));
                            itemObject = shell.GetItemFromPidl(pidl);
                            string id = DisplayName((IShellItem)itemObject, 0x80028000);
                            DesktopPlacement placement;
                            if (!wanted.TryGetValue(id, out placement)) continue;
                            pidls.Add(pidl);
                            pidl = IntPtr.Zero; // ownership transferred to pidls
                            points.Add(new NativePoint { X = placement.X - current.ViewOrigin.X, Y = placement.Y - current.ViewOrigin.Y });
                            wanted.Remove(id);
                        }
                        finally { Release(itemObject); if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
                    }
                    if (wanted.Count != 0)
                        throw new InvalidOperationException("Desktop items changed since planning. Capture a new snapshot before applying.");
                    if (!SameConfiguration(current, CaptureSettings(shell)))
                        throw new InvalidOperationException("The display changed while preparing the layout. Nothing was moved.");
                    // Validate everything before changing even the auto-arrange flag.
                    if (current.AutoArrange)
                    {
                        Check(shell.View.SetCurrentFolderFlags(1, 0)); // FWF_AUTOARRANGE only
                        int auto = shell.View.GetAutoArrange();
                        if (auto < 0) Check(auto);
                        if (auto == 0) throw new InvalidOperationException("Explorer did not disable auto-arrange.");
                    }
                    // SVSI_POSITIONITEM | SVSI_NOSTATECHANGE: preserve selection and focus.
                    Check(shell.View.SelectAndPositionItems((uint)pidls.Count, pidls.ToArray(), points.ToArray(), 0x80000080));
                }
                finally { foreach (IntPtr pidl in pidls) if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
            }
        }

        private static DesktopSnapshot CaptureSettings(ShellSession shell)
        {
            NativePoint spacing;
            Check(shell.View.GetSpacing(out spacing));
            if (spacing.X <= 0 || spacing.Y <= 0) Check(shell.View.GetDefaultSpacing(out spacing));
            if (spacing.X <= 0 || spacing.Y <= 0) throw new InvalidOperationException("Explorer did not expose a usable icon grid.");
            uint viewMode, flags;
            int iconSize;
            Check(shell.View.GetViewModeAndIconSize(out viewMode, out iconSize));
            Check(shell.View.GetCurrentFolderFlags(out flags));
            int auto = shell.View.GetAutoArrange();
            if (auto < 0) Check(auto);
            IntPtr hwnd;
            Check(((IShellView)shell.ViewObject).GetWindow(out hwnd));
            NativePoint origin = new NativePoint();
            if (!Native.ClientToScreen(hwnd, ref origin)) throw new System.ComponentModel.Win32Exception();
            uint viewDpi = Native.GetDpiForWindow(hwnd);
            if (viewDpi == 0) throw new InvalidOperationException("Explorer view DPI is unavailable.");
            List<DisplayInfo> displays = ReadDisplays();
            DisplayInfo primary = displays.Find(delegate(DisplayInfo d) { return d.IsPrimary; });
            if (primary == null) throw new InvalidOperationException("No primary display was found.");
            var rawSpacing = new IntPoint(spacing.X, spacing.Y);
            DesktopGridMetrics grid = DesktopGridMetrics.FromView(rawSpacing, iconSize, viewDpi, primary.DpiX, primary.DpiY);
            if (primary.WorkArea.Width <= 0 || primary.WorkArea.Height <= 0 ||
                primary.WorkArea.Left < primary.Bounds.Left || primary.WorkArea.Top < primary.Bounds.Top ||
                primary.WorkArea.Right > primary.Bounds.Right || primary.WorkArea.Bottom > primary.Bounds.Bottom)
                throw new InvalidOperationException("Primary display work area is invalid.");
            return new DesktopSnapshot {
                Items = new List<DesktopItem>(), Displays = displays, Primary = primary,
                ViewOrigin = new IntPoint(origin.X, origin.Y), RawSpacing = rawSpacing, ViewDpi = viewDpi,
                Spacing = grid.Spacing, IconSize = grid.IconSize, LogicalIconSize = iconSize,
                GridOffset = grid.GridOffset,
                AutoArrange = (auto == 0), FolderFlags = flags, ViewMode = viewMode
            };
        }

        private static bool SameConfiguration(DesktopSnapshot a, DesktopSnapshot b)
        {
            if (a == null || b == null || a.Primary == null || b.Primary == null || a.Spacing == null || b.Spacing == null || a.ViewOrigin == null || b.ViewOrigin == null) return false;
            IntRect ar = a.Primary.WorkArea, br = b.Primary.WorkArea;
            return ar != null && br != null && String.Equals(a.Primary.DeviceId, b.Primary.DeviceId, StringComparison.OrdinalIgnoreCase) &&
                ar.Left == br.Left && ar.Top == br.Top && ar.Right == br.Right && ar.Bottom == br.Bottom &&
                a.Primary.DpiX == b.Primary.DpiX && a.Primary.DpiY == b.Primary.DpiY && a.IconSize == b.IconSize &&
                a.Spacing.X == b.Spacing.X && a.Spacing.Y == b.Spacing.Y && a.ViewOrigin.X == b.ViewOrigin.X && a.ViewOrigin.Y == b.ViewOrigin.Y;
        }

        private static IntPoint EstimateGridOffset(DesktopSnapshot snapshot)
        {
            var xCounts = new Dictionary<int, int>();
            var yCounts = new Dictionary<int, int>();
            int bestX = snapshot.GridOffset.X, bestY = snapshot.GridOffset.Y, bestXC = 1, bestYC = 1;
            foreach (DesktopItem item in snapshot.Items)
            {
                if (!snapshot.Primary.WorkArea.Contains(item.Position.X, item.Position.Y)) continue;
                int x = ((item.Position.X - snapshot.Primary.WorkArea.Left) % snapshot.Spacing.X + snapshot.Spacing.X) % snapshot.Spacing.X;
                int y = ((item.Position.Y - snapshot.Primary.WorkArea.Top) % snapshot.Spacing.Y + snapshot.Spacing.Y) % snapshot.Spacing.Y;
                int xc, yc;
                xCounts.TryGetValue(x, out xc); yCounts.TryGetValue(y, out yc);
                xCounts[x] = ++xc; yCounts[y] = ++yc;
                if (xc > bestXC) { bestXC = xc; bestX = x; }
                if (yc > bestYC) { bestYC = yc; bestY = y; }
            }
            return new IntPoint(bestX, bestY);
        }

        private static List<DisplayInfo> ReadDisplays()
        {
            var result = new List<DisplayInfo>();
            Exception callbackFailure = null;
            Native.MonitorEnum callback = delegate(IntPtr monitor, IntPtr dc, ref NativeRect bounds, IntPtr data)
            {
                try
                {
                    var info = new Native.MonitorInfo();
                    info.Size = Marshal.SizeOf(typeof(Native.MonitorInfo));
                    if (!Native.GetMonitorInfo(monitor, ref info)) throw new System.ComponentModel.Win32Exception();
                    uint dpiX = 96, dpiY = 96;
                    int dpiResult = Native.GetDpiForMonitor(monitor, 0, out dpiX, out dpiY);
                    if (dpiResult < 0) Check(dpiResult);
                    var device = new Native.DisplayDevice();
                    device.Size = Marshal.SizeOf(typeof(Native.DisplayDevice));
                    string deviceId = info.Device;
                    if (Native.EnumDisplayDevices(info.Device, 0, ref device, 1) && !String.IsNullOrEmpty(device.DeviceID))
                        deviceId = device.DeviceID;
                    result.Add(new DisplayInfo {
                        DeviceName = info.Device, DeviceId = deviceId, IsPrimary = (info.Flags & 1) != 0,
                        Bounds = ToRect(info.Bounds), WorkArea = ToRect(info.Work), DpiX = dpiX, DpiY = dpiY
                    });
                    return true;
                }
                catch (Exception ex) { callbackFailure = ex; return false; }
            };
            bool ok = Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
            GC.KeepAlive(callback);
            if (callbackFailure != null) throw callbackFailure;
            if (!ok) throw new System.ComponentModel.Win32Exception();
            return result;
        }

        private static IntRect ToRect(NativeRect r) { return new IntRect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom }; }
        private static string DisplayName(IShellItem item, uint kind)
        {
            IntPtr text = IntPtr.Zero;
            try { Check(item.GetDisplayName(kind, out text)); return Marshal.PtrToStringUni(text); }
            finally { if (text != IntPtr.Zero) Marshal.FreeCoTaskMem(text); }
        }
        private static void RequireSta()
        {
            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
                throw new InvalidOperationException("DesktopShell must be called from an STA thread.");
        }
        private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        private static void Release(object obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }

        private sealed class DpiScope : IDisposable
        {
            private IntPtr previous;
            public DpiScope()
            {
                previous = Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
                if (previous == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            }
            public void Dispose() { if (previous != IntPtr.Zero) { Native.SetThreadDpiAwarenessContext(previous); previous = IntPtr.Zero; } }
        }

        private sealed class ShellSession : IDisposable
        {
            private object windows, desktop, browser, folder;
            public object ViewObject;
            public IFolderView2 View;
            public ShellSession()
            {
                try
                {
                    Type t = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true);
                    windows = Activator.CreateInstance(t);
                    object[] args = { 0, null, 8, 0, 1 }; // CSIDL_DESKTOP, VT_EMPTY, SWC_DESKTOP, hwnd, SWFO_NEEDDISPATCH
                    var refs = new ParameterModifier(5);
                    refs[0] = true; refs[1] = true; refs[3] = true;
                    desktop = t.InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows, args, new[] { refs }, null, null);
                    if (desktop == null) throw new InvalidOperationException("Explorer desktop view is not available.");
                    Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
                    Guid browserId = typeof(IShellBrowser).GUID;
                    Check(((IComServiceProvider)desktop).QueryService(ref service, ref browserId, out browser));
                    Check(((IShellBrowser)browser).QueryActiveShellView(out ViewObject));
                    View = (IFolderView2)ViewObject;
                    Guid folderId = new Guid("000214E6-0000-0000-C000-000000000046"); // IShellFolder
                    Check(View.GetFolder(ref folderId, out folder));
                }
                catch { Dispose(); throw; }
            }
            public object GetItemFromPidl(IntPtr pidl)
            {
                Guid iid = typeof(IShellItem).GUID;
                object item;
                Check(Native.SHCreateItemWithParent(IntPtr.Zero, folder, pidl, ref iid, out item));
                return item;
            }
            public void Dispose()
            {
                View = null;
                Release(folder); folder = null;
                Release(ViewObject); ViewObject = null;
                Release(browser); browser = null;
                Release(desktop); desktop = null;
                Release(windows); windows = null;
            }
        }

        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }

        private static class Native
        {
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            internal struct MonitorInfo
            {
                public int Size;
                public NativeRect Bounds, Work;
                public uint Flags;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
            }
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            internal struct DisplayDevice
            {
                public int Size;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
                public uint StateFlags;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
                [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
            }
            internal delegate bool MonitorEnum(IntPtr monitor, IntPtr dc, ref NativeRect bounds, IntPtr data);
            [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
            [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr window);
            [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
            [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnum callback, IntPtr data);
            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice info, uint flags);
            [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
            [DllImport("shell32.dll")] internal static extern int SHCreateItemWithParent(IntPtr parentPidl, [MarshalAs(UnmanagedType.Interface)] object parent, IntPtr childPidl, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object item);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IComServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
        }

        // Slots 3-15, including IOleWindow's two methods.
        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            [PreserveSig] int GetWindow(out IntPtr hwnd);
            [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enter);
            [PreserveSig] int InsertMenusSB(IntPtr menu, IntPtr widths);
            [PreserveSig] int SetMenuSB(IntPtr menu, IntPtr oleMenu, IntPtr window);
            [PreserveSig] int RemoveMenusSB(IntPtr menu);
            [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string text);
            [PreserveSig] int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool enable);
            [PreserveSig] int TranslateAcceleratorSB(IntPtr message, ushort id);
            [PreserveSig] int BrowseObject(IntPtr pidl, uint flags);
            [PreserveSig] int GetViewStateStream(uint mode, out IntPtr stream);
            [PreserveSig] int GetControlWindow(uint id, out IntPtr window);
            [PreserveSig] int SendControlMsg(uint id, uint message, IntPtr wparam, IntPtr lparam, out IntPtr result);
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object view);
        }

        // Only the prefix is needed; this does not change its native vtable.
        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellView
        {
            [PreserveSig] int GetWindow(out IntPtr hwnd);
            [PreserveSig] int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool enter);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            [PreserveSig] int GetAttributes(uint mask, out uint attributes);
            [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
        }

        // Flattened IFolderView2 vtable. IFolderView's 14 methods must precede all extensions.
        [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView2
        {
            [PreserveSig] int GetCurrentViewMode(out uint mode);
            [PreserveSig] int SetCurrentViewMode(uint mode);
            [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object folder);
            [PreserveSig] int Item(int index, out IntPtr pidl);
            [PreserveSig] int ItemCount(uint flags, out int count);
            [PreserveSig] int Items(uint flags, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object items);
            [PreserveSig] int GetSelectionMarkedItem(out int index);
            [PreserveSig] int GetFocusedItem(out int index);
            [PreserveSig] int GetItemPosition(IntPtr pidl, out NativePoint point);
            [PreserveSig] int GetSpacing(out NativePoint spacing);
            [PreserveSig] int GetDefaultSpacing(out NativePoint spacing);
            [PreserveSig] int GetAutoArrange();
            [PreserveSig] int SelectItem(int index, uint flags);
            [PreserveSig] int SelectAndPositionItems(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativePoint[] points, uint flags);
            [PreserveSig] int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool ascending);
            [PreserveSig] int GetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] out bool ascending);
            [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
            [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr key, IntPtr value);
            [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
            [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string properties);
            [PreserveSig] int SetText(int type, [MarshalAs(UnmanagedType.LPWStr)] string text);
            [PreserveSig] int SetCurrentFolderFlags(uint mask, uint flags);
            [PreserveSig] int GetCurrentFolderFlags(out uint flags);
            [PreserveSig] int GetSortColumnCount(out int count);
            [PreserveSig] int SetSortColumns(IntPtr columns, int count);
            [PreserveSig] int GetSortColumns(IntPtr columns, int count);
            [PreserveSig] int GetItem(int index, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object item);
            [PreserveSig] int GetVisibleItem(int start, [MarshalAs(UnmanagedType.Bool)] bool previous, out int item);
            [PreserveSig] int GetSelectedItem(int start, out int item);
            [PreserveSig] int GetSelection([MarshalAs(UnmanagedType.Bool)] bool noneImpliesFolder, [MarshalAs(UnmanagedType.Interface)] out object selection);
            [PreserveSig] int GetSelectionState(IntPtr pidl, out uint flags);
            [PreserveSig] int InvokeVerbOnSelection([MarshalAs(UnmanagedType.LPStr)] string verb);
            [PreserveSig] int SetViewModeAndIconSize(uint mode, int size);
            [PreserveSig] int GetViewModeAndIconSize(out uint mode, out int size);
        }
    }
}
