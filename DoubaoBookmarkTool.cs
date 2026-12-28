// 豆包定位小助手 v1.1.1
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;

namespace DoubaoBookmarkTool
{
    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref uint pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, uint dx, uint dy, int dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT Point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        // 任务栏/任务切换器短暂抢到前台时，不算用户离开了豆包。
        public static bool IsShellWindow(IntPtr hwnd)
        {
            StringBuilder sb = new StringBuilder(128);
            GetClassName(hwnd, sb, sb.Capacity);
            string c = sb.ToString();
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "NotifyIconOverflowWindow" || c == "TaskListThumbnailWnd"
                || c == "MultitaskingViewFrame" || c == "XamlExplorerHostIslandWindow" || c == "ForegroundStaging";
        }

        public static bool IsDoubaoProcess(int pid)
        {
            if (pid <= 0 || pid == Process.GetCurrentProcess().Id) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string n = p.ProcessName;
                    return n.StartsWith("doubao", StringComparison.OrdinalIgnoreCase) && n.IndexOf("bookmark", StringComparison.OrdinalIgnoreCase) < 0;
                }
            }
            catch { return false; }
        }

        // 句柄仍存在，且“现在”拥有它的进程仍是豆包（防 HWND 复用）。
        public static bool IsDoubaoWindow(IntPtr hwnd)
        {
            return hwnd != IntPtr.Zero && IsWindow(hwnd) && IsDoubaoProcess(GetPid(hwnd));
        }

        public static string GetTitle(IntPtr hwnd)
        {
            try
            {
                int len = GetWindowTextLength(hwnd);
                StringBuilder sb = new StringBuilder(Math.Max(64, len + 2));
                GetWindowText(hwnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch
            {
                return "";
            }
        }

        public static int GetPid(IntPtr hwnd)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            return (int)pid;
        }

        public static void BringToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            if (IsIconic(hwnd)) ShowWindowAsync(hwnd, 9);
            IntPtr fg = GetForegroundWindow();
            uint fgThread = GetWindowThreadProcessId(fg, IntPtr.Zero);
            uint curThread = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (fgThread != curThread)
                {
                    attached = AttachThreadInput(curThread, fgThread, true);
                }
                SetForegroundWindow(hwnd);
                BringWindowToTop(hwnd);
            }
            catch
            {
            }
            finally
            {
                if (attached) AttachThreadInput(curThread, fgThread, false);
            }
        }

        public static List<IntPtr> FindDoubaoWindows()
        {
            List<IntPtr> result = new List<IntPtr>();
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                try
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    RECT rc;
                    GetWindowRect(hWnd, out rc);
                    int w = rc.Right - rc.Left;
                    int h = rc.Bottom - rc.Top;
                    if (w < 500 || h < 350) return true;

                    if (IsDoubaoWindow(hWnd)) result.Add(hWnd);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static IntPtr PickDefaultTarget()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && IsDoubaoWindow(fg)) return fg;
            List<IntPtr> list = FindDoubaoWindows();
            IntPtr best = IntPtr.Zero;
            long bestArea = 0;
            foreach (IntPtr h in list)
            {
                RECT rc;
                GetWindowRect(h, out rc);
                long area = (long)(rc.Right - rc.Left) * (rc.Bottom - rc.Top);
                if (area > bestArea)
                {
                    bestArea = area;
                    best = h;
                }
            }
            return best;
        }
    }

    public class ScrollSnapshot
    {
        public bool Valid { get; set; }
        public double Percent { get; set; }
        public double ViewSize { get; set; }
        public double ViewHeight { get; set; }
        public double ScrollTopPx { get; set; }
    }

    public class BookmarkData
    {
        public long TargetHandle { get; set; }
        public int TargetProcessId { get; set; }
        public string TargetWindowTitle { get; set; }
        public string SelectedText { get; set; }
        public string NormalizedText { get; set; }
        public string HeadAnchor { get; set; }
        public string TailAnchor { get; set; }
        public string ContextBefore { get; set; }
        public string ContextAfter { get; set; }
        public List<string> Candidates { get; set; }
        public ScrollSnapshot Scroll { get; set; }
        public string Preview { get; set; }
        public string CreatedAt { get; set; }
        public string Id { get; set; }
        public void FillAnchors()
        {
            string n = Engine.Norm(this.SelectedText);
            this.NormalizedText = n;
            this.HeadAnchor = n.Length <= 13 ? n : n.Substring(0, 13);
            this.TailAnchor = n.Length <= 13 ? n : n.Substring(n.Length - 13);
        }
        public override string ToString()
        {
            string p = string.IsNullOrEmpty(this.Preview) ? (this.SelectedText ?? "") : this.Preview;
            if (p.Length > 24) p = p.Substring(0, 24);
            return p;
        }
    }

    public static class BookmarkStore
    {
        private static readonly object Sync = new object();
        public const int MaxItems = 20;

        public static string StorePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DoubaoBookmarkHelper", "bookmarks.json");
            }
        }

        public static string LoadWarning = "";
        private static bool _blockSave = false;

        private static List<BookmarkData> ReadFile(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("文件为空");
            List<BookmarkData> list = new JavaScriptSerializer().Deserialize<List<BookmarkData>>(json);
            if (list == null) throw new InvalidDataException("内容无法解析");
            List<BookmarkData> valid = new List<BookmarkData>();
            foreach (BookmarkData b in list)
            {
                if (b == null || string.IsNullOrWhiteSpace(b.SelectedText)) continue;
                if (string.IsNullOrEmpty(b.Id)) b.Id = Guid.NewGuid().ToString("N");
                if (b.Candidates == null || b.Candidates.Count == 0) b.Candidates = new List<string> { b.SelectedText };
                b.FillAnchors();
                valid.Add(b);
            }
            return valid;
        }

        public static List<BookmarkData> Load()
        {
            lock (Sync)
            {
                string p = StorePath;
                string bak = p + ".bak";
                if (!File.Exists(p) && !File.Exists(bak)) return new List<BookmarkData>();
                try { return ReadFile(p); }
                catch (Exception ex)
                {
                    // 损坏的原文件先留底，避免下一次保存把它覆盖掉。
                    try
                    {
                        if (File.Exists(p)) File.Copy(p, p + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true);
                        LoadWarning = "书签文件读取异常（原文件已留底）：" + ex.Message;
                    }
                    catch
                    {
                        _blockSave = true;
                        LoadWarning = "书签文件读不了，已暂停写入以免覆盖：" + ex.Message;
                    }
                    try { return ReadFile(bak); }
                    catch { return new List<BookmarkData>(); }
                }
            }
        }

        // 写临时文件 -> 回读校验 -> 原子替换。只有全部成功才返回 true。
        public static bool Save(List<BookmarkData> list, out string error)
        {
            lock (Sync)
            {
                error = "";
                if (_blockSave) { error = "原书签文件无法读取，请检查后重启小助手"; return false; }
                string tmp = null;
                try
                {
                    string p = StorePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    tmp = p + ".tmp";
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(list);
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    string back = File.ReadAllText(tmp, Encoding.UTF8);
                    List<BookmarkData> check = ser.Deserialize<List<BookmarkData>>(back);
                    if (back != json || check == null || check.Count != list.Count) throw new InvalidDataException("临时文件校验不通过");
                    if (File.Exists(p)) File.Replace(tmp, p, p + ".bak", true);
                    else File.Move(tmp, p);
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Engine.LogLine("save failed: " + ex.ToString());
                    return false;
                }
                finally
                {
                    try { if (tmp != null && File.Exists(tmp)) File.Delete(tmp); }
                    catch { }
                }
            }
        }
    }

    public class JumpResult
    {
        public bool Success { get; set; }
        public bool FoundText { get; set; }
        public bool Highlighted { get; set; }
        public bool UsedScrollRestore { get; set; }
        public double FrameLeft { get; set; }
        public double FrameTop { get; set; }
        public double FrameWidth { get; set; }
        public double FrameHeight { get; set; }
        public string Message { get; set; }
        public string Detail { get; set; }
    }

    internal static class Engine
    {
        private static readonly object CacheLock = new object();
        private static AutomationElement _docCache = null;
        private static IntPtr _docCacheHwnd = IntPtr.Zero;
        private static DateTime _docCacheTime = DateTime.MinValue;

        private static AutomationElement _scrollCache = null;
        private static IntPtr _scrollCacheHwnd = IntPtr.Zero;
        private static DateTime _scrollCacheTime = DateTime.MinValue;

        private class ScrollHolder
        {
            public AutomationElement Element;
            public ScrollPattern Pattern;
            public System.Windows.Rect Rect;
        }

        private static string SafeGetText(TextPatternRange range, int maxLen)
        {
            try
            {
                if (range == null) return "";
                string s = range.GetText(maxLen);
                return s ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static string NormalizeSelection(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\u00a0', ' ').Replace("\r\n", "\n").Replace('\r', '\n');
            return s.Trim();
        }

        internal static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                char c = ch;
                if (char.IsWhiteSpace(c) || char.IsControl(c)) continue;
                if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) continue;
                if (c == '\uFFFC' || c == '\uFFFD' || c == '•' || c == '●' || c == '◦' || c == '▪') continue;
                if (c == '“' || c == '”') c = '"';
                if (c == '‘' || c == '’') c = '\'';
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static string ContextOf(TextPatternRange sel, bool before)
        {
            try
            {
                TextPatternRange r = sel.Clone();
                if (before)
                {
                    r.MoveEndpointByRange(TextPatternRangeEndpoint.End, sel, TextPatternRangeEndpoint.Start);
                    r.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -8);
                }
                else
                {
                    r.MoveEndpointByRange(TextPatternRangeEndpoint.Start, sel, TextPatternRangeEndpoint.End);
                    r.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 8);
                }
                return Norm(SafeGetText(r, 40));
            }
            catch { return ""; }
        }

        private static string GetSelectionFromPatternOwner(AutomationElement el, out string before, out string after)
        {
            before = "";
            after = "";
            try
            {
                object obj;
                if (!el.TryGetCurrentPattern(TextPattern.Pattern, out obj) || obj == null) return "";
                TextPattern tp = (TextPattern)obj;
                TextPatternRange[] ranges = tp.GetSelection();
                if (ranges == null || ranges.Length == 0) return "";
                StringBuilder sb = new StringBuilder();
                int count = Math.Min(ranges.Length, 20);
                for (int i = 0; i < count; i++)
                {
                    string t = SafeGetText(ranges[i], 8000);
                    if (!string.IsNullOrEmpty(t)) sb.Append(t);
                    if (sb.Length > 8000) break;
                }
                before = ContextOf(ranges[0], true);
                after = ContextOf(ranges[count - 1], false);
                return NormalizeSelection(sb.ToString());
            }
            catch
            {
                return "";
            }
        }

        private static AutomationElement PickLargestTextPattern(AutomationElementCollection elems)
        {
            AutomationElement best = null;
            double bestArea = -1;
            if (elems == null) return null;
            int limit = Math.Min(elems.Count, 300);
            for (int i = 0; i < limit; i++)
            {
                AutomationElement d = elems[i];
                try
                {
                    object obj;
                    if (!d.TryGetCurrentPattern(TextPattern.Pattern, out obj) || obj == null) continue;
                    System.Windows.Rect r = d.Current.BoundingRectangle;
                    double area = Math.Max(0, r.Width) * Math.Max(0, r.Height);
                    if (area > bestArea)
                    {
                        bestArea = area;
                        best = d;
                    }
                }
                catch { }
            }
            return best;
        }

        private static AutomationElement FindTextPatternByControlType(AutomationElement root, ControlType type)
        {
            try
            {
                Condition cond = new PropertyCondition(AutomationElement.ControlTypeProperty, type);
                return PickLargestTextPattern(root.FindAll(TreeScope.Descendants, cond));
            }
            catch { return null; }
        }

        private static AutomationElement GetBestDocumentElement(AutomationElement root, bool forceRefresh)
        {
            lock (CacheLock)
            {
                if (!forceRefresh && _docCache != null)
                {
                    try
                    {
                        if (_docCacheHwnd == new IntPtr(root.Current.NativeWindowHandle) && (DateTime.Now - _docCacheTime).TotalSeconds < 5)
                        {
                            object cachedObj;
                            if (_docCache.TryGetCurrentPattern(TextPattern.Pattern, out cachedObj) && cachedObj != null) return _docCache;
                        }
                    }
                    catch { _docCache = null; }
                }

                AutomationElement best = FindTextPatternByControlType(root, ControlType.Document);
                if (best == null) best = FindTextPatternByControlType(root, ControlType.Edit);
                if (best == null)
                {
                    try
                    {
                        object obj;
                        if (root.TryGetCurrentPattern(TextPattern.Pattern, out obj) && obj != null) best = root;
                    }
                    catch { }
                }
                if (best == null)
                {
                    try
                    {
                        Condition cond = new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true);
                        best = PickLargestTextPattern(root.FindAll(TreeScope.Descendants, cond));
                    }
                    catch { }
                }

                _docCache = best;
                try { _docCacheHwnd = new IntPtr(root.Current.NativeWindowHandle); } catch { _docCacheHwnd = IntPtr.Zero; }
                _docCacheTime = DateTime.Now;
                return best;
            }
        }

        public static string SampleSelection(IntPtr hwnd)
        {
            string b, a;
            return SampleSelection(hwnd, out b, out a);
        }

        public static string SampleSelection(IntPtr hwnd, out string before, out string after)
        {
            before = "";
            after = "";
            if (!Native.IsDoubaoWindow(hwnd)) return "";
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                try
                {
                    // 焦点链上的选区，只有向上能走到目标窗口本身时才采用。
                    AutomationElement cur = AutomationElement.FocusedElement;
                    string found = "", fb = "", fa = "";
                    for (int steps = 0; cur != null && steps < 60; steps++)
                    {
                        if (found.Length == 0)
                        {
                            string b, a;
                            string s = GetSelectionFromPatternOwner(cur, out b, out a);
                            if (!string.IsNullOrWhiteSpace(s)) { found = s; fb = b; fa = a; }
                        }
                        if (cur.Current.NativeWindowHandle == unchecked((int)hwnd.ToInt64()))
                        {
                            if (found.Length == 0) break;
                            before = fb;
                            after = fa;
                            return found;
                        }
                        cur = TreeWalker.RawViewWalker.GetParent(cur);
                    }
                }
                catch { }

                AutomationElement doc = GetBestDocumentElement(root, false);
                string docSel = GetSelectionFromPatternOwner(doc, out before, out after);
                if (!string.IsNullOrWhiteSpace(docSel)) return docSel;
                return GetSelectionFromPatternOwner(root, out before, out after);
            }
            catch
            {
                return "";
            }
        }

        private static ScrollHolder GetMainScrollHolder(AutomationElement root, bool forceRefresh)
        {
            lock (CacheLock)
            {
                if (!forceRefresh && _scrollCache != null)
                {
                    try
                    {
                        IntPtr hwnd = new IntPtr(root.Current.NativeWindowHandle);
                        if (_scrollCacheHwnd == hwnd && (DateTime.Now - _scrollCacheTime).TotalSeconds < 5)
                        {
                            ScrollPattern cachedSp = (ScrollPattern)_scrollCache.GetCurrentPattern(ScrollPattern.Pattern);
                            double p = cachedSp.Current.VerticalScrollPercent;
                            double v = cachedSp.Current.VerticalViewSize;
                            if (!double.IsNaN(p) || !double.IsNaN(v) || p >= 0)
                            {
                                return new ScrollHolder { Element = _scrollCache, Pattern = cachedSp, Rect = _scrollCache.Current.BoundingRectangle };
                            }
                        }
                    }
                    catch
                    {
                        _scrollCache = null;
                    }
                }

                ScrollHolder best = null;
                double bestScore = -1;
                try
                {
                    List<AutomationElement> list = new List<AutomationElement>();
                    list.Add(root);
                    Condition cond = new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true);
                    AutomationElementCollection found = root.FindAll(TreeScope.Descendants, cond);
                    int limit = Math.Min(found.Count, 250);
                    for (int i = 0; i < limit; i++) list.Add(found[i]);

                    foreach (AutomationElement el in list)
                    {
                        try
                        {
                            object obj;
                            if (!el.TryGetCurrentPattern(ScrollPattern.Pattern, out obj) || obj == null) continue;
                            ScrollPattern sp = (ScrollPattern)obj;
                            System.Windows.Rect r = el.Current.BoundingRectangle;
                            if (r.Width < 120 || r.Height < 120) continue;
                            double vs = sp.Current.VerticalViewSize;
                            double vp = sp.Current.VerticalScrollPercent;
                            bool hasVertical = sp.Current.VerticallyScrollable || (vs > 0 && vs < 100) || vp >= 0;
                            if (!hasVertical) continue;
                            double score = r.Width * r.Height;
                            if (score > bestScore)
                            {
                                bestScore = score;
                                best = new ScrollHolder { Element = el, Pattern = sp, Rect = r };
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                _scrollCache = best != null ? best.Element : null;
                try { _scrollCacheHwnd = new IntPtr(root.Current.NativeWindowHandle); } catch { _scrollCacheHwnd = IntPtr.Zero; }
                _scrollCacheTime = DateTime.Now;
                return best;
            }
        }

        private static ScrollSnapshot ReadScrollSnapshotFromHolder(ScrollHolder h)
        {
            ScrollSnapshot snap = new ScrollSnapshot { Valid = false, Percent = -1, ViewSize = 0, ViewHeight = 0, ScrollTopPx = 0 };
            if (h == null || h.Pattern == null) return snap;
            try
            {
                double pct = h.Pattern.Current.VerticalScrollPercent;
                double viewSize = h.Pattern.Current.VerticalViewSize;
                double height = h.Rect.Height;
                if (height <= 0) height = h.Element.Current.BoundingRectangle.Height;
                snap.Percent = pct;
                snap.ViewSize = viewSize;
                snap.ViewHeight = height;
                if (pct >= 0 && !double.IsNaN(pct) && viewSize > 0.01 && viewSize < 99.999)
                {
                    double maxScrollPx = height * (100.0 - viewSize) / viewSize;
                    snap.ScrollTopPx = maxScrollPx * (pct / 100.0);
                    snap.Valid = true;
                }
                else if (pct >= 0 && viewSize >= 99.999)
                {
                    snap.ScrollTopPx = 0;
                    snap.Valid = true;
                }
            }
            catch { }
            return snap;
        }

        public static ScrollSnapshot ReadScrollSnapshot(IntPtr hwnd)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                ScrollHolder h = GetMainScrollHolder(root, false);
                return ReadScrollSnapshotFromHolder(h);
            }
            catch
            {
                return new ScrollSnapshot { Valid = false };
            }
        }

        public static bool SetScrollPercentForTest(IntPtr hwnd, double percent)
        {
            try
            {
                AutomationElement root = AutomationElement.FromHandle(hwnd);
                ScrollHolder h = GetMainScrollHolder(root, true);
                if (h == null || h.Pattern == null) return false;
                h.Pattern.SetScrollPercent(ScrollPattern.NoScroll, percent);
                return true;
            }
            catch { return false; }
        }

        private static bool SetScrollTopPx(ScrollHolder h, double targetScrollTopPx)
        {
            if (h == null || h.Pattern == null) return false;
            try
            {
                double viewSize = h.Pattern.Current.VerticalViewSize;
                double height = h.Rect.Height;
                if (height <= 0) height = h.Element.Current.BoundingRectangle.Height;
                double newPercent = 0;
                if (viewSize > 0.01 && viewSize < 99.999)
                {
                    double maxScrollPx = height * (100.0 - viewSize) / viewSize;
                    if (maxScrollPx > 0) newPercent = targetScrollTopPx / maxScrollPx * 100.0;
                }
                if (newPercent < 0) newPercent = 0;
                if (newPercent > 100) newPercent = 100;
                h.Pattern.SetScrollPercent(ScrollPattern.NoScroll, newPercent);
                return true;
            }
            catch
            {
                try
                {
                    h.Pattern.SetScrollPercent(ScrollPattern.NoScroll, 0);
                    return true;
                }
                catch { return false; }
            }
        }

        private static List<string> BuildCandidates(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> lines = new List<string>();
            string[] rawLines = text.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in rawLines)
            {
                string line = raw.Trim();
                if (line.Length >= 4) lines.Add(line);
            }
            lines.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });

            foreach (string line in lines)
            {
                AddCandidate(list, seen, TrimLen(line, 64));
                if (line.Length > 80)
                {
                    int mid = Math.Max(0, (line.Length - 50) / 2);
                    AddCandidate(list, seen, line.Substring(mid, Math.Min(50, line.Length - mid)));
                }
                if (list.Count >= 6) break;
            }

            string flat = text.Trim();
            if (flat.Length >= 4)
            {
                AddCandidate(list, seen, TrimLen(flat, 64));
                AddCandidate(list, seen, TrimLen(flat, 30));
            }

            // Very short selections.
            if (list.Count == 0 && flat.Length > 0)
            {
                AddCandidate(list, seen, TrimLen(flat, 20));
            }
            return list;
        }

        private static void AddCandidate(List<string> list, HashSet<string> seen, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            value = value.Trim();
            if (value.Length == 0 || seen.Contains(value)) return;
            seen.Add(value);
            list.Add(value);
        }

        private static string TrimLen(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim();
            return s.Length <= n ? s : s.Substring(0, n);
        }

        public static BookmarkData CaptureLive(IntPtr hwnd, string fallbackText, ScrollSnapshot fallbackScroll, string fallbackBefore, string fallbackAfter)
        {
            BookmarkData data = new BookmarkData();
            data.TargetHandle = hwnd.ToInt64();
            data.TargetProcessId = Native.GetPid(hwnd);
            data.TargetWindowTitle = Native.GetTitle(hwnd);
            data.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

            if (!Native.IsDoubaoWindow(hwnd)) return data;
            string before, after;
            string live = SampleSelection(hwnd, out before, out after);
            ScrollSnapshot nowScroll = ReadScrollSnapshot(hwnd);
            if (!string.IsNullOrWhiteSpace(live))
            {
                data.SelectedText = live;
                data.ContextBefore = before;
                data.ContextAfter = after;
                data.Scroll = nowScroll;
            }
            else
            {
                data.SelectedText = fallbackText ?? "";
                data.ContextBefore = fallbackBefore;
                data.ContextAfter = fallbackAfter;
                data.Scroll = (fallbackScroll != null && fallbackScroll.Valid) ? fallbackScroll : nowScroll;
            }

            if (data.Scroll == null) data.Scroll = new ScrollSnapshot { Valid = false };
            data.Candidates = BuildCandidates(data.SelectedText);
            data.Preview = MakePreview(data.SelectedText, 24);
            data.FillAnchors();
            return data;
        }

        public static BookmarkData CreateBookmarkForText(IntPtr hwnd, string text)
        {
            BookmarkData data = new BookmarkData();
            data.TargetHandle = hwnd.ToInt64();
            data.TargetProcessId = Native.GetPid(hwnd);
            data.TargetWindowTitle = Native.GetTitle(hwnd);
            data.SelectedText = (text ?? "").Trim();
            data.CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            data.Scroll = ReadScrollSnapshot(hwnd);
            data.Candidates = BuildCandidates(data.SelectedText);
            data.Preview = MakePreview(data.SelectedText, 24);
            data.FillAnchors();
            return data;
        }

        private static string MakePreview(string text, int len)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string p = text.Replace("\n", " ").Trim();
            while (p.Contains("  ")) p = p.Replace("  ", " ");
            return p.Length <= len ? p : p.Substring(0, len) + "…";
        }

        private class MatchHit
        {
            public TextPatternRange Range;
            public AutomationElement Element;
            public System.Windows.Rect Rect;
        }


        private static bool GetBounds(IntPtr hwnd, out double left, out double top, out double width, out double height)
        {
            Native.RECT rc;
            if (!Native.GetWindowRect(hwnd, out rc))
            {
                left = top = width = height = 0;
                return false;
            }
            left = rc.Left;
            top = rc.Top;
            width = rc.Right - rc.Left;
            height = rc.Bottom - rc.Top;
            return width > 50 && height > 50;
        }

        private static bool IsRectInMainView(System.Windows.Rect r, double wl, double wt, double ww, double wh)
        {
            if (r.IsEmpty || r.Width <= 1 || r.Height <= 1) return false;
            double minTop = wt + Math.Max(32, wh * 0.065);
            double maxTop = wt + wh - Math.Max(85, wh * 0.15);
            double minLeft = wl + (ww > 520 ? Math.Min(210, ww * 0.14) : 6);
            double maxRight = wl + ww - 8;
            return r.Bottom > minTop && r.Top < maxTop && r.Right > minLeft && r.Left < maxRight;
        }

        private static System.Windows.Rect PickVisibleRect(System.Windows.Rect[] rects, double wl, double wt, double ww, double wh, out bool anyFound)
        {
            anyFound = false;
            if (rects == null || rects.Length == 0) return System.Windows.Rect.Empty;
            System.Windows.Rect firstNonEmpty = System.Windows.Rect.Empty;
            bool hasFirst = false;
            foreach (System.Windows.Rect r in rects)
            {
                if (r.IsEmpty || r.Height <= 0 || r.Width <= 0) continue;
                if (!hasFirst) { firstNonEmpty = r; hasFirst = true; }
                if (IsRectInMainView(r, wl, wt, ww, wh))
                {
                    anyFound = true;
                    return r;
                }
            }
            return firstNonEmpty;
        }

        private static List<AutomationElement> CollectTextOwners(AutomationElement root)
        {
            List<AutomationElement> result = new List<AutomationElement>();
            try
            {
                object obj;
                if (root.TryGetCurrentPattern(TextPattern.Pattern, out obj) && obj != null) result.Add(root);
            }
            catch { }

            foreach (ControlType ct in new ControlType[] { ControlType.Document, ControlType.Edit })
            {
                try
                {
                    Condition cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ct);
                    AutomationElementCollection items = root.FindAll(TreeScope.Descendants, cond);
                    int n = Math.Min(items.Count, 12);
                    for (int i = 0; i < n; i++)
                    {
                        AutomationElement el = items[i];
                        try
                        {
                            object obj;
                            if (el.TryGetCurrentPattern(TextPattern.Pattern, out obj) && obj != null && !result.Contains(el))
                                result.Add(el);
                        }
                        catch { }
                    }
                }
                catch { }
            }

            // Only scan broader TextPattern containers if no document-level owner exists.
            if (result.Count == 0)
            {
                try
                {
                    Condition cond = new PropertyCondition(AutomationElement.IsTextPatternAvailableProperty, true);
                    AutomationElementCollection items = root.FindAll(TreeScope.Descendants, cond);
                    List<AutomationElement> sorted = new List<AutomationElement>();
                    List<double> areas = new List<double>();
                    int n = Math.Min(items.Count, 200);
                    for (int i = 0; i < n; i++)
                    {
                        try
                        {
                            System.Windows.Rect r = items[i].Current.BoundingRectangle;
                            double a = Math.Max(0, r.Width) * Math.Max(0, r.Height);
                            int pos = sorted.Count;
                            for (int j = 0; j < areas.Count; j++)
                            {
                                if (a > areas[j]) { pos = j; break; }
                            }
                            sorted.Insert(pos, items[i]);
                            areas.Insert(pos, a);
                            if (sorted.Count > 8) { sorted.RemoveAt(sorted.Count - 1); areas.RemoveAt(areas.Count - 1); }
                        }
                        catch { }
                    }
                    foreach (AutomationElement el in sorted)
                    {
                        if (!result.Contains(el)) result.Add(el);
                    }
                }
                catch { }
            }
            return result;
        }

        private static List<string> BuildFindKeys(BookmarkData data)
        {
            List<string> keys = new List<string>();
            string text = data.SelectedText ?? "";

            // Pure Chinese runs never contain quotes, CR/LF, spaces or markdown punctuation,
            // so FindText matches within a single DOM text node very fast.
            List<string> runs = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "[\u4e00-\u9fff]{3,}"))
            {
                runs.Add(m.Value);
            }
            // Sort by length descending.
            for (int i = 0; i < runs.Count; i++)
            {
                for (int j = i + 1; j < runs.Count; j++)
                {
                    if (runs[j].Length > runs[i].Length)
                    {
                        string tmp = runs[i]; runs[i] = runs[j]; runs[j] = tmp;
                    }
                }
            }
            foreach (string r in runs)
            {
                string k = r.Length > 13 ? r.Substring(0, 13) : r;
                if (!keys.Contains(k)) keys.Add(k);
                if (keys.Count >= 3) break;
            }
            // Add a tail slice of the longest run as an extra anchor.
            if (runs.Count > 0 && runs[0].Length >= 20)
            {
                string tail = runs[0].Substring(runs[0].Length - 11, 11);
                if (!keys.Contains(tail) && keys.Count < 4) keys.Add(tail);
            }

            // 短的单行内容：整句本身作为首选 key。
            string whole = text.Trim();
            if (whole.Length >= 3 && whole.Length <= 30 && whole.IndexOf('\n') < 0)
            {
                keys.Remove(whole);
                keys.Insert(0, whole);
            }

            // Non-Chinese text (English/numbers): extract clean alphanumeric tokens.
            if (keys.Count == 0)
            {
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "[A-Za-z0-9]{6,}"))
                {
                    string v = m.Value.Length > 14 ? m.Value.Substring(0, 14) : m.Value;
                    if (!keys.Contains(v)) keys.Add(v);
                    if (keys.Count >= 3) break;
                }
            }
            if (keys.Count == 0)
            {
                foreach (string c in data.Candidates)
                {
                    string clean = System.Text.RegularExpressions.Regex.Replace(c, @"^[^A-Za-z0-9\u4e00-\u9fff]+|[^A-Za-z0-9\u4e00-\u9fff]+$", "");
                    clean = clean.Replace("\r", " ").Replace("\n", " ").Trim();
                    if (clean.Length > 20) clean = clean.Substring(0, 20);
                    if (clean.Length >= 3 && !keys.Contains(clean)) keys.Add(clean);
                    if (keys.Count >= 3) break;
                }
            }
            return keys;
        }

        private static MatchHit FindVisibleNamedFast(AutomationElement root, IntPtr hwnd, BookmarkData data, out MatchHit offscreenHint)
        {
            offscreenHint = null;
            double wl, wt, ww, wh;
            if (!GetBounds(hwnd, out wl, out wt, out ww, out wh)) return null;
            try
            {
                Condition cond = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
                AutomationElementCollection items = root.FindAll(TreeScope.Descendants, cond);
                MatchHit best = null;
                double bestArea = double.MaxValue;
                int n = Math.Min(items.Count, 350);
                for (int i = 0; i < n; i++)
                {
                    try
                    {
                        string name = items[i].Current.Name;
                        if (string.IsNullOrEmpty(name) || name.Length < 3) continue;
                        System.Windows.Rect rc = items[i].Current.BoundingRectangle;
                        if (!IsRectInMainView(rc, wl, wt, ww, wh)) continue;
                        bool ok = IsVerified(Norm(name), data);
                        if (ok)
                        {
                            double area = rc.Width * rc.Height;
                            if (area < bestArea) { bestArea = area; best = new MatchHit { Element = items[i], Rect = rc }; }
                        }
                    }
                    catch { }
                }
                return best;
            }
            catch { return null; }
        }

        private const int ShortLen = 8;

        // 长文本：完整原文必须原样出现；短文本：连同前后文一起匹配。
        private static bool IsVerified(string foundNorm, BookmarkData data)
        {
            string full = Norm(data.SelectedText);
            if (full.Length == 0) return false;
            if (full.Length < ShortLen) full = (data.ContextBefore ?? "") + full + (data.ContextAfter ?? "");
            return foundNorm.IndexOf(full, StringComparison.Ordinal) >= 0;
        }

        private static TextPatternRange Expand(TextPatternRange range, int before, int after)
        {
            TextPatternRange w = range.Clone();
            w.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -before);
            w.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, after);
            return w;
        }

        // 在核对窗口里用“首锚点 + 尾锚点”圈出与原文完全一致的那一段。
        private static TextPatternRange Narrow(TextPatternRange window, BookmarkData data)
        {
            string text = data.SelectedText.Trim();
            string[] lines = text.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string head = TrimLen(lines[0], 10);
            string last = lines[lines.Length - 1].Trim();
            string tail = last.Length <= 10 ? last : last.Substring(last.Length - 10);
            string full = Norm(text);
            TextPatternRange search = window.Clone();
            for (int i = 0; i < 8; i++)
            {
                TextPatternRange h = search.FindText(head, false, true);
                if (h == null) break;
                TextPatternRange rest = window.Clone();
                rest.MoveEndpointByRange(TextPatternRangeEndpoint.Start, h, TextPatternRangeEndpoint.Start);
                TextPatternRange t = rest.FindText(tail, false, true);
                if (t != null)
                {
                    TextPatternRange m = h.Clone();
                    m.MoveEndpointByRange(TextPatternRangeEndpoint.End, t, TextPatternRangeEndpoint.End);
                    if (Norm(SafeGetText(m, text.Length + 200)) == full
                        && (full.Length >= ShortLen || IsVerified(Norm(SafeGetText(Expand(m, 12, 12), 100)), data))) return m;
                }
                search.MoveEndpointByRange(TextPatternRangeEndpoint.Start, h, TextPatternRangeEndpoint.End);
            }
            return null;
        }

        private static bool VerifyHit(TextPatternRange hit, string key, BookmarkData data, out TextPatternRange matched)
        {
            matched = null;
            try
            {
                string text = data.SelectedText;
                int at = text.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                int pad = 40 + text.Length / 5;
                int before = (at >= 0 ? at : text.Length) + pad;
                int after = (at >= 0 ? Math.Max(0, text.Length - at - key.Length) : text.Length) + pad;
                TextPatternRange window = Expand(hit, before, after);
                if (!IsVerified(Norm(SafeGetText(window, before + after + key.Length + 200)), data)) return false;
                matched = Narrow(window, data) ?? hit;
                return true;
            }
            catch { return false; }
        }

        private static MatchHit FindVisibleTarget(AutomationElement root, IntPtr hwnd, BookmarkData data, List<AutomationElement> owners, List<string> findKeys, out MatchHit offscreenHint, out bool ownersBroken)
        {
            offscreenHint = null;
            ownersBroken = false;
            MatchHit hint = null;
            double wl, wt, ww, wh;
            if (!GetBounds(hwnd, out wl, out wt, out ww, out wh)) return null;

            for (int i = 0; i < owners.Count && i < 8; i++)
            {
                try
                {
                    object obj;
                    if (!owners[i].TryGetCurrentPattern(TextPattern.Pattern, out obj) || obj == null) continue;
                    TextPattern tp = (TextPattern)obj;

                    int count = Math.Min(findKeys.Count, 4);
                    for (int c = 0; c < count; c++)
                    {
                        string key = findKeys[c];
                        if (string.IsNullOrEmpty(key)) continue;
                        try
                        {
                            // FindText 只给第一处：不符就从它后面继续找下一处。
                            TextPatternRange search = tp.DocumentRange;
                            for (int n = 0; n < 25; n++)
                            {
                                TextPatternRange r = search.FindText(key, false, true);
                                if (r == null) break;
                                TextPatternRange matched;
                                if (VerifyHit(r, key, data, out matched))
                                {
                                    bool anyFound;
                                    System.Windows.Rect rc = PickVisibleRect(matched.GetBoundingRectangles(), wl, wt, ww, wh, out anyFound);
                                    if (anyFound) return new MatchHit { Range = matched, Rect = rc };
                                    if (hint == null) hint = new MatchHit { Range = matched, Rect = rc };
                                }
                                search.MoveEndpointByRange(TextPatternRangeEndpoint.Start, r, TextPatternRangeEndpoint.End);
                            }
                        }
                        catch { }
                    }
                }
                catch { ownersBroken = true; }
            }

            if (hint != null)
            {
                offscreenHint = hint;
                return null;
            }

            if (owners.Count == 0)
            {
                return FindVisibleNamedFast(root, hwnd, data, out offscreenHint);
            }
            return null;
        }
        private static List<Native.POINT> FindWheelPoints(IntPtr hwnd)
        {
            List<Native.POINT> list = new List<Native.POINT>();
            double wl, wt, ww, wh;
            if (!GetBounds(hwnd, out wl, out wt, out ww, out wh)) return list;
            double[] fx = new double[] { 0.36, 0.45, 0.27, 0.55, 0.2 };
            double[] fy = new double[] { 0.48, 0.54 };
            foreach (double x in fx)
            {
                foreach (double y in fy)
                {
                    Native.POINT pt = new Native.POINT { X = (int)(wl + ww * x), Y = (int)(wt + wh * y) };
                    IntPtr under = Native.WindowFromPoint(pt);
                    if (under == IntPtr.Zero) continue;
                    IntPtr rootWin = Native.GetAncestor(under, 2);
                    if (rootWin == hwnd)
                    {
                        bool dup = false;
                        foreach (Native.POINT existing in list)
                        {
                            if (Math.Abs(existing.X - pt.X) < 15 && Math.Abs(existing.Y - pt.Y) < 15) dup = true;
                        }
                        if (!dup) list.Add(pt);
                    }
                }
            }
            return list;
        }

        private static void SendWheelAt(IntPtr hwnd, int delta, List<Native.POINT> points, ref int pointIdx)
        {
            if (points == null || points.Count == 0) return;
            Native.POINT pt = points[pointIdx % points.Count];
            Native.SetCursorPos(pt.X, pt.Y);
            Native.mouse_event(0x0800, 0, 0, delta, UIntPtr.Zero);
        }

        private static byte[] CaptureStrip(IntPtr hwnd)
        {
            try
            {
                double wl, wt, ww, wh;
                if (!GetBounds(hwnd, out wl, out wt, out ww, out wh)) return new byte[0];
                int x = (int)(wl + ww * 0.28);
                int y = (int)(wt + wh * 0.13);
                int w = Math.Max(24, (int)(ww * 0.32));
                int h = Math.Max(30, (int)(wh * 0.22));
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(w, h))
                {
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h));
                    }
                    System.Drawing.Imaging.BitmapData bd = bmp.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    byte[] bytes = new byte[bd.Stride * bd.Height];
                    Marshal.Copy(bd.Scan0, bytes, 0, bytes.Length);
                    bmp.UnlockBits(bd);
                    return bytes;
                }
            }
            catch { return new byte[0]; }
        }

        private static bool IsStripUnchanged(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || b.Length != a.Length) return false;
            int diffs = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = (int)a[i] - (int)b[i];
                if (d > 10 || d < -10)
                {
                    diffs++;
                    if (diffs > 25) return false;
                }
            }
            return true;
        }

        private static MatchHit PositionComfortably(AutomationElement root, IntPtr hwnd, BookmarkData data, List<AutomationElement> owners, List<string> findKeys, MatchHit initialHit, List<Native.POINT> points, ref int pointIdx)
        {
            MatchHit cur = initialHit;
            double wl, wt, ww, wh;
            GetBounds(hwnd, out wl, out wt, out ww, out wh);
            for (int i = 0; i < 4; i++)
            {
                if (cur == null)
                {
                    MatchHit oh; bool ob;
                    cur = FindVisibleTarget(root, hwnd, data, owners, findKeys, out oh, out ob);
                    if (cur == null) return null;
                }
                System.Windows.Rect r = cur.Rect;
                double comfortTop = wt + Math.Max(45, wh * 0.14);
                double comfortBottom = wt + wh * 0.68;
                if (r.Top >= comfortTop && r.Bottom <= comfortBottom) return cur;

                double desiredTop = wt + wh * 0.3;
                double err = r.Top - desiredTop;
                double absErr = Math.Abs(err);
                int notches = (int)Math.Round(absErr / 75.0);
                if (notches < 1) notches = 1;
                if (notches > 3) notches = 3;
                int delta = err > 0 ? (-120 * notches) : (120 * notches);
                SendWheelAt(hwnd, delta, points, ref pointIdx);
                Thread.Sleep(120);

                MatchHit oh2; bool ob2;
                MatchHit next = FindVisibleTarget(root, hwnd, data, owners, findKeys, out oh2, out ob2);
                if (next == null)
                {
                    // 滚过头了：退回去，且不再沿用旧坐标。
                    SendWheelAt(hwnd, -delta, points, ref pointIdx);
                    Thread.Sleep(150);
                    return FindVisibleTarget(root, hwnd, data, owners, findKeys, out oh2, out ob2);
                }
                cur = next;
            }
            return cur;
        }

        // 连续两次读到同一位置，才认为滚动停稳。
        private static MatchHit FindStable(AutomationElement root, IntPtr hwnd, BookmarkData data, List<AutomationElement> owners, List<string> findKeys)
        {
            MatchHit hint;
            bool broken;
            for (int i = 0; i < 5; i++)
            {
                MatchHit a = FindVisibleTarget(root, hwnd, data, owners, findKeys, out hint, out broken);
                Thread.Sleep(80);
                MatchHit b = FindVisibleTarget(root, hwnd, data, owners, findKeys, out hint, out broken);
                if (a != null && b != null && Math.Abs(a.Rect.Top - b.Rect.Top) <= 3 && Math.Abs(a.Rect.Left - b.Rect.Left) <= 3) return b;
            }
            return null;
        }

        private static bool IsTargetActive(IntPtr hwnd)
        {
            return Native.IsDoubaoWindow(hwnd) && Native.GetPid(Native.GetForegroundWindow()) == Native.GetPid(hwnd);
        }

        public static JumpResult Jump(BookmarkData data, Action<string> progress)
        {
            return Jump(data, progress, IntPtr.Zero);
        }

        public static JumpResult Jump(BookmarkData data, Action<string> progress, IntPtr widgetHwnd)
        {
            JumpResult res = new JumpResult();
            Stopwatch sw = Stopwatch.StartNew();

            if (data == null || string.IsNullOrWhiteSpace(data.SelectedText))
            {
                res.Success = false;
                res.Message = "还没有保存定位：先选中文字按 F8";
                res.Detail = "empty_bookmark";
                return res;
            }

            IntPtr hwnd = new IntPtr(data.TargetHandle);
            if (hwnd == widgetHwnd || !Native.IsDoubaoWindow(hwnd))
            {
                IntPtr alt = widgetHwnd != IntPtr.Zero ? Native.PickDefaultTarget() : IntPtr.Zero;
                if (alt == widgetHwnd || !Native.IsDoubaoWindow(alt))
                {
                    res.Message = "没找到豆包窗口，请打开豆包后再按 F9";
                    res.Detail = "window_gone";
                    return res;
                }
                hwnd = alt;
                data.TargetHandle = hwnd.ToInt64();
                data.TargetProcessId = Native.GetPid(hwnd);
                data.Scroll = new ScrollSnapshot { Valid = false };
            }

            Native.POINT origCursor;
            bool gotCursor = Native.GetCursorPos(out origCursor);
            Native.BringToFront(hwnd);
            double wl = 0, wt = 0, ww = 0, wh = 0;
            bool ready = false;
            for (int i = 0; i < 20 && !ready; i++)
            {
                Thread.Sleep(60);
                ready = !Native.IsIconic(hwnd) && GetBounds(hwnd, out wl, out wt, out ww, out wh) && IsTargetActive(hwnd);
            }
            if (!ready)
            {
                res.Message = "没能切到豆包窗口（或窗口尺寸无效），请点一下豆包再按 F9";
                res.Detail = "window_not_ready";
                return res;
            }

            AutomationElement root;
            try { root = AutomationElement.FromHandle(hwnd); }
            catch (Exception ex)
            {
                res.Success = false;
                res.Message = "连不上豆包窗口，请重开一次小助手";
                res.Detail = ex.Message;
                return res;
            }

            List<string> findKeys = BuildFindKeys(data);
            List<AutomationElement> owners = CollectTextOwners(root);
            List<Native.POINT> wheelPoints = FindWheelPoints(hwnd);
            int pointIdx = 0;
            if (findKeys.Count == 0 || wheelPoints.Count == 0)
            {
                res.Message = findKeys.Count == 0 ? "内容太短，建议选完整一句重新记" : "豆包窗口尺寸无效，请还原窗口后再试";
                res.Detail = "no_keys_or_points";
                return res;
            }

            ScrollSnapshot orig = data.Scroll != null ? data.Scroll : new ScrollSnapshot { Valid = false };
            MatchHit offHint;
            bool ownersBroken;
            MatchHit hit = FindVisibleTarget(root, hwnd, data, owners, findKeys, out offHint, out ownersBroken);
            if (ownersBroken) owners = CollectTextOwners(root);

            if (hit == null && orig.Valid)
            {
                if (progress != null) progress("正在回到原位置附近…");
                ScrollHolder sh = GetMainScrollHolder(root, true);
                SetScrollTopPx(sh, orig.ScrollTopPx);
                Thread.Sleep(200);
                hit = FindVisibleTarget(root, hwnd, data, owners, findKeys, out offHint, out ownersBroken);
            }

            int totalSteps = 0;
            int directionSwitches = 0;
            string switchLog = "";
            int stepDelta = 360;

            if (hit == null)
            {
                int dir = 1;
                if (offHint != null && offHint.Rect.Height > 0 && offHint.Rect.Top > wt + wh * 1.2)
                    dir = -1;

                uint wheelLines = 3;
                try { Native.SystemParametersInfo(0x0068, 0, ref wheelLines, 0); } catch { }
                stepDelta = 360;
                if (wheelLines == 0 || wheelLines >= 40)
                {
                    stepDelta = 120;
                }
                else
                {
                    int l = (int)wheelLines;
                    if (l < 1) l = 3;
                    int notches = (int)Math.Round(10.0 / l);
                    if (notches < 1) notches = 1;
                    if (notches > 4) notches = 4;
                    stepDelta = 120 * notches;
                }

                int stillCount = 0;
                long lastProg = -1000;
                byte[] baseStrip = CaptureStrip(hwnd);
                int stepsSinceStrip = 0;

                while (hit == null && totalSteps < 320 && sw.ElapsedMilliseconds < 18000)
                {
                    if (!IsTargetActive(hwnd))
                    {
                        res.Message = "豆包失去焦点，已停止翻找（避免滚到别的软件）";
                        res.Detail = "focus_lost";
                        return res;
                    }
                    totalSteps++;
                    Native.POINT pt = wheelPoints[pointIdx % wheelPoints.Count];
                    Native.SetCursorPos(pt.X, pt.Y);

                    int delta = dir > 0 ? stepDelta : -stepDelta;
                    Native.mouse_event(0x0800, 0, 0, delta, UIntPtr.Zero);
                    Thread.Sleep(45);

                    hit = FindVisibleTarget(root, hwnd, data, owners, findKeys, out offHint, out ownersBroken);
                    if (hit != null) break;

                    if (ownersBroken)
                    {
                        try { root = AutomationElement.FromHandle(hwnd); owners = CollectTextOwners(root); } catch { }
                        ownersBroken = false;
                    }

                    stepsSinceStrip++;
                    if (stepsSinceStrip >= 3)
                    {
                        stepsSinceStrip = 0;
                        byte[] curStrip = CaptureStrip(hwnd);
                        if (IsStripUnchanged(baseStrip, curStrip)) stillCount++;
                        else stillCount = 0;
                        baseStrip = curStrip;

                        if (stillCount >= 3)
                        {
                            if (directionSwitches >= 2) break;
                            directionSwitches++;
                            switchLog += "sw@" + totalSteps + "(" + dir + ">-" + dir + ");";
                            dir = -dir;
                            pointIdx = 0;
                            stillCount = 0;
                            baseStrip = CaptureStrip(hwnd);
                        }
                    }

                    long now = sw.ElapsedMilliseconds;
                    if (progress != null && now - lastProg >= 450)
                    {
                        lastProg = now;
                        int approxScreens = Math.Max(1, (int)Math.Round(totalSteps * stepDelta / 1500.0));
                        progress("正在快速翻找定位… 已翻约 " + approxScreens + " 屏");
                    }
                }
            }

            if (hit != null)
            {
                PositionComfortably(root, hwnd, data, owners, findKeys, hit, wheelPoints, ref pointIdx);

                bool selectedOk = false;
                MatchHit fresh = FindStable(root, hwnd, data, owners, findKeys);
                if (fresh != null && fresh.Range != null)
                {
                    try { fresh.Range.Select(); selectedOk = true; }
                    catch { }
                    Thread.Sleep(150);
                    fresh = FindStable(root, hwnd, data, owners, findKeys); // Select 可能又滚动了
                }

                if (fresh != null && IsTargetActive(hwnd) && GetBounds(hwnd, out wl, out wt, out ww, out wh))
                {
                    double left = Math.Max(fresh.Rect.Left, wl + 4);
                    double width = fresh.Rect.Width;
                    if (width > ww * 0.85 || width < 20) width = ww * 0.68;
                    if (left + width > wl + ww - 8) width = Math.Max(40, wl + ww - 8 - left);
                    res.FrameLeft = left;
                    res.FrameTop = fresh.Rect.Top;
                    res.FrameWidth = width;
                    res.FrameHeight = Math.Min(Math.Max(fresh.Rect.Height, 28), 170);
                    res.Success = true;
                    res.FoundText = true;
                    res.Highlighted = selectedOk;
                    res.Message = "已跳回定位";
                }
                else
                {
                    res.FoundText = true;
                    res.Message = "找到过原文，但拿不到最新位置，没画框；请再按一次 F9";
                }
                res.Detail = "sweep found=" + res.Success + " steps=" + totalSteps + " switches=" + directionSwitches + " " + switchLog + "stepDelta=" + stepDelta + " ms=" + sw.ElapsedMilliseconds;
                LogLine(res.Detail);
                RestoreCursorIfNeeded(origCursor, gotCursor, widgetHwnd, wheelPoints);
                return res;
            }
            if (orig.Valid)
            {
                try
                {
                    ScrollHolder sh = GetMainScrollHolder(root, true);
                    if (SetScrollTopPx(sh, orig.ScrollTopPx))
                    {
                        res.UsedScrollRestore = true;
                        res.Message = "没找到完整原文，只回到了原滚动位置附近";
                        res.Detail = "fallback_pixel_restore steps=" + totalSteps + " ms=" + sw.ElapsedMilliseconds;
                        LogLine(res.Detail);
                        RestoreCursorIfNeeded(origCursor, gotCursor, widgetHwnd, wheelPoints);
                        return res;
                    }
                }
                catch { }
            }

            res.Success = false;
            res.Message = "没找到完整匹配的原文（定位还在，靠近一点再按一次）";
            res.Detail = "sweep_failed steps=" + totalSteps + " switches=" + directionSwitches + " " + switchLog + "owners=" + owners.Count + " keys=" + findKeys.Count + " key0=" + (findKeys.Count > 0 ? findKeys[0] : "") + " ms=" + sw.ElapsedMilliseconds;
            LogLine(res.Detail + " preview=" + data.Preview);
            RestoreCursorIfNeeded(origCursor, gotCursor, widgetHwnd, wheelPoints);
            return res;
        }
        private static void RestoreCursorIfNeeded(Native.POINT orig, bool gotOrig, IntPtr widgetHwnd, List<Native.POINT> points)
        {
            try
            {
                bool onWidget = false;
                if (widgetHwnd != IntPtr.Zero)
                {
                    Native.RECT rc;
                    if (Native.GetWindowRect(widgetHwnd, out rc))
                    {
                        if (orig.X >= rc.Left && orig.X <= rc.Right && orig.Y >= rc.Top && orig.Y <= rc.Bottom) onWidget = true;
                    }
                }
                if (gotOrig && !onWidget) Native.SetCursorPos(orig.X, orig.Y);
                // If user clicked our button, leave cursor over chat area so their next manual wheel works immediately.
            }
            catch { }
        }

        private static readonly object LogLock = new object();
        public static void LogLine(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DoubaoBookmarkHelper");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "运行日志.txt");
                lock (LogLock)
                {
                    if (File.Exists(path) && new FileInfo(path).Length > 300 * 1024)
                    {
                        File.WriteAllText(path, "", Encoding.UTF8);
                    }
                    File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    public class BookmarkForm : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int HOTKEY_BOOKMARK = 1001;
        private const int HOTKEY_JUMP = 1002;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_F8 = 0x77;
        private const uint VK_F9 = 0x78;

        private Label lblTitle;
        private Label lblTarget;
        private Label lblStatus;
        private Button btnBookmark;
        private Button btnJump;
        private Button btnRebind;
        private CheckBox chkLockDoubao;
        private Button btnClose;
        private ComboBox cmbBookmarks;
        private Button btnDeleteBookmark;
        private System.Windows.Forms.Timer timer;
        private List<BookmarkData> _bookmarks = new List<BookmarkData>();
        private bool _suppressComboEvent = false;

        private IntPtr _targetHwnd = IntPtr.Zero;
        private string _liveSelText = "";
        private DateTime _liveSelTime = DateTime.MinValue;
        private ScrollSnapshot _liveSelScroll = null;
        private BookmarkData _bookmark = null;

        private IntPtr _liveSelHwnd = IntPtr.Zero;
        private string _liveSelBefore = "";
        private string _liveSelAfter = "";
        private IntPtr _lastExternalFg = IntPtr.Zero;
        private const double CacheSeconds = 8;

        private int _sampleBusy = 0;
        private int _bookmarkBusy = 0;
        private int _jumpBusy = 0;
        private int _tickCount = 0;

        public BookmarkForm()
        {
            BuildUi();
            LoadBookmarksFromDisk();
            IntPtr defaultTarget = Native.PickDefaultTarget();
            if (defaultTarget != IntPtr.Zero) SetTarget(defaultTarget);
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 450;
            timer.Tick += OnTimerTick;
            timer.Start();
        }

        private void BuildUi()
        {
            this.Text = "定位小助手（F8 记 / F9 回）";
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MinimizeBox = true;
            this.MaximizeBox = false;
            this.ControlBox = true;
            this.ShowIcon = true;
            this.ShowInTaskbar = true;
            this.StartPosition = FormStartPosition.Manual;
            this.Width = 402;
            this.Height = 246;
            this.TopMost = true;
            this.BackColor = Color.FromArgb(248, 250, 253);
            this.Font = new Font("Microsoft YaHei UI", 9F);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(wa.Right - this.Width - 26, wa.Top + 70);

            lblTitle = new Label();
            lblTitle.Text = "定位小助手（可存多个书签）";
            lblTitle.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(31, 41, 55);
            lblTitle.Location = new Point(12, 8);
            lblTitle.Size = new Size(330, 24);
            lblTitle.MouseDown += OnDragMouseDown;
            this.Controls.Add(lblTitle);

            btnClose = new Button();
            btnClose.Text = "×";
            btnClose.Font = new Font("Arial", 11F, FontStyle.Bold);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.BackColor = Color.Transparent;
            btnClose.ForeColor = Color.Gray;
            btnClose.Location = new Point(344, 5);
            btnClose.Size = new Size(30, 26);
            btnClose.Click += delegate { this.Close(); };
            btnClose.Visible = false; // Native title bar has minimize (-) and close (X)
            this.Controls.Add(btnClose);

            lblTarget = new Label();
            lblTarget.Location = new Point(12, 32);
            lblTarget.Size = new Size(360, 21);
            lblTarget.ForeColor = Color.FromArgb(75, 85, 99);
            lblTarget.Text = "目标窗口：未找到豆包窗口";
            this.Controls.Add(lblTarget);

            lblStatus = new Label();
            lblStatus.Location = new Point(12, 53);
            lblStatus.Size = new Size(370, 32);
            lblStatus.AutoEllipsis = true;
            lblStatus.ForeColor = Color.FromArgb(17, 24, 39);
            lblStatus.Text = "选中一段话，按 F8 新增一个定位";
            this.Controls.Add(lblStatus);

            cmbBookmarks = new ComboBox();
            cmbBookmarks.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBookmarks.Location = new Point(12, 89);
            cmbBookmarks.Size = new Size(312, 26);
            cmbBookmarks.DropDownHeight = 260;
            cmbBookmarks.Font = new Font("Microsoft YaHei UI", 9F);
            cmbBookmarks.Format += OnComboFormat;
            cmbBookmarks.SelectedIndexChanged += OnComboSelectionChanged;
            this.Controls.Add(cmbBookmarks);

            btnDeleteBookmark = MakeButton("删除", new Point(330, 89), new Size(54, 26), Color.FromArgb(229, 231, 235), Color.FromArgb(55, 65, 81));
            btnDeleteBookmark.Click += delegate { DeleteSelectedBookmark(); };

            btnBookmark = MakeButton("记住选中 (F8)", new Point(12, 123), new Size(124, 34), Color.FromArgb(37, 99, 235), Color.White);
            btnBookmark.Click += delegate { StartBookmark(true); };

            btnJump = MakeButton("回到定位 (F9)", new Point(142, 123), new Size(124, 34), Color.FromArgb(16, 185, 129), Color.White);
            btnJump.Click += delegate { StartJump(); };

            btnRebind = MakeButton("重找豆包", new Point(272, 123), new Size(102, 34), Color.FromArgb(229, 231, 235), Color.FromArgb(31, 41, 55));
            btnRebind.Click += delegate
            {
                IntPtr h = Native.PickDefaultTarget();
                if (h != IntPtr.Zero)
                {
                    SetTarget(h);
                    lblStatus.Text = "已锁定这个豆包窗口，可以开始定位";
                }
                else
                {
                    lblStatus.Text = "没找到豆包窗口，请先切到豆包再点一次";
                }
            };

            chkLockDoubao = new CheckBox();
            chkLockDoubao.Text = "仅记录豆包窗口内容（按住标题文字可拖动）";
            chkLockDoubao.Location = new Point(14, 164);
            chkLockDoubao.Size = new Size(350, 22);
            chkLockDoubao.Checked = true;
            chkLockDoubao.Enabled = false;
            chkLockDoubao.ForeColor = Color.FromArgb(107, 114, 128);
            this.Controls.Add(chkLockDoubao);
        }

        private Button MakeButton(string text, Point pos, Size size, Color bg, Color fg)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = pos;
            b.Size = size;
            b.BackColor = bg;
            b.ForeColor = fg;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.Cursor = Cursors.Hand;
            b.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            this.Controls.Add(b);
            return b;
        }

        private void OnDragMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(this.Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.RegisterHotKey(this.Handle, HOTKEY_BOOKMARK, MOD_NOREPEAT, VK_F8);
            Native.RegisterHotKey(this.Handle, HOTKEY_JUMP, MOD_NOREPEAT, VK_F9);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.UnregisterHotKey(this.Handle, HOTKEY_BOOKMARK);
            Native.UnregisterHotKey(this.Handle, HOTKEY_JUMP);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_BOOKMARK)
                {
                    StartBookmark(false);
                    return;
                }
                if (id == HOTKEY_JUMP)
                {
                    StartJump();
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void SetTarget(IntPtr hwnd)
        {
            _targetHwnd = hwnd;
            UpdateTargetLabel();
        }

        private void UpdateTargetLabel()
        {
            if (!Native.IsDoubaoWindow(_targetHwnd))
            {
                lblTarget.Text = "目标窗口：未找到（切到豆包后会自动找到）";
                return;
            }
            string title = Native.GetTitle(_targetHwnd);
            string proc = "";
            try
            {
                proc = Process.GetProcessById(Native.GetPid(_targetHwnd)).ProcessName;
            }
            catch { }
            if (title.Length > 18) title = title.Substring(0, 18) + "…";
            lblTarget.Text = "目标窗口：" + (title.Length > 0 ? title : proc) + "（点按钮不影响）";
        }

        private void ClearLiveSelection()
        {
            _liveSelText = "";
            _liveSelBefore = "";
            _liveSelAfter = "";
            _liveSelScroll = null;
            _liveSelHwnd = IntPtr.Zero;
            _liveSelTime = DateTime.MinValue;
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            _tickCount++;
            IntPtr fg = Native.GetForegroundWindow();
            bool external = fg != IntPtr.Zero && Native.GetPid(fg) != Process.GetCurrentProcess().Id
                && Native.IsWindowVisible(fg) && !Native.IsShellWindow(fg);

            if (external)
            {
                _lastExternalFg = fg;
                if (!Native.IsDoubaoWindow(fg)) ClearLiveSelection();
                else if (fg != _targetHwnd) SetTarget(fg);
            }

            if (!Native.IsDoubaoWindow(_targetHwnd))
            {
                if (_liveSelHwnd == _targetHwnd) ClearLiveSelection();
                SetTarget(Native.PickDefaultTarget());
            }

            if (external && fg == _targetHwnd && Thread.VolatileRead(ref _sampleBusy) == 0 && Thread.VolatileRead(ref _bookmarkBusy) == 0 && Thread.VolatileRead(ref _jumpBusy) == 0)
            {
                IntPtr sampleHwnd = _targetHwnd;
                Thread.VolatileWrite(ref _sampleBusy, 1);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string sel = "", before = "", after = "";
                    ScrollSnapshot sc = null;
                    try
                    {
                        sel = Engine.SampleSelection(sampleHwnd, out before, out after);
                        if (!string.IsNullOrWhiteSpace(sel)) sc = Engine.ReadScrollSnapshot(sampleHwnd);
                    }
                    catch { }
                    try
                    {
                        this.BeginInvoke((MethodInvoker)delegate
                        {
                            if (!string.IsNullOrWhiteSpace(sel) && _lastExternalFg == sampleHwnd)
                            {
                                _liveSelText = sel;
                                _liveSelBefore = before;
                                _liveSelAfter = after;
                                _liveSelScroll = sc;
                                _liveSelHwnd = sampleHwnd;
                                _liveSelTime = DateTime.Now;
                            }
                            else if (Native.GetForegroundWindow() == sampleHwnd)
                            {
                                ClearLiveSelection(); // 用户已取消选择
                            }
                            Thread.VolatileWrite(ref _sampleBusy, 0);
                        });
                    }
                    catch
                    {
                        Thread.VolatileWrite(ref _sampleBusy, 0);
                    }
                });
            }
        }

        private void LoadBookmarksFromDisk()
        {
            _bookmarks = BookmarkStore.Load();
            RefreshBookmarkCombo(_bookmarks.Count > 0 ? _bookmarks[0].Id : null);
            if (BookmarkStore.LoadWarning.Length > 0)
            {
                ShowError(BookmarkStore.LoadWarning);
            }
            else if (_bookmarks.Count > 0)
            {
                lblStatus.ForeColor = Color.FromArgb(5, 122, 85);
                lblStatus.Text = "已恢复上次保存的 " + _bookmarks.Count + " 个定位，选中后按 F9 即可跳回";
            }
        }

        private static string FormatBookmarkItem(BookmarkData b)
        {
            if (b == null) return "";
            string p = string.IsNullOrEmpty(b.Preview) ? b.SelectedText : b.Preview;
            if (string.IsNullOrEmpty(p)) p = "";
            p = p.Replace("\r", " ").Replace("\n", " ");
            if (p.Length > 22) p = p.Substring(0, 22);
            string timePart = "";
            DateTime dt;
            if (DateTime.TryParse(b.CreatedAt, out dt)) timePart = dt.ToString("HH:mm") + " ";
            return timePart + p;
        }

        private void RefreshBookmarkCombo(string selectId)
        {
            _suppressComboEvent = true;
            try
            {
                cmbBookmarks.BeginUpdate();
                cmbBookmarks.Items.Clear();
                for (int i = 0; i < _bookmarks.Count; i++)
                {
                    if (string.IsNullOrEmpty(_bookmarks[i].Id)) _bookmarks[i].Id = Guid.NewGuid().ToString("N");
                    cmbBookmarks.Items.Add(_bookmarks[i]);
                }
                int idx = 0;
                if (!string.IsNullOrEmpty(selectId))
                {
                    for (int i = 0; i < _bookmarks.Count; i++)
                    {
                        if (_bookmarks[i].Id == selectId) { idx = i; break; }
                    }
                }
                if (cmbBookmarks.Items.Count > 0)
                {
                    cmbBookmarks.SelectedIndex = idx;
                    _bookmark = _bookmarks[idx];
                }
                else
                {
                    _bookmark = null;
                }
                cmbBookmarks.EndUpdate();
            }
            finally { _suppressComboEvent = false; }
        }

        private void OnComboFormat(object sender, ListControlConvertEventArgs e)
        {
            BookmarkData b = e.ListItem as BookmarkData;
            if (b == null) return;
            int ord = 0;
            for (int i = 0; i < _bookmarks.Count; i++) if (object.ReferenceEquals(_bookmarks[i], b)) { ord = i + 1; break; }
            e.Value = "#" + ord + "  " + FormatBookmarkItem(b);
        }

        private void OnComboSelectionChanged(object sender, EventArgs e)
        {
            if (_suppressComboEvent) return;
            int idx = cmbBookmarks.SelectedIndex;
            if (idx >= 0 && idx < _bookmarks.Count)
            {
                _bookmark = _bookmarks[idx];
                lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
                lblStatus.Text = "当前选中 #" + (idx + 1) + "（共 " + _bookmarks.Count + " 个）：" + _bookmark.Preview;
            }
            else
            {
                _bookmark = null;
            }
        }

        private void AddBookmarkToList(BookmarkData data)
        {
            if (string.IsNullOrEmpty(data.Id)) data.Id = Guid.NewGuid().ToString("N");
            List<BookmarkData> next = new List<BookmarkData>(_bookmarks);
            next.RemoveAll(delegate(BookmarkData old)
            {
                return old != null && old.SelectedText == data.SelectedText
                    && (old.ContextBefore ?? "") == (data.ContextBefore ?? "") && (old.ContextAfter ?? "") == (data.ContextAfter ?? "");
            });
            next.Insert(0, data);
            while (next.Count > BookmarkStore.MaxItems) next.RemoveAt(next.Count - 1);
            string error;
            if (!BookmarkStore.Save(next, out error))
            {
                ShowError("保存失败，未记住：" + error);
                return;
            }
            _bookmarks = next;
            RefreshBookmarkCombo(data.Id);
            lblStatus.ForeColor = Color.FromArgb(5, 122, 85);
            lblStatus.Text = "已记住（共 " + _bookmarks.Count + " 个定位）" + data.Preview;
            Engine.LogLine("bookmark saved len=" + data.SelectedText.Length + " count=" + _bookmarks.Count);
        }

        private void ShowError(string message)
        {
            lblStatus.ForeColor = Color.FromArgb(185, 28, 28);
            lblStatus.Text = message;
        }

        private void DeleteSelectedBookmark()
        {
            if (_bookmark == null || _bookmarks.Count == 0)
            {
                lblStatus.ForeColor = Color.FromArgb(107, 114, 128);
                lblStatus.Text = "现在没有可删除的定位";
                return;
            }
            int oldIndex = Math.Max(0, cmbBookmarks.SelectedIndex);
            string oldId = _bookmark.Id;
            List<BookmarkData> next = new List<BookmarkData>(_bookmarks);
            next.RemoveAll(delegate(BookmarkData b) { return b != null && b.Id == oldId; });
            string error;
            if (!BookmarkStore.Save(next, out error))
            {
                ShowError("删除失败：" + error);
                return;
            }
            _bookmarks = next;
            string nextId = next.Count > 0 ? next[Math.Min(oldIndex, next.Count - 1)].Id : null;
            RefreshBookmarkCombo(nextId);
            lblStatus.ForeColor = Color.FromArgb(75, 85, 99);
            lblStatus.Text = "已删除该定位，剩余 " + _bookmarks.Count + " 个";
        }

        private void StartBookmark(bool fromButtonClick)
        {
            if (Thread.VolatileRead(ref _bookmarkBusy) == 1) return;
            IntPtr fg = Native.GetForegroundWindow();
            // 点按钮时前台是小助手自己，用点击前最后一个外部窗口判断。
            bool selfFg = Native.GetPid(fg) == Process.GetCurrentProcess().Id;
            IntPtr hwnd = (fromButtonClick || selfFg) ? _lastExternalFg : fg;
            if (!Native.IsDoubaoWindow(hwnd))
            {
                ClearLiveSelection();
                ShowError("没有保存：请先切到豆包、选中文字，再按 F8");
                return;
            }
            SetTarget(hwnd);

            bool cacheOk = _liveSelHwnd == hwnd && (DateTime.Now - _liveSelTime).TotalSeconds < CacheSeconds;
            string fallbackText = cacheOk ? _liveSelText : "";
            string fallbackBefore = cacheOk ? _liveSelBefore : "";
            string fallbackAfter = cacheOk ? _liveSelAfter : "";
            ScrollSnapshot fallbackScroll = cacheOk ? _liveSelScroll : null;

            Thread.VolatileWrite(ref _bookmarkBusy, 1);
            lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
            lblStatus.Text = "正在记住你选的文字…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                BookmarkData data = null;
                string err = "";
                try { data = Engine.CaptureLive(hwnd, fallbackText, fallbackScroll, fallbackBefore, fallbackAfter); }
                catch (Exception ex) { err = ex.Message; }

                try
                {
                    this.BeginInvoke((MethodInvoker)delegate
                    {
                        Thread.VolatileWrite(ref _bookmarkBusy, 0);
                        if (data == null || string.IsNullOrWhiteSpace(data.SelectedText))
                            ShowError(err.Length == 0 ? "没读到选中文字，请重新选中后再按 F8" : "读取失败：" + err);
                        else if (Engine.Norm(data.SelectedText).Length < 3)
                            ShowError("内容太短，没有保存；建议选完整一句");
                        else
                            AddBookmarkToList(data);
                    });
                }
                catch { Thread.VolatileWrite(ref _bookmarkBusy, 0); }
            });
        }

        private void StartJump()
        {
            if (cmbBookmarks.SelectedIndex >= 0 && cmbBookmarks.SelectedIndex < _bookmarks.Count)
            {
                _bookmark = _bookmarks[cmbBookmarks.SelectedIndex];
            }
            if (_bookmark == null)
            {
                lblStatus.ForeColor = Color.FromArgb(185, 28, 28);
                lblStatus.Text = "还没有定位：选中文字按 F8 新增一个";
                return;
            }
            if (Thread.VolatileRead(ref _jumpBusy) == 1) return;
            BookmarkData data = _bookmark;
            IntPtr selfHandle = this.Handle;
            Thread.VolatileWrite(ref _jumpBusy, 1);
            btnJump.Enabled = false;
            lblStatus.ForeColor = Color.FromArgb(37, 99, 235);
            lblStatus.Text = "正在跳回定位…";

            ThreadPool.QueueUserWorkItem(delegate
            {
                JumpResult result = null;
                try
                {
                    result = Engine.Jump(data, delegate(string p)
                    {
                        try { this.BeginInvoke((MethodInvoker)delegate { lblStatus.Text = p; }); } catch { }
                    }, selfHandle);
                }
                catch (Exception ex)
                {
                    result = new JumpResult { Success = false, Message = "跳转出错：" + ex.Message, Detail = ex.ToString() };
                }

                try
                {
                    this.BeginInvoke((MethodInvoker)delegate
                    {
                        Thread.VolatileWrite(ref _jumpBusy, 0);
                        btnJump.Enabled = true;
                        if (result.Success)
                        {
                            lblStatus.ForeColor = Color.FromArgb(5, 122, 85);
                            if (result.FrameWidth > 4 && result.FrameHeight > 4)
                            {
                                try { FrameOverlay.ShowFrame(result.FrameLeft, result.FrameTop, result.FrameWidth, result.FrameHeight); } catch { }
                            }
                        }
                        else
                        {
                            lblStatus.ForeColor = Color.FromArgb(185, 28, 28);
                        }
                        lblStatus.Text = result.Message;
                    });
                }
                catch { Thread.VolatileWrite(ref _jumpBusy, 0); }
            });
        }
    }

    public class FrameOverlay : Form
    {
        private System.Windows.Forms.Timer _timer;

        private FrameOverlay(Rectangle bounds)
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.Bounds = bounds;
            this.BackColor = Color.FromArgb(255, 92, 0);
            this.TopMost = true;
            this.ShowInTaskbar = false;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int b = 4;
            Region r = new Region(new Rectangle(0, 0, this.Width, this.Height));
            if (this.Width > 2 * b + 4 && this.Height > 2 * b + 4)
                r.Exclude(new Rectangle(b, b, this.Width - 2 * b, this.Height - 2 * b));
            this.Region = r;
        }

        public static void ShowFrame(double x, double y, double w, double h)
        {
            int left = (int)Math.Round(x) - 7;
            int top = (int)Math.Round(y) - 6;
            int width = (int)Math.Round(w) + 14;
            int height = (int)Math.Round(h) + 12;
            if (width < 40) width = 40;
            if (height < 30) height = 30;
            FrameOverlay f = new FrameOverlay(new Rectangle(left, top, width, height));
            f.Show();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 2300;
            t.Tick += delegate
            {
                t.Stop();
                try { f.Close(); f.Dispose(); } catch { }
                t.Dispose();
            };
            t.Start();
            f._timer = t;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length >= 1 && args[0].StartsWith("--cli-", StringComparison.Ordinal))
            {
                return RunCli(args);
            }
            bool createdNew;
            using (System.Threading.Mutex mtx = new System.Threading.Mutex(true, "Local\\DoubaoBookmarkHelper_OnlyOne", out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        for (int attempt = 0; attempt < 15; attempt++)
                        {
                            foreach (Process p in Process.GetProcessesByName("豆包定位小助手"))
                            {
                                try
                                {
                                    if (p.Id == Process.GetCurrentProcess().Id) continue;
                                    p.Refresh();
                                    IntPtr h = p.MainWindowHandle;
                                    if (h != IntPtr.Zero && Native.IsWindow(h))
                                    {
                                        Native.BringToFront(h);
                                        return 0;
                                    }
                                }
                                catch { }
                            }
                            System.Threading.Thread.Sleep(200);
                        }
                    }
                    catch { }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                BookmarkForm form = new BookmarkForm();
                try
                {
                    Application.Run(form);
                }
                finally
                {
                    try { mtx.ReleaseMutex(); } catch { }
                }
                GC.KeepAlive(mtx);
                return 0;
            }
        }

        private static void WriteJson(string path, object obj)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            File.WriteAllText(path, ser.Serialize(obj), Encoding.UTF8);
        }

        private static int RunCli(string[] args)
        {
            try
            {
                string mode = args[0];
                if (mode == "--cli-capture" && args.Length >= 3)
                {
                    IntPtr hwnd = new IntPtr(long.Parse(args[1]));
                    BookmarkData data = Engine.CaptureLive(hwnd, "", null, "", "");
                    WriteJson(args[2], data);
                    return string.IsNullOrEmpty(data.SelectedText) ? 2 : 0;
                }
                if (mode == "--cli-jump" && args.Length >= 3)
                {
                    string json = File.ReadAllText(args[1], Encoding.UTF8);
                    BookmarkData data = new JavaScriptSerializer().Deserialize<BookmarkData>(json);
                    JumpResult res = Engine.Jump(data, null);
                    WriteJson(args[2], res);
                    return res.Success ? 0 : 1;
                }
                if (mode == "--cli-makebookmark" && args.Length >= 4)
                {
                    IntPtr hwnd = new IntPtr(long.Parse(args[1]));
                    BookmarkData data = Engine.CreateBookmarkForText(hwnd, args[2]);
                    WriteJson(args[3], data);
                    return 0;
                }
                if (mode == "--cli-scrollpct" && args.Length >= 2)
                {
                    return Engine.SetScrollPercentForTest(new IntPtr(long.Parse(args[1])), double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)) ? 0 : 1;
                }
                if (mode == "--cli-info" && args.Length >= 3)
                {
                    IntPtr hwnd = new IntPtr(long.Parse(args[1]));
                    string sel = Engine.SampleSelection(hwnd);
                    ScrollSnapshot sc = Engine.ReadScrollSnapshot(hwnd);
                    WriteJson(args[2], new Dictionary<string, object>
                    {
                        { "selection", sel },
                        { "selectionLength", sel.Length },
                        { "scrollValid", sc.Valid },
                        { "scrollPercent", sc.Percent },
                        { "viewSize", sc.ViewSize },
                        { "viewHeight", sc.ViewHeight },
                        { "scrollTopPx", sc.ScrollTopPx },
                        { "isDoubaoLike", Native.IsDoubaoWindow(hwnd) }
                    });
                    return 0;
                }
                return 9;
            }
            catch (Exception)
            {
                return 8;
            }
        }
    }
}
