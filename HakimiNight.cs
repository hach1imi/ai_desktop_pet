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
        private HakimiDock _hakimiDock;

        private MenuItem HakimiDockMenu()
        {
            var root = new MenuItem { Header = "✨ 星光氖基米 · Antigravity" };
            var enable = new MenuItem { Header = "装饰前台 Antigravity 输入框", IsCheckable = true, IsChecked = _settings.HakimiDock };
            enable.Click += delegate { _settings.HakimiDock = enable.IsChecked; UpdateHakimiDock(); SaveSettings(); };
            root.Items.Add(enable);
            var leap = new MenuItem { Header = "🛹 踩星板跃入输入框 · 原位留猫耳星印", IsCheckable = true, IsChecked = _settings.HakimiLeap };
            leap.Click += delegate {
                _settings.HakimiLeap = leap.IsChecked;
                StopHakimiDock(); UpdateHakimiDock(); SaveSettings();
            };
            root.Items.Add(leap);

            root.Items.Add(new Separator());
            string[] modes = { "自由巡逻追星星（默认）", "靠右蹲守", "靠左蹲守" };
            var modeItems = new MenuItem[modes.Length];
            for (int i = 0; i < modes.Length; i++)
            {
                int choice = i;
                var item = modeItems[i] = new MenuItem { Header = modes[i], IsCheckable = true, IsChecked = _settings.HakimiDockMode == i };
                item.Click += delegate
                {
                    for (int n = 0; n < modeItems.Length; n++) modeItems[n].IsChecked = n == choice;
                    _settings.HakimiDockMode = choice;
                    SaveSettings();
                };
                root.Items.Add(item);
            }

            root.Items.Add(new Separator());
            string[] seasons = { "按季节切换", "圣诞雪夜", "晴朗星夜" };
            var seasonItems = new MenuItem[seasons.Length];
            for (int i = 0; i < seasons.Length; i++)
            {
                int choice = i;
                var item = seasonItems[i] = new MenuItem { Header = seasons[i], IsCheckable = true, IsChecked = _settings.HakimiDockSnow == i };
                item.Click += delegate
                {
                    for (int n = 0; n < seasonItems.Length; n++) seasonItems[n].IsChecked = n == choice;
                    _settings.HakimiDockSnow = choice;
                    SaveSettings();
                };
                root.Items.Add(item);
            }

            return root;
        }

        private void UpdateHakimiDock()
        {
            if (!_settings.HakimiDock) { StopHakimiDock(); return; }
            if (_hakimiDock == null) _hakimiDock = new HakimiDock(this);
        }

        private void StopHakimiDock()
        {
            if (_hakimiDock != null) _hakimiDock.Dispose();
            _hakimiDock = null;
        }

        // Click-through layered WPF overlay for the foreground Antigravity desktop app.
        // Tracks only composer bounding geometry and dark/light theme class via UIA on an MTA worker.
        private sealed partial class HakimiDock : IDisposable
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
            private readonly AntigravityComposerLocator locator = new AntigravityComposerLocator();
            private Window layer;
            private HakimiSky sky;
            private IntPtr handle, target;
            private Bounds frame;
            private Rect anchor = Rect.Empty;
            private bool isLightTheme;
            private int placedX, placedY, placedW, placedH;
            private double smoothY = double.NaN;
            private double lastScaleX, lastScaleY;
            private bool pending, stopped, eligible;
            private double nextProbe, lastGood, nextIdentity;
            private int generation;
            private static readonly TimeSpan Active = TimeSpan.FromMilliseconds(33);
            private static readonly TimeSpan Asleep = TimeSpan.FromMilliseconds(180);

            public HakimiDock(PetWindow owner)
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

            private void Conceal() { Conceal(true); }

            private void Conceal(bool sendHome)
            {
                if (sendHome) StartReturnOrHome();
                if (layer != null && layer.IsVisible) layer.Hide();
                placedW = 0;
                placedH = 0;
                smoothY = double.NaN;
            }

            private static bool IsAntigravityClient(IntPtr h)
            {
                int pid;
                if (GetWindowThreadProcessId(h, out pid) == 0) return false;
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        return String.Equals(p.ProcessName, "Antigravity", StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch (Exception) { return false; }
            }

            private void Probe(IntPtr h, int version, double now)
            {
                pending = true;
                nextProbe = now + 0.14;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Rect result = Rect.Empty;
                    bool light = false;
                    try { result = locator.Locate(h, now, out light); }
                    catch (Exception) { locator.Clear(); }
                    pet.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        pending = false;
                        if (stopped || generation != version || target != h || GetForegroundWindow() != h) return;
                        double received = pet._animClock.Elapsed.TotalSeconds;
                        // Brief UIA disconnect during DOM reflow should not drop or relaunch a leap.
                        if (result.IsEmpty && !anchor.IsEmpty && received - lastGood < 0.5)
                        {
                            nextProbe = received + 0.10;
                            return;
                        }
                        anchor = result;
                        if (!anchor.IsEmpty)
                        {
                            isLightTheme = light;
                            lastGood = received;
                        }
                        else
                        {
                            nextProbe = received + 0.65;
                        }
                    }));
                });
            }

            private string CurrentHakimiMood()
            {
                string pose = pet._acts[0].Pose;
                if (!string.IsNullOrEmpty(pose)) return pose;
                string mood = pet._currentMood;
                if (!string.IsNullOrEmpty(mood)) return mood;
                return "happy";
            }

            private void Tick(object sender, EventArgs e)
            {
                double now = pet._animClock.Elapsed.TotalSeconds;
                IntPtr h = GetForegroundWindow();
                if (target != h || now >= nextIdentity)
                {
                    bool ok = h != IntPtr.Zero && IsAntigravityClient(h);
                    if (target != h || eligible != ok)
                    {
                        target = h;
                        eligible = ok;
                        generation++;
                        launch = ok;
                        anchor = Rect.Empty;
                        nextProbe = 0;
                        Conceal(!ok);
                    }
                    nextIdentity = now + 5.0;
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
                    frame = current;
                    generation++;
                    anchor = Rect.Empty;
                    nextProbe = 0;
                }

                if (!pending && now >= nextProbe) Probe(h, generation, now);

                if (anchor.IsEmpty || now - lastGood > 1.6 ||
                    anchor.Left < frame.L - 12 || anchor.Right > frame.R + 12 ||
                    anchor.Top < frame.T + 72 || anchor.Bottom > frame.B + 12)
                {
                    bool lostForLong = now - lastGood > 1.6;
                    if (lostForLong) launch = true;
                    Conceal(lostForLong);
                    if (timer.Interval != Asleep) timer.Interval = Asleep;
                    return;
                }

                if (timer.Interval != Active) timer.Interval = Active;
                if (layer == null) CreateLayer();
                if (handle == IntPtr.Zero) return;

                var source = HwndSource.FromHwnd(handle);
                if (source == null || source.CompositionTarget == null) { Conceal(); return; }
                var scale = source.CompositionTarget.TransformToDevice;
                double wDip = Math.Round(anchor.Width / scale.M11);
                if (wDip < 220) { Conceal(); return; }

                int targetX = (int)Math.Round(anchor.Left);
                int targetW = (int)Math.Round(anchor.Width);
                int targetH = (int)Math.Round(HakimiSky.SkyHeight * scale.M22);
                int targetY = (int)Math.Round(anchor.Top) - targetH + (int)Math.Round(4 * scale.M22);
                if (targetY < frame.T) { Conceal(); return; }

                bool dpiChanged = Math.Abs(lastScaleX - scale.M11) > 0.01 || Math.Abs(lastScaleY - scale.M22) > 0.01;
                bool snapY = double.IsNaN(smoothY) || placedW == 0 || dpiChanged ||
                             Math.Abs(targetX - placedX) > 4 || Math.Abs(targetW - placedW) > 4 ||
                             Math.Abs(targetY - smoothY) > 320 * scale.M22;
                if (snapY)
                {
                    smoothY = targetY;
                }
                else
                {
                    smoothY += (targetY - smoothY) * 0.42;
                    if (Math.Abs(targetY - smoothY) < 0.75) smoothY = targetY;
                }

                int drawY = (int)Math.Round(smoothY);
                if (drawY < frame.T) drawY = frame.T;

                if (drawY != placedY || targetX != placedX || targetW != placedW || targetH != placedH || dpiChanged)
                {
                    if (Math.Abs(layer.Width - wDip) > 0.5 || dpiChanged) layer.Width = wDip;
                    if (!SetWindowPos(handle, new IntPtr(-1), targetX, drawY, targetW, targetH, 0x0010))
                    {
                        Conceal();
                        return;
                    }
                    placedX = targetX;
                    placedY = drawY;
                    placedW = targetW;
                    placedH = targetH;
                    lastScaleX = scale.M11;
                    lastScaleY = scale.M22;
                }

                NativeMethods.POINT cursor;
                bool nearby = NativeMethods.GetCursorPos(out cursor) &&
                              cursor.X >= anchor.Left - 16 && cursor.X <= anchor.Right + 16 &&
                              cursor.Y >= drawY - 6 && cursor.Y <= anchor.Top + 4;

                int season = pet._settings.HakimiDockSnow;
                bool snow = season == 1 || (season == 0 && IsChristmasSeason());
                int mode = pet._settings.HakimiDockMode;
                if (mode < 0 || mode > 2) mode = 0;

                if (pet._settings.HakimiLeap)
                    Journey(now, scale.M11, scale.M22, drawY, wDip, mode, snow, isLightTheme);

                sky.Animate(now, CurrentHakimiMood(), mode, snow, isLightTheme, nearby);
                if (!layer.IsVisible && GetForegroundWindow() == h) layer.Show();
            }

            private void CreateLayer()
            {
                sky = new HakimiSky(pet.TryArt);
                layer = Overlay(sky, 360, HakimiSky.SkyHeight, "Hakimi · 星光氖基米", out handle);
                layer.Closed += delegate { handle = IntPtr.Zero; timer.Stop(); };
            }

            private static Window Overlay(FrameworkElement visual, double w, double height, string title, out IntPtr hwnd)
            {
                var window = new Window
                {
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    Focusable = false,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    Topmost = true,
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    IsHitTestVisible = false,
                    Width = w,
                    Height = height,
                    Content = visual,
                    Title = title
                };
                hwnd = new WindowInteropHelper(window).EnsureHandle();
                const int style = -20;
                const int flags = 0x08000000 | 0x80 | 0x20; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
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

    // Worker-only UIA cache for Antigravity's composer container.
    // Reads only BoundingRectangle, ControlType, Name, ClassName, IsOffscreen, HasKeyboardFocus.
    // Never reads conversation text, ValuePattern, or keystrokes.
    internal sealed class AntigravityComposerLocator
    {
        private AutomationElement composer;
        private IntPtr window;
        private double expires;
        private bool cachedLight;

        public void Clear()
        {
            composer = null;
            window = IntPtr.Zero;
            expires = 0;
        }

        public Rect Locate(IntPtr hwnd, double now, out bool isLight)
        {
            if (composer != null && window == hwnd && now < expires)
            {
                Rect bounds = composer.Current.BoundingRectangle;
                if (Valid(bounds))
                {
                    isLight = cachedLight;
                    return bounds;
                }
            }
            Clear();
            isLight = cachedLight;
            var root = AutomationElement.FromHandle(hwnd);
            if (root == null) return Rect.Empty;

            AutomationElement found = FindComposer(root);
            if (found == null) return Rect.Empty;
            Rect rect = found.Current.BoundingRectangle;
            if (!Valid(rect)) return Rect.Empty;

            cachedLight = DetectLightTheme(found, cachedLight);
            composer = found;
            window = hwnd;
            expires = now + 2.4;
            isLight = cachedLight;
            return rect;
        }

        private static AutomationElement FindComposer(AutomationElement root)
        {
            var primary = new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
                new PropertyCondition(AutomationElement.NameProperty, "Message input"));
            var hit = MatchInputs(root.FindAll(TreeScope.Descendants, primary));
            if (hit != null) return hit;

            var edits = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
            hit = MatchInputs(edits);
            if (hit != null) return hit;

            var combos = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox));
            return MatchInputs(combos);
        }

        private static AutomationElement MatchInputs(AutomationElementCollection inputs)
        {
            if (inputs == null || inputs.Count == 0) return null;
            AutomationElement best = null;
            double bestScore = double.MinValue;

            foreach (AutomationElement input in inputs)
            {
                if (input == null) continue;
                bool offscreen;
                try { offscreen = input.Current.IsOffscreen; }
                catch (Exception) { continue; }
                if (offscreen) continue;

                AutomationElement card = ClimbToComposerCard(input);
                if (card == null) continue;
                Rect rect;
                try { rect = card.Current.BoundingRectangle; }
                catch (Exception) { continue; }
                if (!Valid(rect)) continue;

                bool focused = false;
                try { focused = input.Current.HasKeyboardFocus; }
                catch (Exception) { }

                double score = (focused ? 100000.0 : 0.0) + rect.Bottom * 2.0 + rect.Width;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = card;
                }
            }
            return best;
        }

        private static AutomationElement ClimbToComposerCard(AutomationElement input)
        {
            AutomationElement node = input;
            AutomationElement fallbackCard = null;
            for (int n = 0; n < 10; ++n)
            {
                node = TreeWalker.RawViewWalker.GetParent(node);
                if (node == null) break;
                string cls = "";
                try { cls = node.Current.ClassName ?? ""; }
                catch (Exception) { break; }

                if (HasClassToken(cls, "surface-composer")) return node;
                if (fallbackCard == null && HasClassToken(cls, "surface-composer-card")) fallbackCard = node;
            }
            return fallbackCard;
        }

        private static bool DetectLightTheme(AutomationElement start, bool fallback)
        {
            AutomationElement node = start;
            for (int n = 0; n < 18; ++n)
            {
                node = TreeWalker.RawViewWalker.GetParent(node);
                if (node == null) break;
                string cls = "";
                try { cls = node.Current.ClassName ?? ""; }
                catch (Exception) { break; }

                if (HasClassToken(cls, "theme-light") || HasClassToken(cls, "light-theme")) return true;
                if (HasClassToken(cls, "theme-dark") || HasClassToken(cls, "dark-theme")) return false;
            }
            return fallback;
        }

        private static bool HasClassToken(string className, string token)
        {
            if (string.IsNullOrEmpty(className)) return false;
            int idx = 0;
            int len = className.Length;
            int tlen = token.Length;
            while (idx <= len - tlen)
            {
                int hit = className.IndexOf(token, idx, StringComparison.Ordinal);
                if (hit < 0) return false;
                bool leftOk = hit == 0 || char.IsWhiteSpace(className[hit - 1]);
                int end = hit + tlen;
                bool rightOk = end == len || char.IsWhiteSpace(className[end]);
                if (leftOk && rightOk) return true;
                idx = hit + 1;
            }
            return false;
        }

        private static bool Valid(Rect r)
        {
            return !r.IsEmpty && r.Width >= 220 && r.Height > 28 && r.Width < 10000 && r.Height < 5000;
        }
    }
}
