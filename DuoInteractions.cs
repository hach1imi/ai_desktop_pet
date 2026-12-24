using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // Hakimi (0) x Astra (1) dedicated duo interactions (visible even when Qwen is offline).
        // 1: Poke horn & blush  2: Anti-gravity floating crystal  3: Starlight fish toss
        // 4: Anti-gravity hammock duo nap  5: Cross-slot starburst high-five
        private DuoStageOverlay _duoOverlay;
        private int _duoKind; // 0 = none, 1..5 = active interaction
        private double _duoStart = -100, _duoDuration, _nextDuoAt = -1;
        private bool _duoManual, _duoFumble, _duoBeatFired;
        private bool _duoNapActive, _duoNapManual, _duoAutoNap = true;
        private uint _duoNapInputTick;
        private double _duoNapStart = -100;
        private int _duoCycle;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }
        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private static uint IdleMilliseconds(out uint lastTick)
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
            if (!GetLastInputInfo(ref info)) { lastTick = 0; return 0; }
            lastTick = info.dwTime;
            return unchecked((uint)Environment.TickCount - info.dwTime);
        }

        private void InitDuoOverlay(Grid actorsGrid)
        {
            _duoOverlay = new DuoStageOverlay(this);
            Grid.SetColumn(_duoOverlay, 0);
            Grid.SetColumnSpan(_duoOverlay, 6);
            Panel.SetZIndex(_duoOverlay, 50);
            actorsGrid.Children.Add(_duoOverlay);
        }

        private MenuItem BuildDuoMenu()
        {
            var root = new MenuItem { Header = "💞 哈基米 × Astra 双人互动" };
            var random = new MenuItem { Header = "🎲 随机演一出双人互动" };
            random.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 0, true); };
            root.Items.Add(random);
            root.Items.Add(new Separator());

            var m1 = new MenuItem { Header = "⚡ 偷戳龙角被抓包" };
            m1.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 1, true); };
            root.Items.Add(m1);

            var m2 = new MenuItem { Header = "🛸 反重力偷浮星晶" };
            m2.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 2, true); };
            root.Items.Add(m2);

            var m3 = new MenuItem { Header = "🐟 跨格抛接星光小鱼干" };
            m3.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 3, true); };
            root.Items.Add(m3);

            var m4 = new MenuItem { Header = "💤 双人靠肩午休（反重力吊床）" };
            m4.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 4, true); };
            root.Items.Add(m4);

            var m5 = new MenuItem { Header = "🙌 跨格击掌碰星花" };
            m5.Click += delegate { TriggerDuo(_animClock.Elapsed.TotalSeconds, 5, true); };
            root.Items.Add(m5);

            root.Items.Add(new Separator());
            var autoNap = new MenuItem { Header = "🌙 挂机 5 分钟自动进入双人午休", IsCheckable = true, IsChecked = _duoAutoNap };
            autoNap.Click += delegate { _duoAutoNap = autoNap.IsChecked; };
            root.Items.Add(autoNap);
            return root;
        }

        private bool DuoReady(bool manual)
        {
            if (IsSplitActive) return false;
            if (_slots[0] == null || _slots[1] == null) return false;
            if (_slots[0].Visibility != Visibility.Visible || _slots[1].Visibility != Visibility.Visible) return false;
            if (_dragging || _airborne) return false;
            // Respect Hakimi flying to Antigravity or Astra flying to Codex (seat opacity == 0 while away).
            if (IsSeatAway(0) || IsSeatAway(1)) return false;
            if (!manual)
            {
                if (_soloKind != 0) return false;
                if (!Free(_acts[0].Mood) || !Free(_acts[1].Mood)) return false;
                if (_acts[0].Pose != "" || _acts[1].Pose != "") return false;
            }
            return true;
        }

        private void TriggerDuo(double now, int kind, bool manual)
        {
            if (!DuoReady(manual))
            {
                if (manual)
                {
                    SayExtra(IsSplitActive
                        ? "💞 当前是自由拆分模式，取消勾选「自由拆分」合体后就能一起演双人互动哦～"
                        : "💞 需要哈基米和 Astra 同时在桌面空闲时才能演双人互动哦～", "duo/busy", 4.0);
                }
                return;
            }
            if (_soloKind != 0)
            {
                _soloKind = 0;
                _soloPet = -1;
                RedrawSolo();
            }
            if (_duoNapActive && kind != 4) EndDuoNap(now, false);
            if (kind == 0)
            {
                // Cycle through the 4 active skits (1, 2, 3, 5)
                int[] pool = { 1, 2, 3, 5 };
                kind = pool[_duoCycle++ % pool.Length];
            }
            if (kind == 4)
            {
                StartDuoNap(now, manual);
                return;
            }
            _duoKind = kind;
            _duoStart = now;
            _duoManual = manual;
            _duoBeatFired = false;
            _duoFumble = kind == 3 && ((((int)(now * 97)) & 3) == 0);
            _duoDuration = kind == 1 ? 4.6 : kind == 2 ? 5.2 : kind == 3 ? 5.6 : 3.4;
            _nextDuoAt = now + 185.0 + (((int)(now * 23)) & 15) * 8.0;

            if (kind == 1)
            {
                SetLookAt(0, 1, now, 3.6);
                SetLookAt(1, 0, now + 1.15, 3.2);
                SayExtra("⚡ 哈基米悄悄凑过去，伸爪戳了一下 Astra 的龙角喵！", "duo/poke", 4.8);
            }
            else if (kind == 2)
            {
                SetLookAt(0, 1, now, 4.8);
                SetLookAt(1, 0, now + 0.3, 4.6);
                SayExtra("🛸 哈基米用反重力把 Astra 的星晶偷偷浮到半空晃悠✦", "duo/float", 5.2);
            }
            else if (kind == 3)
            {
                SetLookAt(0, 1, now, 5.2);
                SetLookAt(1, 0, now, 5.2);
                SayExtra("🐟 哈基米和 Astra 玩起了跨格抛接星光小鱼干✧", "duo/toss", 5.4);
            }
            else if (kind == 5)
            {
                SetLookAt(0, 1, now, 3.0);
                SetLookAt(1, 0, now, 3.0);
                SayExtra("🙌 哈基米和 Astra 跨格击掌，碰出了一朵双色星花✦", "duo/highfive", 4.2);
            }
            if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
        }

        private void StartDuoNap(double now, bool manual)
        {
            _duoKind = 0;
            _duoNapActive = true;
            _duoNapManual = manual;
            _duoNapStart = now;
            uint tick;
            IdleMilliseconds(out tick);
            _duoNapInputTick = tick;
            _acts[1].Play("empty", now, manual ? 14.0 : 3600.0, true);
            ApplyPose(1, now);
            SayExtra(manual
                ? "💤 午休时间～ Astra 抱起星枕，哈基米开反重力飘在旁边当吊床睡啦 zZ"
                : "💤 主人忙别的去了，哈基米和 Astra 趁机靠在一起打个盹 zZ", "duo/nap", 5.2);
            if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
        }

        private void EndDuoNap(double now, bool startled)
        {
            if (!_duoNapActive) return;
            _duoNapActive = false;
            _duoNapManual = false;
            if (_acts[1].Pose == "empty")
            {
                _acts[1].Pose = "";
                ApplyPose(1, now);
            }
            if (startled)
            {
                _wakeAt[0] = now;
                _wakeAt[1] = now;
                SayExtra("✨ 呀！主人回来啦，我们可没有在偷懒喵✦", "duo/wake", 3.6);
            }
            if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
        }

        private void TickDuo(double t)
        {
            // 1. Auto-nap idle monitor & wake-up check
            uint lastTick;
            uint idleMs = IdleMilliseconds(out lastTick);
            if (_duoNapActive)
            {
                bool expired = _duoNapManual && (t - _duoNapStart >= 14.0);
                bool userMoved = !_duoNapManual && lastTick != _duoNapInputTick && idleMs < 2000;
                bool touched = (t - _acts[0].Touch < 0.35) || (t - _acts[1].Touch < 0.35);
                bool interrupted = _dragging || _airborne || IsSplitActive || touched || _slots[0].Visibility != Visibility.Visible || _slots[1].Visibility != Visibility.Visible
                    || IsSeatAway(0) || IsSeatAway(1)
                    || (!Free(_acts[0].Mood) || !Free(_acts[1].Mood));
                if (expired || userMoved || interrupted)
                {
                    EndDuoNap(t, userMoved || touched);
                }
                else if (_duoOverlay != null)
                {
                    _duoOverlay.InvalidateVisual();
                }
                return;
            }
            if (_duoAutoNap && _mode == "live" && _duoKind == 0 && idleMs >= 300000 && DuoReady(false))
            {
                StartDuoNap(t, false);
                return;
            }

            // 2. Active timed duo interaction beats
            if (_duoKind != 0)
            {
                double age = t - _duoStart;
                if (age >= _duoDuration || _dragging || _airborne || IsSplitActive
                    || _slots[0].Visibility != Visibility.Visible || _slots[1].Visibility != Visibility.Visible
                    || IsSeatAway(0) || IsSeatAway(1))
                {
                    _duoKind = 0;
                    if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
                    return;
                }
                if (_duoKind == 1 && !_duoBeatFired && age >= 1.30)
                {
                    _duoBeatFired = true;
                    _acts[1].Play("shy", t, 2.8, true);
                    ApplyPose(1, t);
                    SayExtra("😳 Astra：呀！不许偷戳我的龙角啦！", "duo/poke2", 3.6);
                }
                else if (_duoKind == 3 && !_duoBeatFired && age >= 3.85)
                {
                    _duoBeatFired = true;
                    if (_duoFumble)
                    {
                        _wakeAt[0] = t;
                        SayExtra("💫 呜哇没接住！星光小鱼干精准砸中了哈基米的脑门喵！", "duo/bonk", 3.8);
                    }
                    else
                    {
                        _acts[0].Play("cheer", t, 1.5, true);
                        ApplyPose(0, t);
                        SayExtra("✨ 接住啦！镀了薄荷星辉的小鱼干超级香喵！", "duo/catch", 3.6);
                    }
                }
                if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
                return;
            }

            // 3. Periodic autonomous duo interaction in live mode
            if (_nextDuoAt < 0) _nextDuoAt = t + 140.0;
            if (_mode == "live" && t >= _nextDuoAt && t > _skitAt + 12.0 && DuoReady(false))
            {
                TriggerDuo(t, 0, false);
            }
        }

        private void ApplyDuoMotion(int i, double t, ref double x, ref double y, ref double angle, ref double spring)
        {
            if (i > 1) return;
            if (_duoNapActive)
            {
                double fade = Ease((t - _duoNapStart) / 0.65);
                double breathe = Math.Sin(t * 1.65 + i * 0.7);
                if (i == 0)
                {
                    // Hakimi floats horizontally like a cozy anti-gravity hammock beside Astra
                    x += 28.0 * fade;
                    y += (-42.0 + 4.5 * breathe) * fade;
                    angle += (-82.0 + 3.2 * Math.Sin(t * 1.1)) * fade;
                    spring += 0.015 * breathe * fade;
                }
                else
                {
                    // Astra gently curls with her star pillow
                    x -= 6.0 * fade;
                    y += (4.0 + 2.2 * breathe) * fade;
                    angle += (2.5 * Math.Sin(t * 0.9)) * fade;
                    spring += 0.014 * breathe * fade;
                }
                return;
            }
            if (_duoKind == 0) return;
            double age = t - _duoStart;
            if (age < 0 || age >= _duoDuration) return;

            if (_duoKind == 1)
            {
                // 1. Poke horn & blush recoil
                if (i == 0)
                {
                    double sneak = Bell(age / 1.45);
                    double recoil = Bell((age - 1.35) / 1.40);
                    double hover = Bell((age - 1.65) / 2.20);
                    x += 26.0 * sneak - 12.0 * recoil;
                    y += -9.0 * sneak - 16.0 * hover + 2.5 * Math.Sin(age * 9.0) * hover;
                    angle += 14.0 * sneak - 18.0 * recoil + 8.0 * Math.Sin(age * 6.5) * hover;
                    spring += 0.045 * recoil;
                }
                else
                {
                    double jolt = Bell((age - 1.28) / 0.52);
                    double shy = Bell((age - 1.40) / 2.90);
                    y -= 10.5 * jolt;
                    x += 5.0 * jolt;
                    angle -= 7.0 * jolt;
                    spring += 0.055 * jolt;
                    if (shy > 0) x += 1.4 * Math.Sin(age * 32.0) * shy;
                }
            }
            else if (_duoKind == 2)
            {
                // 2. Anti-gravity floating crystal — both track the hovering gem
                double lift = Ease(age / 0.7) * Ease((_duoDuration - age) / 0.7);
                double sway = Math.Sin(age * 2.6);
                if (i == 0)
                {
                    x += 10.0 * lift;
                    y -= 4.0 * lift + 2.5 * Math.Abs(sway) * lift;
                    angle += (6.5 + 4.0 * sway) * lift;
                }
                else
                {
                    double reach = Bell(((age - 1.2) % 1.3) / 0.65) * lift;
                    x -= 8.0 * lift;
                    y -= 7.5 * reach;
                    angle += (-5.5 + 5.0 * sway) * lift;
                    spring += 0.035 * reach;
                }
            }
            else if (_duoKind == 3)
            {
                // 3. Cross-slot starlight fish toss
                if (i == 0)
                {
                    double wind = Bell(age / 0.55);
                    double throwFwd = Bell((age - 0.35) / 0.55);
                    double catchJump = Bell((age - 3.65) / 0.65);
                    x += -7.0 * wind + 14.0 * throwFwd + (_duoFumble ? 0 : 6.0 * catchJump);
                    y += -15.0 * catchJump + (_duoFumble ? 6.0 * Bell((age - 3.85) / 0.55) : 0);
                    angle += -11.0 * wind + 12.0 * throwFwd + (_duoFumble ? -14.0 * Bell((age - 3.85) / 0.9) : 8.0 * Math.Sin(age * 12.0) * catchJump);
                    spring += 0.075 * catchJump;
                }
                else
                {
                    double catchHop = Bell((age - 1.35) / 0.55);
                    double charge = Bell((age - 1.55) / 0.85);
                    double tossBack = Bell((age - 2.30) / 0.55);
                    x -= 10.0 * catchHop + 12.0 * tossBack;
                    y -= 8.0 * catchHop + 4.0 * charge;
                    angle += 6.0 * catchHop - 10.0 * tossBack;
                    spring += 0.05 * catchHop + 0.03 * tossBack;
                }
            }
            else if (_duoKind == 5)
            {
                // 5. Cross-slot high-five starburst
                double lean = Bell(age / 2.2);
                double hit = Bell((age - 0.95) / 0.55);
                if (i == 0)
                {
                    x += 24.0 * lean;
                    angle += 11.0 * lean - 5.0 * hit;
                }
                else
                {
                    x -= 24.0 * lean;
                    angle += -11.0 * lean + 5.0 * hit;
                }
                y -= 11.0 * hit + 3.0 * lean;
                spring += 0.085 * hit;
            }
        }

        internal bool TryGetSlotCenter(int slotIndex, out Point center)
        {
            center = new Point();
            if (_slots[slotIndex] == null || _duoOverlay == null || _slots[slotIndex].Visibility != Visibility.Visible) return false;
            if (_slots[slotIndex].ActualWidth < 1 || _slots[slotIndex].ActualHeight < 1) return false;
            try
            {
                center = _slots[slotIndex].TranslatePoint(new Point(_slots[slotIndex].ActualWidth * 0.5, _slots[slotIndex].ActualHeight * 0.45), _duoOverlay);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        // Zero-GC cross-slot visual effects overlay for all 5 duo interactions.
        private sealed class DuoStageOverlay : FrameworkElement
        {
            private readonly PetWindow owner;
            private static readonly Brush
                mintBrush = FreezeBrush("#7BFCE8"),
                violetBrush = FreezeBrush("#C99EFF"),
                goldBrush = FreezeBrush("#FFE58C"),
                fishBody = FreezeBrush("#FFB964"),
                fishBelly = FreezeBrush("#FFF2C6"),
                whiteBrush = FreezeBrush("#FFFFFF"),
                cyanGlow = FreezeRadial(Color.FromArgb(145, 92, 248, 236), Color.FromArgb(0, 92, 248, 236)),
                violetGlow = FreezeRadial(Color.FromArgb(155, 186, 128, 255), Color.FromArgb(0, 186, 128, 255)),
                goldGlow = FreezeRadial(Color.FromArgb(165, 255, 224, 128), Color.FromArgb(0, 255, 224, 128));
            private static readonly Pen
                cyanRing = FreezePen("#B86EF7EA", 2.0),
                cyanRingSoft = FreezePen("#706EF7EA", 1.3),
                violetSpark = FreezePen("#D8C696FF", 1.8),
                goldSpark = FreezePen("#E8FFE492", 1.8),
                fishOutline = FreezePen("#3B244F", 1.5),
                zPen = FreezePen("#D8D4ECFF", 2.0);
            private static readonly Geometry
                starGeo = FreezeGeo("M0,-1 Q.14,-.14 .9,0 Q.14,.14 0,1 Q-.14,.14 -.9,0 Q-.14,-.14 0,-1 Z"),
                crystalGeo = FreezeGeo("M0,-14 L9,-2 0,14 -9,-2 Z"),
                fishGeo = FreezeGeo("M14,0 C9,-8 -2,-9 -9,-2 L-16,-7 -13,0 -16,7 -9,2 C-2,9 9,8 14,0 Z"),
                zGeo = FreezeGeo("M-5,-6 L5,-6 -5,6 5,6");

            private readonly MatrixTransform[] xforms = new MatrixTransform[24];
            private int xIdx;

            public DuoStageOverlay(PetWindow host)
            {
                owner = host;
                IsHitTestVisible = false;
                for (int i = 0; i < xforms.Length; i++) xforms[i] = new MatrixTransform();
            }

            private static Brush FreezeBrush(string hex)
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                b.Freeze();
                return b;
            }
            private static Brush FreezeRadial(Color c0, Color c1)
            {
                var b = new RadialGradientBrush(c0, c1);
                b.Freeze();
                return b;
            }
            private static Pen FreezePen(string hex, double w)
            {
                var p = new Pen(FreezeBrush(hex), w)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                p.Freeze();
                return p;
            }
            private static Geometry FreezeGeo(string path)
            {
                var g = Geometry.Parse(path);
                g.Freeze();
                return g;
            }

            private void DrawStar(DrawingContext c, double x, double y, double r, double angle, Brush fill)
            {
                if (xIdx >= xforms.Length || r < 0.8) return;
                Matrix m = Matrix.Identity;
                m.Scale(r, r);
                if (angle != 0) m.Rotate(angle);
                m.Translate(x, y);
                var xf = xforms[xIdx++];
                xf.Matrix = m;
                c.PushTransform(xf);
                c.DrawGeometry(fill, null, starGeo);
                c.Pop();
            }

            private void DrawZ(DrawingContext c, double x, double y, double s, double angle, double alpha)
            {
                if (xIdx >= xforms.Length || alpha < 0.04) return;
                Matrix m = Matrix.Identity;
                m.Scale(s, s);
                m.Rotate(angle);
                m.Translate(x, y);
                var xf = xforms[xIdx++];
                xf.Matrix = m;
                c.PushOpacity(alpha);
                c.PushTransform(xf);
                c.DrawGeometry(null, zPen, zGeo);
                c.Pop();
                c.Pop();
            }

            protected override void OnRender(DrawingContext c)
            {
                if (!owner._duoNapActive && owner._duoKind == 0) return;
                Point p0, p1;
                if (!owner.TryGetSlotCenter(0, out p0) || !owner.TryGetSlotCenter(1, out p1)) return;
                xIdx = 0;
                double t = owner._animClock.Elapsed.TotalSeconds;

                if (owner._duoNapActive)
                {
                    RenderDuoNap(c, p0, p1, t);
                    return;
                }
                double age = t - owner._duoStart;
                if (age < 0 || age >= owner._duoDuration) return;

                if (owner._duoKind == 1) RenderHornPoke(c, p0, p1, age);
                else if (owner._duoKind == 2) RenderFloatingCrystal(c, p0, p1, age);
                else if (owner._duoKind == 3) RenderFishToss(c, p0, p1, age, owner._duoFumble);
                else if (owner._duoKind == 5) RenderHighFive(c, p0, p1, age);
            }

            private void RenderHornPoke(DrawingContext c, Point p0, Point p1, double age)
            {
                // Spark burst right at Astra's left dragon horn at age = 1.25..2.05
                double hitAge = age - 1.25;
                if (hitAge >= 0 && hitAge < 0.85)
                {
                    double u = hitAge / 0.85;
                    double fade = Math.Sin(Math.PI * Math.Sqrt(u));
                    Point horn = new Point(p1.X - 24, p1.Y - 56);
                    c.PushOpacity(fade);
                    c.DrawEllipse(violetGlow, null, horn, 22 * (0.4 + u), 22 * (0.4 + u));
                    c.DrawEllipse(null, goldSpark, horn, 8 + 26 * u, 8 + 26 * u);
                    for (int k = 0; k < 6; k++)
                    {
                        double a = k * 1.0472 + 0.3;
                        double r0 = 5 + 10 * u, r1 = 12 + 28 * u;
                        c.DrawLine(k % 2 == 0 ? goldSpark : violetSpark,
                            new Point(horn.X + Math.Cos(a) * r0, horn.Y + Math.Sin(a) * r0),
                            new Point(horn.X + Math.Cos(a) * r1, horn.Y + Math.Sin(a) * r1));
                    }
                    DrawStar(c, horn.X, horn.Y, 9.5 * fade, hitAge * 140, goldBrush);
                    c.Pop();
                }
                // Cyan anti-gravity hover ring under Hakimi as she recoils playfully
                double hovAge = age - 1.55;
                if (hovAge >= 0 && hovAge < 2.2)
                {
                    double fade = Math.Sin(Math.PI * (hovAge / 2.2));
                    Point foot = new Point(p0.X - 4, p0.Y + 34);
                    c.PushOpacity(0.75 * fade);
                    c.DrawEllipse(null, cyanRing, foot, 26 + 4 * Math.Sin(hovAge * 9), 7);
                    c.DrawEllipse(null, cyanRingSoft, new Point(foot.X, foot.Y + 6), 18, 4.5);
                    c.Pop();
                }
            }

            private void RenderFloatingCrystal(DrawingContext c, Point p0, Point p1, double age)
            {
                double dur = owner._duoDuration;
                double u = age / dur;
                // 1. Expanding anti-gravity rings emitted from Hakimi toward Astra (0.2..1.6s)
                if (age >= 0.15 && age < 1.8)
                {
                    for (int r = 0; r < 3; r++)
                    {
                        double rp = ((age - 0.15) * 1.15 + r * 0.33) % 1.0;
                        double rx = p0.X + 26 + (p1.X - p0.X - 36) * rp;
                        double ry = p0.Y - 6 + (p1.Y - p0.Y - 12) * rp;
                        c.PushOpacity(0.7 * Math.Sin(Math.PI * rp));
                        c.DrawEllipse(null, cyanRingSoft, new Point(rx, ry), 8 + 12 * rp, 12 + 16 * rp);
                        c.Pop();
                    }
                }
                // 2. Floating mint star crystal lifting from Astra's hands, bobbing overhead, then returning
                double lift = PearlDragon.Step(age, 0.45, 1.35) * (1.0 - PearlDragon.Step(age, dur - 1.1, dur - 0.15));
                if (lift > 0.02)
                {
                    Point mid = new Point((p0.X + p1.X) * 0.5, Math.Min(p0.Y, p1.Y) - 64);
                    double gx = p1.X + (mid.X - p1.X) * lift + Math.Sin(age * 2.8) * 24 * lift;
                    double gy = (p1.Y + 8) + (mid.Y - (p1.Y + 8)) * lift + Math.Cos(age * 5.2) * 8 * lift;
                    c.PushOpacity(Math.Min(1.0, lift * 1.5));
                    c.DrawEllipse(cyanGlow, null, new Point(gx, gy), 26, 26);
                    c.DrawEllipse(null, cyanRing, new Point(gx, gy + 14), 16 + 3 * Math.Sin(age * 7), 4.5);
                    if (xIdx < xforms.Length)
                    {
                        Matrix m = Matrix.Identity;
                        m.Rotate(12 * Math.Sin(age * 3.1));
                        m.Translate(gx, gy);
                        var xf = xforms[xIdx++];
                        xf.Matrix = m;
                        c.PushTransform(xf);
                        c.DrawGeometry(mintBrush, fishOutline, crystalGeo);
                        c.Pop();
                    }
                    DrawStar(c, gx, gy - 1, 5.5, age * 90, whiteBrush);
                    DrawStar(c, gx + 17 * Math.Cos(age * 4.5), gy + 11 * Math.Sin(age * 4.5), 4.0, 0, goldBrush);
                    DrawStar(c, gx - 16 * Math.Cos(age * 4.5), gy - 10 * Math.Sin(age * 4.5), 3.6, 0, violetBrush);
                    c.Pop();
                }
            }

            private void RenderFishToss(DrawingContext c, Point p0, Point p1, double age, bool fumble)
            {
                // Phase 1 (0.45..1.45): Hakimi -> Astra; Phase 2 (1.45..2.45): Astra charges with starlight
                // Phase 3 (2.45..3.85): Astra -> Hakimi; Phase 4 (3.85..5.1): Catch sparkle or head-bonk dizzy stars
                double fx = 0, fy = 0, fang = 0;
                bool showFish = false, starCharged = false;
                if (age >= 0.45 && age < 1.45)
                {
                    double u = (age - 0.45) / 1.0;
                    fx = p0.X + (p1.X - p0.X) * u;
                    fy = p0.Y - 12 + (p1.Y - p0.Y) * u - 74 * 4 * u * (1 - u);
                    fang = u * 360.0;
                    showFish = true;
                }
                else if (age >= 1.45 && age < 2.45)
                {
                    double u = (age - 1.45) / 1.0;
                    fx = p1.X - 10;
                    fy = p1.Y - 22 - 8 * Math.Sin(u * Math.PI);
                    fang = 15 * Math.Sin(u * 12);
                    showFish = true;
                    starCharged = u > 0.35;
                    c.PushOpacity(Math.Sin(u * Math.PI));
                    c.DrawEllipse(cyanGlow, null, new Point(fx, fy), 28, 28);
                    c.DrawEllipse(null, cyanRing, new Point(fx, fy), 12 + 18 * u, 12 + 18 * u);
                    c.Pop();
                }
                else if (age >= 2.45 && age < 3.85)
                {
                    double u = (age - 2.45) / 1.40;
                    fx = p1.X + (p0.X - p1.X) * u;
                    double endY = fumble ? (p0.Y - 54) : (p0.Y - 18);
                    fy = (p1.Y - 20) + (endY - (p1.Y - 20)) * u - 82 * 4 * u * (1 - u);
                    fang = -u * 540.0;
                    showFish = true;
                    starCharged = true;
                    // Trailing stardust behind glowing fish
                    for (int k = 1; k <= 3; k++)
                    {
                        double tu = Math.Max(0, u - k * 0.08);
                        double tx = p1.X + (p0.X - p1.X) * tu;
                        double ty = (p1.Y - 20) + (endY - (p1.Y - 20)) * tu - 82 * 4 * tu * (1 - tu);
                        DrawStar(c, tx, ty, 5.5 - k * 1.1, age * 90 + k * 35, k % 2 == 0 ? mintBrush : goldBrush);
                    }
                }
                if (showFish && xIdx < xforms.Length)
                {
                    if (starCharged) c.DrawEllipse(goldGlow, null, new Point(fx, fy), 22, 18);
                    Matrix m = Matrix.Identity;
                    m.Rotate(fang);
                    m.Translate(fx, fy);
                    var xf = xforms[xIdx++];
                    xf.Matrix = m;
                    c.PushTransform(xf);
                    c.DrawGeometry(starCharged ? fishBelly : fishBody, fishOutline, fishGeo);
                    c.DrawEllipse(fishOutline.Brush, null, new Point(6, -1.5), 1.6, 1.6);
                    c.Pop();
                }
                if (age >= 3.85 && age < 5.25)
                {
                    double u = (age - 3.85) / 1.40;
                    double fade = Math.Sin(Math.PI * Math.Sqrt(u));
                    Point head = new Point(p0.X, p0.Y - 52);
                    c.PushOpacity(fade);
                    if (fumble)
                    {
                        // Comedic orbiting dizzy stars above Hakimi's head
                        for (int k = 0; k < 4; k++)
                        {
                            double a = age * 6.5 + k * 1.5708;
                            DrawStar(c, head.X + Math.Cos(a) * 24, head.Y + Math.Sin(a) * 8, 5.2, a * 50, k % 2 == 0 ? goldBrush : violetBrush);
                        }
                    }
                    else
                    {
                        // Joyful sparkle burst on clean catch
                        c.DrawEllipse(goldGlow, null, new Point(p0.X, p0.Y - 24), 28 * (0.4 + u), 28 * (0.4 + u));
                        for (int k = 0; k < 6; k++)
                        {
                            double a = k * 1.0472 + age * 1.8;
                            double r = 10 + 28 * u;
                            DrawStar(c, p0.X + Math.Cos(a) * r, p0.Y - 24 + Math.Sin(a) * r, 5.5 * fade, a * 40, k % 2 == 0 ? mintBrush : goldBrush);
                        }
                    }
                    c.Pop();
                }
            }

            private void RenderDuoNap(DrawingContext c, Point p0, Point p1, double t)
            {
                double fade = PearlDragon.Step(t - owner._duoNapStart, 0, 0.7);
                // Soft anti-gravity hammock cushion under floating Hakimi
                Point ham = new Point(p0.X + 28, p0.Y - 14 + 4.5 * Math.Sin(t * 1.65));
                c.PushOpacity(0.55 * fade);
                c.DrawEllipse(cyanGlow, null, ham, 34, 11);
                c.DrawEllipse(null, cyanRingSoft, ham, 30, 8);
                c.Pop();
                // Synchronized dreamy zZ rising from both pets
                for (int k = 0; k < 4; k++)
                {
                    double u = (t * 0.36 + k * 0.25) % 1.0;
                    Point src = (k % 2 == 0) ? new Point(p0.X + 46, p0.Y - 62) : new Point(p1.X + 24, p1.Y - 46);
                    double zx = src.X + 12 * u + 4 * Math.Sin(u * 6.0 + k);
                    double zy = src.Y - 38 * u;
                    double alpha = Math.Sin(Math.PI * u) * 0.85 * fade;
                    DrawZ(c, zx, zy, 0.65 + 0.55 * u, -10 + 18 * u, alpha);
                }
                // Gentle floating stardust motes
                for (int k = 0; k < 4; k++)
                {
                    double u = (t * 0.28 + k * 0.25 + 0.12) % 1.0;
                    double mx = (p0.X + p1.X) * 0.5 + Math.Sin(k * 2.3 + t * 0.8) * 52;
                    double my = p1.Y - 10 - 54 * u;
                    double r = 3.8 * Math.Sin(Math.PI * u) * fade;
                    DrawStar(c, mx, my, r, t * 30, k % 2 == 0 ? mintBrush : violetBrush);
                }
            }

            private void RenderHighFive(DrawingContext c, Point p0, Point p1, double age)
            {
                double hitAge = age - 0.92;
                if (hitAge < 0 || hitAge >= 1.35) return;
                double u = hitAge / 1.35;
                double fade = Math.Sin(Math.PI * Math.Sqrt(u));
                Point mid = new Point((p0.X + p1.X) * 0.5, (p0.Y + p1.Y) * 0.5 - 24);
                c.PushOpacity(fade);
                c.DrawEllipse(violetGlow, null, mid, 36 * (0.3 + u), 36 * (0.3 + u));
                c.DrawEllipse(cyanGlow, null, mid, 24 * (0.3 + u), 24 * (0.3 + u));
                c.DrawEllipse(null, cyanRing, mid, 10 + 44 * u, 10 + 44 * u);
                c.DrawEllipse(null, goldSpark, mid, 6 + 32 * u, 6 + 32 * u);
                DrawStar(c, mid.X, mid.Y, 13.5 * fade, hitAge * 110, whiteBrush);
                for (int k = 0; k < 8; k++)
                {
                    double a = k * 0.7854 + 0.25 * u;
                    double r = 12 + 48 * u;
                    Brush col = k % 3 == 0 ? mintBrush : k % 3 == 1 ? violetBrush : goldBrush;
                    DrawStar(c, mid.X + Math.Cos(a) * r, mid.Y + Math.Sin(a) * r, (6.0 - 2.0 * u) * fade, a * 45, col);
                }
                c.Pop();
            }
        }
    }
}
