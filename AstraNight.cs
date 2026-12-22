using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        private NightDock _night;

        private MenuItem NightMenu()
        {
            var root = new MenuItem { Header = "🌙 星龙之夜 · Codex" };
            var enable = new MenuItem { Header = "装饰前台 Codex 输入框", IsCheckable = true, IsChecked = _settings.AstraNight };
            enable.Click += delegate { _settings.AstraNight = enable.IsChecked; UpdateNight(); SaveSettings(); };
            root.Items.Add(enable);
            var leap = new MenuItem { Header = "🐉 化龙跃入输入框 · 原位留星晶", IsCheckable = true, IsChecked = _settings.DragonLeap };
            leap.Click += delegate {
                _settings.DragonLeap = leap.IsChecked;
                StopNight(); UpdateNight(); SaveSettings();
            };
            root.Items.Add(leap);
            string[] dragonStyles = { "化龙画风 · 星辉白龙 · Astra", "化龙画风 · 厚涂星龙", "化龙画风 · 漫画雷龙" };
            var styleItems = new MenuItem[dragonStyles.Length];
            for (int i = 0; i < dragonStyles.Length; i++)
            {
                int choice = i;
                var sItem = styleItems[i] = new MenuItem { Header = dragonStyles[i], IsCheckable = true, IsChecked = _settings.DragonStyle == i };
                sItem.Click += delegate {
                    for (int n = 0; n < styleItems.Length; n++) styleItems[n].IsChecked = n == choice;
                    if (_settings.DragonStyle == choice) return;
                    _settings.DragonStyle = choice;
                    SaveSettings();
                };
                root.Items.Add(sItem);
            }
            var left = new MenuItem { Header = "让 Astra 靠左休息", IsCheckable = true, IsChecked = _settings.NightLeft };
            left.Click += delegate { _settings.NightLeft = left.IsChecked; SaveSettings(); };
            root.Items.Add(left);
            string[] seasons = { "按季节切换", "圣诞雪夜", "晴朗星夜" };
            var seasonItems = new MenuItem[seasons.Length];
            for (int i = 0; i < seasons.Length; i++)
            {
                int choice = i;
                var item = seasonItems[i] = new MenuItem { Header = seasons[i], IsCheckable = true, IsChecked = _settings.NightSnow == i };
                item.Click += delegate
                {
                    for (int n = 0; n < seasonItems.Length; n++) seasonItems[n].IsChecked = n == choice;
                    _settings.NightSnow = choice;
                    SaveSettings();
                };
                root.Items.Add(item);
            }
            root.Items.Add(new Separator());
            var copy = new MenuItem { Header = "复制 Codex 深色主题导入码" };
            copy.Click += delegate {
                try
                {
                    string path = System.IO.Path.Combine(_baseDir, "AstraNight.theme.txt");
                    Clipboard.SetText(System.IO.File.ReadAllText(path).Trim());
                    SayExtra("已复制 ✦ 在 Codex 设置 → 外观 → 深色主题中导入", "night/theme", 5);
                }
                catch (Exception) { SayExtra("没有复制成功，可直接打开 AstraNight.theme.txt", "night/error", 5); }
            };
            root.Items.Add(copy);
            return root;
        }

        private void UpdateNight()
        {
            if (!_settings.AstraNight) { StopNight(); return; }
            if (_night == null) _night = new NightDock(this);
        }

        private void StopNight()
        {
            if (_night != null) _night.Dispose();
            _night = null;
        }

        // A small layered window, never an injected webview. Track only the foreground
        // desktop client. UIA runs serially on an MTA worker, never on the WPF thread.
        private sealed partial class NightDock : IDisposable
        {
            [StructLayout(LayoutKind.Sequential)]
            private struct Bounds
            {
                public int L, T, R, B;
                public bool Same(Bounds other) { return L == other.L && T == other.T && R == other.R && B == other.B; }
            }
            [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
            [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out Bounds rect);
            [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
            [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
            [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
            [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
            [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);

            private readonly PetWindow pet;
            private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background);
            private readonly ComposerLocator locator = new ComposerLocator();
            private Window layer;
            private NightSky sky;
            private IntPtr handle, target;
            private Bounds frame;
            private Rect anchor = Rect.Empty, placed = Rect.Empty;
            private bool pending, stopped, eligible;
            private double nextProbe, lastGood, nextIdentity;
            private int generation;
            private static readonly TimeSpan Active = TimeSpan.FromMilliseconds(33);
            private static readonly TimeSpan Asleep = TimeSpan.FromMilliseconds(180);

            public NightDock(PetWindow owner)
            {
                pet = owner;
                timer.Interval = Asleep;
                timer.Tick += Tick;
                timer.Start();
            }

            public void Dispose()
            {
                stopped = true;
                timer.Stop();
                timer.Tick -= Tick;
                DisposeJourney();
                if (layer != null && handle != IntPtr.Zero) layer.Close();
            }

            private void Conceal(bool recall=false)
            {
                // Only focus loss starts a return. Timers keep polling while the
                // composer is hidden; they must not restart or cancel the comet.
                if (recall) Recall();
                else if (!returning) ReturnHome();
                if (layer != null && layer.IsVisible) layer.Hide();
                placed = Rect.Empty;
            }

            private static bool IsClient(IntPtr h)
            {
                int pid;
                if (GetWindowThreadProcessId(h, out pid) == 0) return false;
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        if (String.Equals(p.ProcessName,"Codex",StringComparison.OrdinalIgnoreCase)) return true;
                        if (!String.Equals(p.ProcessName,"ChatGPT",StringComparison.OrdinalIgnoreCase)) return false;
                        return p.MainModule.FileName.IndexOf(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch (Exception) { return false; } // exited or inaccessible process
            }

            private void Probe(IntPtr h, int version, double now)
            {
                pending = true;
                nextProbe = now + .32;
                ThreadPool.QueueUserWorkItem(delegate {
                    Rect result = Rect.Empty;
                    try { result = locator.Locate(h, now); }
                    catch (Exception) { locator.Clear(); } // Chromium may tear down the provider during navigation
                    pet.Dispatcher.BeginInvoke(new Action(delegate {
                        pending = false;
                        if (stopped || generation != version || target != h || GetForegroundWindow() != h) return;
                        double received = pet._animClock.Elapsed.TotalSeconds;
                        // A brief UIA disconnect during a reflow should not cancel a leap.
                        // Never retain the last location across a foreground or frame change.
                        if (result.IsEmpty && !anchor.IsEmpty && received-lastGood<.5)
                        {
                            nextProbe = received+.10;
                            return;
                        }
                        anchor = result;
                        if (!anchor.IsEmpty) lastGood = received;
                        else nextProbe = received + .85;
                    }));
                });
            }

            private void Tick(object sender, EventArgs e)
            {
                double now = pet._animClock.Elapsed.TotalSeconds;
                IntPtr h = GetForegroundWindow();
                if (target != h || now >= nextIdentity)
                {
                    bool ok = h != IntPtr.Zero && IsClient(h);
                    if (target != h || eligible != ok)
                    {
                        target = h; eligible = ok; generation++;
                        launch = ok;
                        anchor = Rect.Empty; nextProbe = 0;
                        Conceal(!eligible);
                    }
                    nextIdentity = now + 5;
                }
                Bounds current;
                if (!eligible || IsIconic(h) || !IsWindowVisible(h) || !GetWindowRect(h, out current))
                {
                    if (eligible) launch = true;
                    Conceal(true);
                    if (timer.Interval != Asleep) timer.Interval = Asleep;
                    return;
                }
                if (!current.Same(frame))
                {
                    // A move between monitors must not send the girl home and
                    // leave a second one on the composer. Reuse only a fresh
                    // anchor from this HWND while probing its new position.
                    if (!anchor.IsEmpty && now-lastGood<.5 &&
                        current.R-current.L==frame.R-frame.L && current.B-current.T==frame.B-frame.T)
                        anchor.Offset(current.L-frame.L,current.T-frame.T);
                    else anchor = Rect.Empty;
                    frame = current; generation++;
                    nextProbe = 0;
                }
                if (!pending && now >= nextProbe) Probe(h, generation, now);
                if (anchor.IsEmpty || now - lastGood > 1.6 || anchor.Left < frame.L || anchor.Right > frame.R ||
                    anchor.Top < frame.T + 115 || anchor.Bottom > frame.B + 2)
                {
                    if (away && !returning && now-lastGood<.5)
                    {
                        // Brief reflow / DPI change. Keep the flight and crystal alive.
                        if (layer!=null && layer.IsVisible) layer.Hide();
                        placed = Rect.Empty;
                        return;
                    }
                    Conceal();
                    if (timer.Interval != Asleep) timer.Interval = Asleep;
                    return;
                }
                if (timer.Interval != Active) timer.Interval = Active;
                if (layer == null) CreateLayer();
                if (handle == IntPtr.Zero) return;
                // EnsureHandle creates an HWND before Show attaches the WPF visual tree.
                var source = HwndSource.FromHwnd(handle);
                if (source == null || source.CompositionTarget == null) { Conceal(); return; }
                var scale = source.CompositionTarget.TransformToDevice;
                double w = Math.Round(anchor.Width / scale.M11);
                if (w < 230) { Conceal(); return; }
                int height = (int)Math.Round(NightSky.SkyHeight * scale.M22);
                int y = (int)anchor.Top - height + (int)Math.Round(4 * scale.M22);
                if (y < frame.T) { Conceal(); return; }
                if (placed != anchor)
                {
                    layer.Width = w;
                    if (!SetWindowPos(handle, new IntPtr(-1), (int)anchor.Left, y, (int)anchor.Width, height, 0x0010))
                    { Conceal(); return; } // HWND_TOPMOST, SWP_NOACTIVATE
                    placed = anchor;
                }
                NativeMethods.POINT cursor;
                bool nearby = NativeMethods.GetCursorPos(out cursor) && cursor.X >= anchor.Left && cursor.X <= anchor.Right &&
                              cursor.Y >= y && cursor.Y < anchor.Top;
                int season = pet._settings.NightSnow;
                bool snow = season == 1 || (season == 0 && IsChristmasSeason());
                if (pet._settings.DragonLeap)
                    Journey(now, scale.M11, scale.M22, y, snow);
                sky.Animate(now, pet._dragonMood, pet._settings.NightLeft, snow, nearby);
                if (!layer.IsVisible && GetForegroundWindow() == h) layer.Show();
            }

            private void CreateLayer()
            {
                sky = new NightSky(pet.TryArt);
                layer = Overlay(sky,300,NightSky.SkyHeight,"Astra · 星龙之夜",out handle);
                layer.Closed += delegate { handle = IntPtr.Zero; timer.Stop(); };
            }

            private static Window Overlay(FrameworkElement visual,double w,double height,string title,out IntPtr hwnd)
            {
                var window = new Window {
                    ShowActivated = false, ShowInTaskbar = false, Focusable = false,
                    AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true,
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false,
                    Width = w, Height = height, Content = visual, Title = title
                };
                hwnd = new WindowInteropHelper(window).EnsureHandle();
                const int style = -20, flags = 0x08000000 | 0x80 | 0x20; // NOACTIVATE | TOOLWINDOW | TRANSPARENT
                SetWindowLong(hwnd, style, GetWindowLong(hwnd, style) | flags);
                if ((GetWindowLong(hwnd, style) & flags) != flags)
                {
                    window.Close();
                    hwnd = IntPtr.Zero;
                }
                return window;
            }
        }
    }

    // Worker-only cache. No ValuePattern, text, conversation title or keystrokes.
    internal sealed class ComposerLocator
    {
        private AutomationElement body;
        private IntPtr window;
        private double expires;

        public void Clear() { body = null; window = IntPtr.Zero; }

        public Rect Locate(IntPtr hwnd, double now)
        {
            if (body != null && window == hwnd && now < expires)
            {
                Rect bounds = body.Current.BoundingRectangle;
                if (Valid(bounds)) return bounds;
            }
            Clear();
            var root = AutomationElement.FromHandle(hwnd);
            if (root == null) return Rect.Empty;
            var edits = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            foreach (AutomationElement edit in edits)
            {
                if (edit.Current.IsOffscreen || !(edit.Current.ClassName ?? "").Contains("ProseMirror")) continue;
                var node = edit;
                for (int n = 0; n < 4; ++n)
                {
                    node = TreeWalker.RawViewWalker.GetParent(node);
                    if (node == null) break;
                    if (!(node.Current.ClassName ?? "").Contains("ComposerLayoutBody")) continue;
                    Rect bounds = node.Current.BoundingRectangle;
                    if (!Valid(bounds)) break;
                    body = node; window = hwnd; expires = now + 2;
                    return bounds;
                }
            }
            return Rect.Empty;
        }

        private static bool Valid(Rect r)
        {
            return !r.IsEmpty && r.Width >= 230 && r.Height > 25 && r.Width < 10000 && r.Height < 5000;
        }
    }
}
