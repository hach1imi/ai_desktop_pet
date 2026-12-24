using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // Solo character micro-actions (0 = none):
        // Hakimi (0): 1 = Anti-gravity hoverboard kickflip, 2 = Anti-gravity yarn ball juggle
        // Astra  (1): 3 = Pocket nebula summon,             4 = Dragon-horn static sneeze
        // Qwen   (2): 5 = Hand-shaken boba tea,             6 = Golden folding fan flourish
        private SoloStageOverlay _soloBackOverlay;
        private SoloStageOverlay _soloOverlay;
        private int _soloPet = -1;
        private int _soloKind;
        private double _soloStart = -100, _soloDuration, _nextSoloAt = -1;
        private bool _soloBeatFired;
        private int _soloCycle;

        private void InitSoloOverlay(Grid actorsGrid)
        {
            _soloBackOverlay = new SoloStageOverlay(this, true, -1);
            Grid.SetColumn(_soloBackOverlay, 0);
            Grid.SetColumnSpan(_soloBackOverlay, 6);
            Panel.SetZIndex(_soloBackOverlay, -1);
            actorsGrid.Children.Add(_soloBackOverlay);

            _soloOverlay = new SoloStageOverlay(this, false, -1);
            Grid.SetColumn(_soloOverlay, 0);
            Grid.SetColumnSpan(_soloOverlay, 6);
            Panel.SetZIndex(_soloOverlay, 49);
            actorsGrid.Children.Add(_soloOverlay);
        }

        private void RedrawSolo()
        {
            if (_soloBackOverlay != null) _soloBackOverlay.InvalidateVisual();
            if (_soloOverlay != null) _soloOverlay.InvalidateVisual();
            InvalidateSplitSoloOverlays();
        }

        private MenuItem BuildSoloMenu()
        {
            var root = new MenuItem { Header = "✨ 单人小动作" };
            var rnd = new MenuItem { Header = "🎲 随机演一个单人小动作" };
            rnd.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 0, true); };
            root.Items.Add(rnd);
            root.Items.Add(new Separator());

            var s1 = new MenuItem { Header = "🛸 哈基米：反重力滑板空翻" };
            s1.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 1, true); };
            root.Items.Add(s1);

            var s2 = new MenuItem { Header = "🧶 哈基米：反重力毛线球杂耍" };
            s2.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 2, true); };
            root.Items.Add(s2);

            root.Items.Add(new Separator());
            var s3 = new MenuItem { Header = "🌌 Astra：掌心迷你星云召唤" };
            s3.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 3, true); };
            root.Items.Add(s3);

            var s4 = new MenuItem { Header = "⚡ Astra：龙角小静电打喷嚏" };
            s4.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 4, true); };
            root.Items.Add(s4);

            root.Items.Add(new Separator());
            var s5 = new MenuItem { Header = "🧋 千问：摇摇手打烤珍珠奶茶" };
            s5.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 5, true); };
            root.Items.Add(s5);

            var s6 = new MenuItem { Header = "✨ 千问：金粉折扇优雅一扇" };
            s6.Click += delegate { TriggerSolo(_animClock.Elapsed.TotalSeconds, 6, true); };
            root.Items.Add(s6);

            return root;
        }

        private static double Clamp01(double v) { return v <= 0.0 ? 0.0 : (v >= 1.0 ? 1.0 : v); }
        private static double Smooth01(double v) { double u = Clamp01(v); return u * u * (3.0 - 2.0 * u); }

        private static int SoloOwner(int kind)
        {
            if (kind == 1 || kind == 2) return 0;
            if (kind == 3 || kind == 4) return 1;
            if (kind == 5 || kind == 6) return 2;
            return -1;
        }

        private bool IsSeatAway(int pet)
        {
            return (pet == 0 || pet == 1) && _slots[pet] != null &&
                   _slots[pet].Children.Count > 0 && _slots[pet].Children[0].Opacity < 0.5;
        }

        private bool SoloReady(int pet, bool manual)
        {
            if (pet < 0 || pet > 2 || _slots[pet] == null) return false;
            if (_slots[pet].Visibility != Visibility.Visible) return false;
            if (_dragging) return false;
            if (pet == 0 && _airborne) return false;
            if (IsSeatAway(pet)) return false;
            if (_duoKind != 0 || _duoNapActive) return false;
            if (!manual)
            {
                if (!Free(_acts[pet].Mood)) return false;
                if (_acts[pet].Pose != "") return false;
            }
            return true;
        }

        private void TriggerSolo(double now, int kind, bool manual)
        {
            if (kind == 0)
            {
                int[] order = { 1, 3, 2, 4, 5, 6 };
                int chosen = 0;
                for (int step = 0; step < order.Length; step++)
                {
                    int cand = order[(_soloCycle + step) % order.Length];
                    if (SoloReady(SoloOwner(cand), manual))
                    {
                        chosen = cand;
                        _soloCycle = (_soloCycle + step + 1) % order.Length;
                        break;
                    }
                }
                if (chosen == 0)
                {
                    if (manual) SayExtra("✨ 当前没有空闲的小伙伴可以表演单人小动作哦～", "solo/busy", 3.6);
                    else _nextSoloAt = now + 45.0;
                    return;
                }
                kind = chosen;
            }

            int pet = SoloOwner(kind);
            if (!SoloReady(pet, manual))
            {
                if (manual)
                {
                    string who = pet == 0 ? "哈基米" : pet == 1 ? "Astra" : "千问大小姐";
                    SayExtra("✨ " + who + "现在不在桌面上或正忙着呢～", "solo/busy", 3.6);
                }
                return;
            }

            _soloPet = pet;
            _soloKind = kind;
            _soloStart = now;
            _soloBeatFired = false;
            _soloDuration = kind == 1 ? 3.8 : kind == 2 ? 5.2 : kind == 3 ? 4.8 : kind == 4 ? 3.8 : kind == 5 ? 4.0 : 4.2;
            _nextSoloAt = now + 115.0 + (((int)(now * 37)) & 15) * 5.0;

            if (kind == 1)
                SayExtra("🛸 哈基米召出霓虹反重力星板，蓄力起跳准备 360° 尖翻喵！", "solo/flip", 3.8);
            else if (kind == 2)
                SayExtra("🧶 哈基米展开反重力星环力场，三色毛线球起飞杂耍喵✦", "solo/juggle", 4.6);
            else if (kind == 3)
                SayExtra("🌌 Astra 掌心浮现了一团迷你星云，星辉轻轻旋转✧", "solo/nebula", 4.6);
            else if (kind == 4)
                SayExtra("⚡ Astra 的龙角滋啦冒出一点小静电… 阿、阿嚏！", "solo/sneeze", 4.2);
            else if (kind == 5)
                SayExtra("🧋 千问大小姐摇了摇手打烤珍珠奶茶，香气四溢～", "solo/boba", 4.0);
            else if (kind == 6)
                SayExtra("✨ 千问大小姐轻摇金粉折扇，优雅值拉满～", "solo/fan", 4.2);

            RedrawSolo();
        }

        private void TickSolo(double t)
        {
            if (_soloKind != 0)
            {
                double age = t - _soloStart;
                bool gone = _soloPet < 0 || _slots[_soloPet].Visibility != Visibility.Visible
                    || _dragging || (_soloPet == 0 && _airborne)
                    || IsSeatAway(_soloPet)
                    || _duoKind != 0 || _duoNapActive;
                if (age >= _soloDuration || gone)
                {
                    _soloKind = 0;
                    _soloPet = -1;
                    RedrawSolo();
                    return;
                }
                if (_soloKind == 1 && !_soloBeatFired && age >= 1.76)
                {
                    _soloBeatFired = true;
                    _acts[0].Play("cheer", t, 1.75, true);
                    ApplyPose(0, t);
                    SayExtra("🛹 完美落板！反重力 360° 尖翻满分稳住喵✨", "solo/flip2", 3.2);
                }
                else if (_soloKind == 2 && !_soloBeatFired && age >= 3.55)
                {
                    _soloBeatFired = true;
                    _acts[0].Play("cheer", t, 1.45, true);
                    ApplyPose(0, t);
                    SayExtra("🧶 哎呀金毛线球弹到呆毛上啦！照样稳稳接住喵✨", "solo/juggle2", 3.4);
                }
                else if (_soloKind == 4 && !_soloBeatFired && age >= 1.55)
                {
                    _soloBeatFired = true;
                    _acts[1].Play("shy", t, 1.9, true);
                    ApplyPose(1, t);
                    SayExtra("😳 Astra：唔… 只是龙角静电打了个小喷嚏，不许笑！", "solo/sneeze2", 3.4);
                }
                RedrawSolo();
                return;
            }

            if (_nextSoloAt < 0) _nextSoloAt = t + 75.0;
            if (_mode == "live" && t >= _nextSoloAt && _duoKind == 0 && !_duoNapActive && t > _skitAt + 10.0)
            {
                TriggerSolo(t, 0, false);
            }
        }

        private void ApplySoloMotion(int i, double t, ref double x, ref double y, ref double angle, ref double spring)
        {
            if (_soloKind == 0 || i != _soloPet) return;
            double age = t - _soloStart;
            if (age < 0 || age >= _soloDuration) return;

            if (_soloKind == 1)
            {
                // 1. Cyber Hoverboard 360 Kickflip + Victory Hover Cruise
                double crouch = Bell(age / 0.44);
                double jumpU = Clamp01((age - 0.42) / 1.34);
                double jump = jumpU > 0.0 && jumpU < 1.0 ? Math.Pow(Math.Sin(Math.PI * jumpU), 0.86) : 0.0;
                double flipEase = Smooth01((age - 0.48) / 1.16);
                double land = Bell((age - 1.76) / 0.52);
                double cruiseEnv = Smooth01((age - 2.15) / 0.35) * Smooth01((_soloDuration - age) / 0.55);
                double cruiseBob = Math.Sin((age - 2.15) * 4.6) * 3.4 * cruiseEnv;
                double hoverLift = -7.5 * Smooth01(age / 0.25) * Smooth01((_soloDuration - age) / 0.45);

                x += Math.Sin(age * 3.2) * 4.5 * cruiseEnv;
                y += hoverLift + 7.5 * crouch - 44.0 * jump + 8.5 * land + cruiseBob;
                angle += 360.0 * flipEase + 4.5 * Math.Sin((age - 1.76) * 9.0) * land + 3.2 * Math.Cos((age - 2.15) * 4.6) * cruiseEnv;
                spring += 0.095 * crouch - 0.060 * jump + 0.105 * land;
            }
            else if (_soloKind == 2)
            {
                // 2. Anti-Gravity Yarn Ball Cascade -> Zero-G Levitation Spin -> Cute Ahoge Boop!
                double env = Smooth01(age / 0.42) * Smooth01((_soloDuration - age) / 0.55);
                double juggleEnv = Smooth01((age - 0.35) / 0.35) * (1.0 - Smooth01((age - 2.25) / 0.35));
                double orbitEnv = Smooth01((age - 2.15) / 0.40) * (1.0 - Smooth01((age - 3.45) / 0.30));
                double boop = Bell((age - 3.56) / 0.42);
                double bop = Math.Sin(age * 5.6);

                x += (6.5 * bop * juggleEnv) + (3.0 * Math.Sin(age * 2.8) * orbitEnv);
                y += -(3.5 + 4.2 * Math.Abs(bop)) * juggleEnv
                     -(11.0 + 3.2 * Math.Sin(age * 4.2)) * orbitEnv
                     + 8.5 * boop
                     - 2.0 * env;
                angle += (7.8 * bop * juggleEnv) + (4.5 * Math.Cos(age * 3.0) * orbitEnv) - 6.5 * boop;
                spring += 0.030 * Math.Abs(bop) * juggleEnv - 0.025 * orbitEnv + 0.115 * boop;
            }
            else if (_soloKind == 3)
            {
                // 3. Pocket nebula summon
                double env = Ease(age / 0.65) * Ease((_soloDuration - age) / 0.65);
                double floatWave = Math.Sin(age * 2.4);
                y -= (5.5 + 2.8 * floatWave) * env;
                angle += (-4.0 + 2.5 * Math.Cos(age * 2.1)) * env;
                spring += 0.020 * floatWave * env;
            }
            else if (_soloKind == 4)
            {
                // 4. Dragon-horn static sneeze
                double inhale = Bell((age - 0.10) / 1.15);
                double sneeze = Bell((age - 1.28) / 0.48);
                double recover = Bell((age - 1.70) / 1.80);
                y += -6.5 * inhale + 5.5 * sneeze;
                angle += -11.0 * inhale + 16.0 * sneeze + 2.2 * Math.Sin(age * 24.0) * recover;
                spring += -0.045 * inhale + 0.095 * sneeze;
            }
            else if (_soloKind == 5)
            {
                // 5. Hand-shaken boba tea
                double env = Ease(age / 0.35) * Ease((_soloDuration - age) / 0.50);
                double shakeWindow = Bell((age - 0.35) / 2.40);
                double shake = Math.Sin(age * 22.0) * shakeWindow;
                double sip = Bell((age - 2.75) / 1.10);
                x += 3.2 * shake;
                y += -3.5 * Math.Abs(shake) - 3.0 * sip;
                angle += 8.5 * shake - 6.0 * sip * env;
                spring += 0.032 * Math.Abs(shake);
            }
            else if (_soloKind == 6)
            {
                // 6. Golden folding fan flourish
                double env = Ease(age / 0.55) * Ease((_soloDuration - age) / 0.60);
                double sway = Math.Sin(age * 3.1);
                x += 3.5 * sway * env;
                y -= (4.0 + 2.0 * Math.Cos(age * 3.1)) * env;
                angle += (6.5 * sway - 3.5) * env;
                spring += 0.018 * env;
            }
        }

        private sealed class SoloStageOverlay : FrameworkElement
        {
            private readonly PetWindow owner;
            private readonly bool isBackLayer;
            private readonly int podFilter; // -1 = main window (all when merged, Hakimi 0 when split); 1/2 = split pod

            // Zero-GC frozen brushes, pens & high-craft vector DrawingGroups
            private static readonly Brush
                whiteCore = FreezeBrush("#FFFFFF"),
                cyanCore = FreezeBrush("#E680FFF5"),
                cyanGlow = FreezeRadial(Color.FromArgb(165, 108, 224, 255), Color.FromArgb(0, 108, 224, 255)),
                roseCore = FreezeBrush("#F472B6"),
                roseGlow = FreezeRadial(Color.FromArgb(145, 244, 114, 182), Color.FromArgb(0, 244, 114, 182)),
                amberCore = FreezeBrush("#FBBF24"),
                amberGlow = FreezeRadial(Color.FromArgb(155, 251, 191, 36), Color.FromArgb(0, 251, 191, 36)),
                periwinkleCore = FreezeBrush("#8B7CFF"),
                mintCore = FreezeBrush("#EB96FFD8"),
                violetCore = FreezeBrush("#EBBA88FF"),
                violetGlow = FreezeRadial(Color.FromArgb(165, 160, 120, 255), Color.FromArgb(0, 160, 120, 255)),
                goldCore = FreezeBrush("#F5FFE28A"),
                goldGlow = FreezeRadial(Color.FromArgb(165, 255, 218, 120), Color.FromArgb(0, 255, 218, 120)),
                teaBody = FreezeBrush("#F0E6B47C"),
                teaTop = FreezeBrush("#F5FFF3DD"),
                bobaPearl = FreezeBrush("#E63E2318"),
                fanFill = FreezeBrush("#CCFFF0C2");

            private static readonly Pen
                outline = FreezePen("#26194A", 2.0),
                outlineThin = FreezePen("#2E1D57", 1.35),
                tailInk = FreezePen("#D826194A", 3.9),
                cyanPen = FreezePen("#E87DD3FC", 2.4),
                cyanSoft = FreezePen("#9680D8FF", 1.4),
                rosePen = FreezePen("#E4F472B6", 2.4),
                amberPen = FreezePen("#E4FBBF24", 2.2),
                periwinklePen = FreezePen("#D88B7CFF", 2.0),
                ringHaloPen = FreezePen("#447DD3FC", 6.5),
                ringOuterPen = FreezePen("#D47DD3FC", 2.0),
                ringInnerPen = FreezePen("#AAC4B5FD", 1.2),
                arcTrailGlow = FreezePen("#487DD3FC", 9.0),
                arcTrailCyan = FreezePen("#DE7DD3FC", 3.8),
                arcTrailRose = FreezePen("#D0F472B6", 3.0),
                arcTrailGold = FreezePen("#D0FBBF24", 2.4),
                sheenPen = FreezePen("#D8FFFFFF", 1.35),
                violetPen = FreezePen("#E0C89AFF", 1.8),
                mintPen = FreezePen("#D086FFD6", 1.5),
                goldPen = FreezePen("#E8FFD978", 1.8),
                teaOutline = FreezePen("#7A4A28", 1.4),
                strawPen = FreezePen("#E8FF7E9D", 2.2),
                fanRib = FreezePen("#D8C99238", 1.3);

            private static readonly Geometry
                starGeo = FreezeGeo("M0,-1 Q.15,-.15 .9,0 Q.15,.15 0,1 Q-.15,.15 -.9,0 Q-.15,-.15 0,-1 Z"),
                fanGeo = FreezeGeo("M0,0 L-18,-18 A25,25 0 0 1 18,-18 Z"),
                cupGeo = FreezeGeo("M-8,-10 L8,-10 L6,10 L-6,10 Z"),
                ringBackArc = FreezeGeo("M-94,0 A94,27 0 0 1 94,0"),
                ringFrontArc = FreezeGeo("M94,0 A94,27 0 0 1 -94,0"),
                ringInnerBackArc = FreezeGeo("M-82,0 A82,22 0 0 1 82,0"),
                ringInnerFrontArc = FreezeGeo("M82,0 A82,22 0 0 1 -82,0");

            // Deluxe Cyber-Cat Anti-Gravity Hoverboard (matching NeonBoard.cs aesthetic!)
            private static readonly DrawingGroup cyberBoard = BuildCyberBoard();
            private static readonly DrawingGroup thrusterFlame = BuildThrusterFlame();
            // 3 plump hand-wound illustrated wool yarn balls (Rose-Pink, Golden-Amber, Periwinkle-Violet)
            private static readonly DrawingGroup[] yarnBalls =
            {
                BuildYarnBall("#FFE4F1", "#F472B6", "#DB2777", "#B89D174D", "#CCFFF1F8"),
                BuildYarnBall("#FEF9C3", "#FBBF24", "#D97706", "#B8B45309", "#CCFFFBEB"),
                BuildYarnBall("#EDE9FE", "#8B7CFF", "#6D28D9", "#B84C1D95", "#CCF5F3FF")
            };
            private static readonly Pen[] yarnTailPens =
            {
                FreezePen("#FFF472B6", 2.2),
                FreezePen("#FFFBBF24", 2.2),
                FreezePen("#FF8B7CFF", 2.2)
            };
            private static readonly Pen[] yarnTailHighlights =
            {
                FreezePen("#B8FFD6EB", 0.9),
                FreezePen("#B8FEF08A", 0.9),
                FreezePen("#B8DDD6FE", 0.9)
            };
            private static readonly Brush[] yarnAuras =
            {
                roseGlow, amberGlow, violetGlow
            };

            private readonly MatrixTransform[] xforms = new MatrixTransform[48];
            private int xIdx;

            public SoloStageOverlay(PetWindow host, bool backLayer, int filter)
            {
                owner = host;
                isBackLayer = backLayer;
                podFilter = filter;
                IsHitTestVisible = false;
                for (int i = 0; i < xforms.Length; i++) xforms[i] = new MatrixTransform();
            }

            private static Brush FreezeBrush(string hex)
            {
                var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                b.Freeze();
                return b;
            }
            private static Brush FreezeGrad(string a, string b, string c, double angle)
            {
                var g = new LinearGradientBrush(
                    (Color)ColorConverter.ConvertFromString(a),
                    (Color)ColorConverter.ConvertFromString(c), angle);
                g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(b), 0.55));
                g.Freeze();
                return g;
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

            private static DrawingGroup BuildCyberBoard()
            {
                var deck = FreezeGrad("#E0F2FE", "#60A5FA", "#4F46E5", 90);
                var core = FreezeGrad("#31266B", "#1E1B4B", "#0F172A", 90);
                var rim = FreezePen("#B893C5FD", 1.25);

                var g = new DrawingGroup();
                using (var c = g.Open())
                {
                    // Rear thruster housing pod (-X)
                    c.DrawGeometry(core, outline, Geometry.Parse("M-46,-2 L-33,-4 L-33,7 L-46,6 Z"));
                    // Main aerodynamic cyber-hoverboard bevel hull
                    c.DrawGeometry(deck, outline, Geometry.Parse(
                        "M-40,1 C-36,-7 -10,-10 20,-8 C38,-7 51,-2 57,2 C49,8 28,11 -6,10 C-27,9 -38,7 -40,1 Z"));
                    // Recessed deep-starlight tech core deck
                    c.DrawGeometry(core, rim, Geometry.Parse(
                        "M-32,1 C-27,-4 -6,-6 19,-4 C33,-3 43,-1 47,2 C39,5 22,7 -6,7 C-22,6 -29,4 -32,1 Z"));
                    // Bright neon top rail specular sheen + star emblem center
                    c.DrawGeometry(null, sheenPen, Geometry.Parse("M-24,-3.5 Q10,-7 40,-1"));
                    c.DrawGeometry(goldCore, null, Geometry.Parse("M6,-3 L7.2,-0.2 10.5,0.6 7.2,1.5 6,4.2 4.8,1.5 1.5,0.6 4.8,-0.2 Z"));
                    // Signature heterochromia cat-ear front winglet fins on the nose (+X)
                    c.DrawGeometry(roseCore, outlineThin, Geometry.Parse("M40,-4 L50,-13 L51,-1.5 Z"));
                    c.DrawGeometry(amberCore, outlineThin, Geometry.Parse("M32,-5.5 L39,-13 L42,-3.5 Z"));
                    // Glowing anti-gravity repulsor discs underneath
                    c.DrawEllipse(cyanCore, null, new Point(-17, 9.2), 11.5, 2.8);
                    c.DrawEllipse(roseCore, null, new Point(19, 8.6), 11.5, 2.8);
                    c.DrawEllipse(whiteCore, null, new Point(-17, 9.2), 5.6, 1.3);
                    c.DrawEllipse(whiteCore, null, new Point(19, 8.6), 5.6, 1.3);
                }
                g.Freeze();
                return g;
            }

            private static DrawingGroup BuildThrusterFlame()
            {
                var outerFlame = FreezeGrad("#FFFBEB", "#FBBF24", "#F472B6", 0);
                var g = new DrawingGroup();
                using (var c = g.Open())
                {
                    // Anchored at local (0, 0) nozzle origin so horizontal flameScale never detaches from the board!
                    c.DrawGeometry(outerFlame, null, Geometry.Parse(
                        "M0,-1.6 C-15,-7.6 -31,-4.6 -43,-0.6 C-29,3.4 -15,5.4 0,2.0 Z"));
                    c.DrawGeometry(whiteCore, null, Geometry.Parse(
                        "M0,-0.6 C-10,-3.1 -19,-2.1 -26,-0.1 C-17,1.7 -8,2.1 0,1.1 Z"));
                }
                g.Freeze();
                return g;
            }

            private static DrawingGroup BuildYarnBall(string lightHex, string midHex, string darkHex, string grooveHex, string sheenHex)
            {
                const double r = 14.0;
                var sphere = new RadialGradientBrush(
                    (Color)ColorConverter.ConvertFromString(lightHex),
                    (Color)ColorConverter.ConvertFromString(darkHex));
                sphere.GradientOrigin = new Point(0.32, 0.26);
                sphere.Center = new Point(0.38, 0.36);
                sphere.RadiusX = 0.76;
                sphere.RadiusY = 0.76;
                sphere.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(midHex), 0.58));
                sphere.Freeze();

                var bandFill = FreezeBrush(midHex);
                var bandLight = FreezeBrush(lightHex);
                var groove = FreezePen(grooveHex, 1.25);
                var highlight = FreezePen(sheenHex, 1.05);
                var clipCircle = new EllipseGeometry(new Point(0, 0), r - 0.3, r - 0.3);
                clipCircle.Freeze();

                var g = new DrawingGroup();
                using (var c = g.Open())
                {
                    // Plump soft shaded wool sphere base
                    c.DrawEllipse(sphere, null, new Point(0, 0), r, r);

                    // Clipped overlapping directional wool yarn bands (3 distinct wrapped bundles, never waffle!)
                    c.PushClip(clipCircle);

                    // Band 1 (back-lower-right curved yarn bundle)
                    c.DrawGeometry(null, groove, Geometry.Parse("M-12,11 C-2,10 6,3 13,-8 M-7,15 C2,12 9,6 15,-3"));
                    c.DrawGeometry(null, highlight, Geometry.Parse("M-11,10 C-2,9 6,2 12,-9"));

                    // Band 2 (upper-left crown wrap tucked cleanly behind Band 3)
                    c.DrawGeometry(null, groove, Geometry.Parse("M-13,-2 C-8,-10 0,-13 11,-11 M-14,3 C-8,-5 0,-8 12,-6"));
                    c.DrawGeometry(null, highlight, Geometry.Parse("M-12,-3 C-7,-11 0,-14 10,-12"));

                    // Band 3 (prominent diagonal front-sweeping wool ribbon masking intersection cleanly!)
                    c.DrawGeometry(bandFill, null, Geometry.Parse("M-14,-8 C-4,-6 5,2 12,13 L5,15 C-1,5 -8,-1 -15,-2 Z"));
                    c.DrawGeometry(bandLight, null, Geometry.Parse("M-13,-7 C-4,-5 3,1 9,9 L7,10 C1,3 -5,-2 -13,-4 Z"));
                    c.DrawGeometry(null, groove, Geometry.Parse("M-14,-8 C-4,-6 5,2 12,13 M-15,-4 C-6,-2 2,5 8,15 M-15,0 C-8,1 -1,7 5,15"));
                    c.DrawGeometry(null, highlight, Geometry.Parse("M-13,-7 C-4,-5 4,2 10,12 M-14,-3 C-6,-1 1,5 7,14"));

                    // Soft cozy upper-left glossy sheen highlight
                    c.DrawEllipse(FreezeBrush("#88FFFFFF"), null, new Point(-4.6, -5.8), 3.6, 2.2);
                    c.Pop();

                    // Crisp chibi sticker contour matching Hakimi's art style!
                    c.DrawEllipse(null, outline, new Point(0, 0), r, r);
                }
                g.Freeze();
                return g;
            }

            private void DrawStar(DrawingContext c, double x, double y, double r, double deg, Brush fill)
            {
                if (xIdx >= xforms.Length || r < 0.8) return;
                Matrix m = Matrix.Identity;
                m.Scale(r, r);
                if (deg != 0) m.Rotate(deg);
                m.Translate(x, y);
                MatrixTransform tf = xforms[xIdx++];
                tf.Matrix = m;
                c.PushTransform(tf);
                c.DrawGeometry(fill, null, starGeo);
                c.Pop();
            }

            private void DrawTransformed(DrawingContext c, Geometry geo, Brush fill, Pen pen, double x, double y, double sx, double sy, double deg)
            {
                if (xIdx >= xforms.Length) return;
                Matrix m = Matrix.Identity;
                m.Scale(sx, sy);
                if (deg != 0) m.Rotate(deg);
                m.Translate(x, y);
                MatrixTransform tf = xforms[xIdx++];
                tf.Matrix = m;
                c.PushTransform(tf);
                c.DrawGeometry(fill, pen, geo);
                c.Pop();
            }

            private void DrawGroup(DrawingContext c, DrawingGroup grp, double x, double y, double sx, double sy, double deg)
            {
                if (xIdx >= xforms.Length) return;
                Matrix m = Matrix.Identity;
                m.Scale(sx, sy);
                if (deg != 0) m.Rotate(deg);
                m.Translate(x, y);
                MatrixTransform tf = xforms[xIdx++];
                tf.Matrix = m;
                c.PushTransform(tf);
                c.DrawDrawing(grp);
                c.Pop();
            }

            private bool TrySlotMetrics(int idx, out Point center, out double topY, out double feetY, out double scale)
            {
                center = new Point();
                topY = 0;
                feetY = 0;
                scale = 1.0;
                Grid slot = owner._slots[idx];
                if (slot == null || slot.Visibility != Visibility.Visible || slot.ActualWidth < 2) return false;
                try
                {
                    center = slot.TranslatePoint(new Point(slot.ActualWidth * 0.5, slot.ActualHeight * 0.5), this);
                    if (slot.Children.Count > 0)
                    {
                        var box = slot.Children[0] as FrameworkElement;
                        if (box != null && box.ActualHeight > 20)
                        {
                            Point top = box.TranslatePoint(new Point(box.ActualWidth * 0.5, 0), this);
                            Point bot = box.TranslatePoint(new Point(box.ActualWidth * 0.5, box.ActualHeight), this);
                            center = new Point((top.X + bot.X) * 0.5, (top.Y + bot.Y) * 0.5);
                            topY = top.Y;
                            feetY = bot.Y - box.ActualHeight * 0.06;
                            scale = box.ActualHeight / 194.0;
                            return true;
                        }
                    }
                    topY = center.Y - 82;
                    feetY = center.Y + 62;
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            protected override void OnRender(DrawingContext c)
            {
                if (owner._soloKind == 0 || owner._soloPet < 0) return;
                if (podFilter == -1)
                {
                    if (owner.IsSplitActive && owner._soloPet != 0) return;
                }
                else
                {
                    if (!owner.IsSplitActive || owner._soloPet != podFilter) return;
                }
                double t = owner._animClock.Elapsed.TotalSeconds;
                double age = t - owner._soloStart;
                if (age < 0 || age >= owner._soloDuration) return;

                Point p;
                double topY, feetY, sc;
                if (!TrySlotMetrics(owner._soloPet, out p, out topY, out feetY, out sc)) return;
                xIdx = 0;

                int kind = owner._soloKind;
                if (kind == 1) RenderHoverboardFlip(c, p, feetY, sc, age, owner._soloDuration);
                else if (kind == 2) RenderYarnJuggle(c, p, topY, feetY, sc, age, owner._soloDuration);
                else if (!isBackLayer)
                {
                    if (kind == 3) RenderPocketNebula(c, p, age, owner._soloDuration);
                    else if (kind == 4) RenderStaticSneeze(c, p, age);
                    else if (kind == 5) RenderBobaShake(c, p, age, owner._soloDuration);
                    else if (kind == 6) RenderGoldenFan(c, p, age, owner._soloDuration);
                }
            }

            private bool TryHakimiRig(out Point pivotPt, out Point bootPt, out Point ahogePt, out Vector downDir, out double liveAngleDeg)
            {
                pivotPt = new Point();
                bootPt = new Point();
                ahogePt = new Point();
                downDir = new Vector(0, 1);
                liveAngleDeg = 0.0;
                Image img = owner._hakimiImage;
                if (img == null || img.ActualWidth < 10) return false;
                try
                {
                    pivotPt = img.TranslatePoint(new Point(92.0, 120.0), this);
                    bootPt = img.TranslatePoint(new Point(92.0, 180.0), this);
                    ahogePt = img.TranslatePoint(new Point(92.0, 5.0), this);
                    Vector v = bootPt - pivotPt;
                    double len = v.Length;
                    if (len > 1.0)
                    {
                        downDir = new Vector(v.X / len, v.Y / len);
                        liveAngleDeg = Math.Atan2(-downDir.X, downDir.Y) * (180.0 / Math.PI);
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            // =========================================================================
            // DELUXE SOLO 1: CYBER-CAT ANTI-GRAVITY HOVERBOARD 360 KICKFLIP
            // Tracks Hakimi's exact live rotated boots so the board orbits 360° glued to her boots!
            // =========================================================================
            private void RenderHoverboardFlip(DrawingContext c, Point p, double feetY, double sc, double age, double dur)
            {
                double summon = Smooth01(age / 0.28);
                double fadeOut = Smooth01((dur - age) / 0.45);
                double env = summon * fadeOut;
                if (env <= 0.01) return;

                double crouch = Bell(age / 0.44);
                double jumpU = Clamp01((age - 0.42) / 1.34);
                double jump = jumpU > 0.0 && jumpU < 1.0 ? Math.Pow(Math.Sin(Math.PI * jumpU), 0.86) : 0.0;
                double flipT = Clamp01((age - 0.48) / 1.16);
                double flipEase = flipT * flipT * (3.0 - 2.0 * flipT);
                double land = Bell((age - 1.76) / 0.52);
                double cruiseEnv = Smooth01((age - 2.15) / 0.35) * fadeOut;
                double cruiseBob = Math.Sin((age - 2.15) * 4.6) * 3.4 * cruiseEnv;
                double hoverLift = -7.5 * summon * fadeOut;

                // Track Hakimi's real transformed boots & rotation center for pixel-accurate 360° flip!
                Point pivotPt, bootPt, ahogePt;
                Vector downDir;
                double liveAngleDeg;
                bool hasRig = TryHakimiRig(out pivotPt, out bootPt, out ahogePt, out downDir, out liveAngleDeg);
                if (!hasRig)
                {
                    pivotPt = new Point(p.X, p.Y + (hoverLift + 7.5 * crouch - 44.0 * jump + 8.5 * land + cruiseBob) * sc);
                    bootPt = new Point(p.X, feetY + (hoverLift + 7.5 * crouch - 44.0 * jump + 8.5 * land + cruiseBob) * sc);
                    downDir = new Vector(0, 1);
                    liveAngleDeg = 360.0 * flipEase;
                }

                // Slight stylish kickflip gap from her soles at mid-flip apex, snapping cleanly back on catch!
                double kickGap = (flipT > 0.0 && flipT < 1.0) ? Math.Sin(flipT * Math.PI) * 10.5 * sc : 0.0;
                double bx = bootPt.X + downDir.X * (3.5 * sc + kickGap);
                double by = bootPt.Y + downDir.Y * (3.5 * sc + kickGap);
                double groundY = feetY + 2.0 * sc;
                double boardScale = 1.16 * (0.48 + 0.52 * summon) * (0.88 + 0.12 * fadeOut) * sc;

                // Readable 3D board-flip roll (never collapses into a thin needle!)
                double rollFlip = (flipT > 0.0 && flipT < 1.0)
                    ? (0.58 + 0.42 * Math.Abs(Math.Cos(flipT * Math.PI * 2.0)))
                    : 1.0;
                double boardDeg = liveAngleDeg;
                double flameScale = (0.78 + 0.22 * Math.Sin(age * 34.0)) * (1.0 + 0.80 * jump + 0.40 * crouch);
                double arcCenterY = pivotPt.Y - 12.0 * sc;

                c.PushOpacity(env);

                if (isBackLayer)
                {
                    // 1. Soft ground anti-gravity shadow / repulsor glow pad
                    double padScale = Math.Max(0.45, 1.0 - jump * 0.46);
                    c.DrawEllipse(violetGlow, null, new Point(pivotPt.X, groundY + 4 * sc), 58 * padScale * sc, 14 * padScale * sc);
                    c.DrawEllipse(cyanGlow, null, new Point(pivotPt.X, groundY + 3 * sc), 42 * padScale * sc, 10 * padScale * sc);

                    // 2. Contracting charge ring during crouch load
                    if (age < 0.46)
                    {
                        double u = age / 0.46;
                        c.PushOpacity(Math.Sin(u * Math.PI) * 0.88);
                        c.DrawEllipse(null, cyanPen, new Point(p.X, groundY), (68 - 36 * u) * sc, (18 - 10 * u) * sc);
                        c.Pop();
                    }

                    // 3. Expanding concentric anti-gravity takeoff shockwave rings
                    double takeT = (age - 0.40) / 0.68;
                    if (takeT > 0.0 && takeT < 1.0)
                    {
                        c.PushOpacity(1.0 - takeT);
                        c.DrawEllipse(null, cyanPen, new Point(p.X, groundY), (22 + 66 * takeT) * sc, (6 + 18 * takeT) * sc);
                        c.DrawEllipse(null, rosePen, new Point(p.X, groundY), (15 + 50 * takeT) * sc, (4 + 13 * takeT) * sc);
                        c.Pop();
                    }

                    // 4. Sweeping 360-degree triple-color neon plasma loop OUTSIDE Hakimi's silhouette!
                    if (age >= 0.44 && age <= 2.05)
                    {
                        double trailFade = age < 1.68 ? 1.0 : 1.0 - Smooth01((age - 1.68) / 0.37);
                        double rx = 86.0 * sc, ry = 82.0 * sc;
                        double headRad = Math.Atan2(by - arcCenterY, bx - pivotPt.X);
                        const int segs = 20;
                        double arcSpan = Math.Min(Math.PI * 1.48, flipEase * 2.0 * Math.PI);
                        if (arcSpan > 0.08 && trailFade > 0.02)
                        {
                            for (int s = 0; s < segs; s++)
                            {
                                double f0 = (double)s / segs;
                                double f1 = (double)(s + 1) / segs;
                                double a0 = headRad - f0 * arcSpan;
                                double a1 = headRad - f1 * arcSpan;
                                double op = (1.0 - f0) * 0.88 * trailFade;
                                c.PushOpacity(op);
                                Point p0 = new Point(pivotPt.X + Math.Cos(a0) * rx, arcCenterY + Math.Sin(a0) * ry);
                                Point p1 = new Point(pivotPt.X + Math.Cos(a1) * rx, arcCenterY + Math.Sin(a1) * ry);
                                c.DrawLine(arcTrailGlow, p0, p1);
                                c.DrawLine(arcTrailCyan, p0, p1);
                                c.DrawLine(arcTrailRose,
                                    new Point(pivotPt.X + Math.Cos(a0) * (rx + 7 * sc), arcCenterY + Math.Sin(a0) * (ry + 6 * sc)),
                                    new Point(pivotPt.X + Math.Cos(a1) * (rx + 7 * sc), arcCenterY + Math.Sin(a1) * (ry + 6 * sc)));
                                c.DrawLine(arcTrailGold,
                                    new Point(pivotPt.X + Math.Cos(a0) * (rx - 6 * sc), arcCenterY + Math.Sin(a0) * (ry - 5 * sc)),
                                    new Point(pivotPt.X + Math.Cos(a1) * (rx - 6 * sc), arcCenterY + Math.Sin(a1) * (ry - 5 * sc)));
                                c.Pop();
                            }
                        }
                    }

                    // 5. Expanding wide double shockwave rings on clean touchdown!
                    double landT = (age - 1.74) / 0.72;
                    if (landT > 0.0 && landT < 1.0)
                    {
                        c.PushOpacity(1.0 - landT);
                        c.DrawEllipse(null, cyanPen, new Point(pivotPt.X, groundY), (24 + 70 * landT) * sc, (6 + 20 * landT) * sc);
                        c.DrawEllipse(null, amberPen, new Point(pivotPt.X, groundY), (16 + 52 * landT) * sc, (4 + 14 * landT) * sc);
                        c.Pop();
                    }

                    // 6. Full Cyber-Cat Anti-Gravity Hoverboard + welded thruster flame cleanly locked to her boots!
                    c.DrawEllipse(cyanGlow, null, new Point(bx, by), 48 * boardScale * 0.85, 18 * boardScale * 0.85);
                    if (xIdx < xforms.Length)
                    {
                        Matrix fm = Matrix.Identity;
                        fm.Scale(flameScale, 1.0);
                        fm.Translate(-43.0, 3.1);
                        fm.Scale(boardScale, boardScale * rollFlip);
                        if (boardDeg != 0) fm.Rotate(boardDeg);
                        fm.Translate(bx, by);
                        MatrixTransform ftf = xforms[xIdx++];
                        ftf.Matrix = fm;
                        c.PushTransform(ftf);
                        c.DrawDrawing(thrusterFlame);
                        c.Pop();
                    }
                    DrawGroup(c, cyberBoard, bx, by, boardScale, boardScale * rollFlip, boardDeg);
                }
                else
                {
                    // Front layer: dazzling portal summon flash, mid-air trailing stars & touchdown burst!
                    if (age < 0.34)
                    {
                        double f = Math.Sin((age / 0.34) * Math.PI);
                        c.PushOpacity(f * 0.88);
                        c.DrawEllipse(cyanGlow, null, new Point(bx, by), 52 * f * sc, 14 * f * sc);
                        DrawStar(c, bx - 32 * sc, by, 6.2 * f * sc, age * 140, roseCore);
                        DrawStar(c, bx + 32 * sc, by, 6.2 * f * sc, -age * 140, amberCore);
                        c.Pop();
                    }

                    // Sparkling heterochromia stars peeling off the outer aerial kickflip loop
                    if (age >= 0.45 && age <= 1.85)
                    {
                        double headRad = Math.Atan2(by - arcCenterY, bx - pivotPt.X);
                        for (int k = 0; k < 8; k++)
                        {
                            double u = ((age - 0.45) * 1.45 + k * 0.125) % 1.0;
                            double ang = headRad - u * 2.1;
                            double rad = (82.0 + (k % 3) * 10.0) * sc;
                            double sx = pivotPt.X + Math.Cos(ang) * rad;
                            double sy = arcCenterY + Math.Sin(ang) * rad * 0.94;
                            Brush col = (k % 3 == 0) ? roseCore : (k % 3 == 1 ? amberCore : cyanCore);
                            c.PushOpacity(Math.Sin(u * Math.PI) * 0.94);
                            DrawStar(c, sx, sy, (5.4 - u * 1.8) * sc, age * 150 + k * 45, col);
                            c.Pop();
                        }
                    }

                    // Celebratory wide radial heterochromia starburst on touchdown!
                    double landT = (age - 1.74) / 0.82;
                    if (landT > 0.0 && landT < 1.0)
                    {
                        double fade = 1.0 - landT;
                        c.PushOpacity(fade);
                        for (int k = 0; k < 10; k++)
                        {
                            double a = -Math.PI + k * (Math.PI / 9.0);
                            double dist = (38.0 + 54.0 * landT) * sc;
                            double sx = pivotPt.X + Math.Cos(a) * dist;
                            double sy = (groundY - 8.0 * sc) + Math.Sin(a) * dist * 0.72 - 14.0 * landT * (1.0 - landT) * sc;
                            Brush col = (k % 3 == 0) ? roseCore : (k % 3 == 1 ? amberCore : cyanCore);
                            DrawStar(c, sx, sy, (6.4 * fade) * sc, age * 160 + k * 36, col);
                        }
                        c.Pop();
                    }

                    // Victory hover ambient floating sparkles
                    if (cruiseEnv > 0.05)
                    {
                        for (int k = 0; k < 4; k++)
                        {
                            double ph = (age * 0.95 + k * 0.25) % 1.0;
                            double sx = pivotPt.X + (k % 2 == 0 ? -1 : 1) * (46 + k * 8) * sc;
                            double sy = by - ph * 40 * sc;
                            c.PushOpacity(Math.Sin(ph * Math.PI) * cruiseEnv * 0.88);
                            DrawStar(c, sx, sy, 4.8 * sc, age * 110 + k * 40, k % 2 == 0 ? amberCore : roseCore);
                            c.Pop();
                        }
                    }
                }

                c.Pop();
            }

            // =========================================================================
            // DELUXE SOLO 2: ANTI-GRAVITY 3-YARN-BALL CASCADE -> 3D ORBIT -> AHOGE BOOP!
            // True 3D front/back depth sorting around Hakimi using _soloBackOverlay & _soloOverlay!
            // =========================================================================
            private void RenderYarnJuggle(DrawingContext c, Point p, double topY, double feetY, double sc, double age, double dur)
            {
                double summon = Smooth01(age / 0.45);
                double fadeOut = Smooth01((dur - age) / 0.55);
                double env = summon * fadeOut;
                if (env <= 0.01) return;

                Point pivotPt, bootPt, ahogePt;
                Vector downDir;
                double liveAngleDeg;
                bool hasRig = TryHakimiRig(out pivotPt, out bootPt, out ahogePt, out downDir, out liveAngleDeg);
                if (!hasRig) ahogePt = new Point(p.X, topY + 5.0 * sc);

                double ringY = p.Y + 8.0 * sc;
                double orbitBlend = Smooth01((age - 2.15) / 0.42) * (1.0 - Smooth01((age - 3.32) / 0.28));
                double finaleBlend = Smooth01((age - 3.32) / 0.25);

                c.PushOpacity(env);

                // 1. Wide Split 3D Tilted Anti-Gravity Field Ring (wraps cleanly behind shoulders & across front!)
                double ringScale = (0.35 + 0.65 * summon) * (1.0 + 0.08 * orbitBlend) * sc;
                double ringTilt = -11.0 + 3.5 * Math.Sin(age * 2.2);
                double ringRad = ringTilt * (Math.PI / 180.0);
                double ringCos = Math.Cos(ringRad), ringSin = Math.Sin(ringRad);
                double ringAlpha = (0.68 + 0.30 * orbitBlend) * (1.0 - 0.62 * finaleBlend);
                if (ringAlpha > 0.02)
                {
                    c.PushOpacity(ringAlpha);
                    if (isBackLayer)
                    {
                        DrawTransformed(c, ringBackArc, null, ringHaloPen, p.X, ringY, ringScale, ringScale, ringTilt);
                        DrawTransformed(c, ringBackArc, null, ringOuterPen, p.X, ringY, ringScale, ringScale, ringTilt);
                        DrawTransformed(c, ringInnerBackArc, null, ringInnerPen, p.X, ringY, ringScale, ringScale, ringTilt);
                    }
                    else
                    {
                        DrawTransformed(c, ringFrontArc, null, ringHaloPen, p.X, ringY, ringScale, ringScale, ringTilt);
                        DrawTransformed(c, ringFrontArc, null, ringOuterPen, p.X, ringY, ringScale, ringScale, ringTilt);
                        DrawTransformed(c, ringInnerFrontArc, null, ringInnerPen, p.X, ringY, ringScale, ringScale, ringTilt);
                    }
                    // Tiny glowing orbital star-nodes gliding right along the tilted 3D ring!
                    for (int n = 0; n < 2; n++)
                    {
                        double na = age * 2.6 + n * Math.PI;
                        bool nodeBack = Math.Sin(na) < 0;
                        if (nodeBack != isBackLayer) continue;
                        double lx = Math.Cos(na) * 94.0 * ringScale;
                        double ly = Math.Sin(na) * 27.0 * ringScale;
                        double nx = p.X + lx * ringCos - ly * ringSin;
                        double ny = ringY + lx * ringSin + ly * ringCos;
                        DrawStar(c, nx, ny, 4.6 * sc, age * 120 + n * 60, n == 0 ? cyanCore : roseCore);
                    }
                    c.Pop();
                }

                // Subtle zero-G rising field sparkles in back layer during levitation spin
                if (isBackLayer && orbitBlend > 0.05)
                {
                    c.PushOpacity(orbitBlend * 0.72);
                    c.DrawEllipse(violetGlow, null, new Point(p.X, p.Y - 2 * sc), 78 * sc, 64 * sc);
                    for (int m = 0; m < 6; m++)
                    {
                        double ph = (age * 0.75 + m * 0.167) % 1.0;
                        double mx = p.X + Math.Sin(m * 1.7 + age) * 76 * sc;
                        double my = feetY - ph * 140 * sc;
                        DrawStar(c, mx, my, (3.8 * Math.Sin(ph * Math.PI)) * sc, age * 90 + m * 30, m % 2 == 0 ? cyanCore : violetCore);
                    }
                    c.Pop();
                }

                // 2. Compute each of the 3 plump wool yarn balls' 3D trajectory & draw on back or front layer!
                for (int k = 0; k < 3; k++)
                {
                    // Stage A/B: Clean 3-ball upright anti-gravity juggling shower (120° separated, zero overlap/face-block!)
                    double jugPhase = age * 3.15 + k * (Math.PI * 2.0 / 3.0);
                    double cJug = Math.Cos(jugPhase);
                    double sJug = Math.Sin(jugPhase);
                    double jx = p.X + cJug * 84.0 * sc;
                    double jy = (p.Y - 38.0 * sc) - sJug * 70.0 * sc;
                    double jDepth = 0.55; // Crisp in front/high during cascade juggling

                    // Stage C: Wide 3D Zero-G Orbital Halo riding right along the tilted Anti-Gravity Ring!
                    double orbPhase = age * 4.0 + k * (Math.PI * 2.0 / 3.0);
                    double olx = Math.Cos(orbPhase) * 96.0 * sc;
                    double oly = Math.Sin(orbPhase) * 29.0 * sc;
                    double ox = p.X + olx * ringCos - oly * ringSin;
                    double oy = ringY + olx * ringSin + oly * ringCos;
                    double oDepth = Math.Sin(orbPhase); // > 0 front, < 0 behind Hakimi!

                    // Blend Cascade <-> 3D Orbit
                    double bx = jx + (ox - jx) * orbitBlend;
                    double by = jy + (oy - jy) * orbitBlend;
                    double depth = jDepth + (oDepth - jDepth) * orbitBlend;
                    double ballAlpha = 1.0;
                    double squashX = 1.0, squashY = 1.0;
                    double olVx = -Math.Sin(orbPhase) * 96.0, olVy = Math.Cos(orbPhase) * 29.0;
                    double ovx = (olVx * ringCos - olVy * ringSin) / 96.0;
                    double ovy = (olVx * ringSin + olVy * ringCos) / 96.0;
                    double vx = (-sJug) * (1.0 - orbitBlend) + ovx * orbitBlend;
                    double vy = (-cJug * 0.85) * (1.0 - orbitBlend) + ovy * orbitBlend;

                    // Stage D: Cute Golden Ahoge-Boop Climax!
                    if (finaleBlend > 0.001)
                    {
                        if (k == 1)
                        {
                            // Golden-Amber yarn ball arcs down & playfully BOOPS right onto Hakimi's ahoge tip!
                            double toHead = Smooth01((age - 3.32) / 0.24);
                            double boopAge = age - 3.58;
                            double headX = ahogePt.X;
                            double headY = ahogePt.Y - 4.0 * sc;
                            double targetX = headX + (boopAge > 0 ? Math.Min(1.0, boopAge / 0.85) * 44.0 * sc : 0.0);
                            double targetY = headY;
                            if (boopAge > 0.0 && boopAge < 0.72)
                            {
                                double bU = boopAge / 0.72;
                                targetY = headY - Math.Sin(bU * Math.PI) * 38.0 * sc;
                            }
                            else if (boopAge >= 0.72)
                            {
                                double restU = Clamp01((boopAge - 0.72) / 0.65);
                                targetY = headY - Math.Sin(restU * Math.PI) * 14.0 * sc;
                            }
                            // Cute impact squash right on ahoge boop!
                            double impact = Bell((age - 3.56) / 0.16);
                            squashX = 1.0 + 0.28 * impact;
                            squashY = 1.0 - 0.26 * impact;

                            bx = bx + (targetX - bx) * toHead;
                            by = by + (targetY - by) * toHead;
                            vx = boopAge > 0 ? 1.0 : -0.4;
                            vy = boopAge > 0 ? -0.4 : 0.7;
                            depth = 1.0; // Always crisp in front on ahoge boop!
                        }
                        else
                        {
                            // Rose & Periwinkle yarn balls cleanly peel outward to her flanks & dissolve into stardust!
                            double disp = Smooth01((age - 3.35) / 0.58);
                            double side = (k == 0 ? -1.0 : 1.0);
                            double flankX = p.X + side * (86.0 + disp * 26.0) * sc;
                            double flankY = (p.Y - 38.0 - disp * 18.0) * sc;
                            bx = bx + (flankX - bx) * Smooth01((age - 3.32) / 0.28);
                            by = by + (flankY - by) * Smooth01((age - 3.32) / 0.28);
                            ballAlpha = 1.0 - disp;
                        }
                    }

                    // Lift smoothly from below during initial summon
                    by += (1.0 - summon) * 38.0 * sc;

                    // Depth routing: behind Hakimi -> _soloBackOverlay; in front -> _soloOverlay!
                    bool belongsToBack = depth < -0.05;
                    if (belongsToBack != isBackLayer || ballAlpha <= 0.02) continue;

                    double depthScale = (0.80 + 0.28 * Clamp01((depth + 1.0) * 0.5)) * (0.45 + 0.55 * summon) * sc;
                    double spinDeg = (age * (k == 1 ? -235.0 : 210.0) + k * 95.0) % 360.0;

                    c.PushOpacity(ballAlpha * (belongsToBack ? 0.84 : 1.0));

                    // Dynamic curling loose yarn tail with crisp comic ink casing so it pops on ANY wallpaper!
                    double vLen = Math.Sqrt(vx * vx + vy * vy);
                    double dirX = vLen > 0.05 ? -vx / vLen : (k == 0 ? -1.0 : 1.0);
                    double dirY = vLen > 0.05 ? -vy / vLen : 0.25;
                    double perpX = -dirY, perpY = dirX;
                    Point tPrev = new Point(bx + dirX * 9.0 * depthScale, by + dirY * 9.0 * depthScale);
                    for (int seg = 1; seg <= 7; seg++)
                    {
                        double u = seg / 7.0;
                        double wave = Math.Sin(age * 11.5 - u * 5.2 + k * 2.1) * (6.2 * u);
                        double tx = bx + (dirX * (9.0 + u * 27.0) + perpX * wave) * depthScale;
                        double ty = by + (dirY * (9.0 + u * 27.0) + perpY * wave) * depthScale;
                        Point tCur = new Point(tx, ty);
                        c.PushOpacity((1.0 - u * 0.70) * 0.94);
                        c.DrawLine(tailInk, tPrev, tCur);
                        c.DrawLine(yarnTailPens[k], tPrev, tCur);
                        c.DrawLine(yarnTailHighlights[k], tPrev, tCur);
                        c.Pop();
                        tPrev = tCur;
                    }

                    // Soft matching color aura + plump hand-wound illustrated wool yarn ball!
                    c.DrawEllipse(yarnAuras[k], null, new Point(bx, by), 22.0 * depthScale, 22.0 * depthScale);
                    DrawGroup(c, yarnBalls[k], bx, by, depthScale * squashX, depthScale * squashY, spinDeg);

                    // Crisp anti-gravity bounce ripple & twinkle when ball dips down to her paw-toss level!
                    if (orbitBlend < 0.28 && finaleBlend < 0.1 && sJug < -0.68 && !isBackLayer)
                    {
                        double pop = (-0.68 - sJug) / 0.32;
                        c.PushOpacity(pop * 0.85);
                        c.DrawEllipse(null, k == 0 ? rosePen : (k == 1 ? amberPen : cyanPen),
                            new Point(bx, by + 13 * sc), (10 + 10 * (1 - pop)) * sc, (3.5 + 3 * (1 - pop)) * sc);
                        DrawStar(c, bx, by + 13 * sc, 5.2 * pop * sc, age * 140, k == 0 ? roseCore : (k == 1 ? amberCore : cyanCore));
                        c.Pop();
                    }

                    c.Pop();
                }

                // 3. Cute comic starburst + impact rays right on top of Hakimi's ahoge when the golden yarn ball boops her!
                if (!isBackLayer)
                {
                    double boopBurst = (age - 3.54) / 0.68;
                    if (boopBurst > 0.0 && boopBurst < 1.0)
                    {
                        double fade = 1.0 - boopBurst;
                        double cx = ahogePt.X, cy = ahogePt.Y - 4.0 * sc;
                        c.PushOpacity(fade);
                        c.DrawEllipse(amberGlow, null, new Point(cx, cy), (34 * (0.4 + 0.6 * boopBurst)) * sc, (22 * (0.4 + 0.6 * boopBurst)) * sc);
                        // Crisp comic boop rays fanning above her ahoge!
                        for (int rIdx = 0; rIdx < 5; rIdx++)
                        {
                            double ra = -Math.PI * 0.88 + rIdx * (Math.PI * 0.76 / 4.0);
                            double r0 = (16.0 + 14.0 * boopBurst) * sc;
                            double r1 = (26.0 + 26.0 * boopBurst) * sc;
                            c.DrawLine(rIdx % 2 == 0 ? amberPen : rosePen,
                                new Point(cx + Math.Cos(ra) * r0, cy + Math.Sin(ra) * r0),
                                new Point(cx + Math.Cos(ra) * r1, cy + Math.Sin(ra) * r1));
                        }
                        for (int s = 0; s < 8; s++)
                        {
                            double a = -Math.PI * 0.96 + s * (Math.PI * 0.92 / 7.0);
                            double dist = (18.0 + 44.0 * boopBurst) * sc;
                            double sx = cx + Math.Cos(a) * dist;
                            double sy = cy + Math.Sin(a) * dist;
                            Brush col = (s % 3 == 0) ? amberCore : (s % 3 == 1 ? roseCore : cyanCore);
                            DrawStar(c, sx, sy, (5.8 * fade) * sc, age * 160 + s * 40, col);
                        }
                        c.Pop();
                    }
                }

                c.Pop();
            }

            private void RenderPocketNebula(DrawingContext c, Point p, double age, double dur)
            {
                double env = Ease(age / 0.65) * Ease((dur - age) / 0.70);
                if (env <= 0.01) return;
                double nx = p.X - 26.0;
                double ny = p.Y - 18.0 + Math.Sin(age * 2.6) * 4.0;

                c.PushOpacity(env);
                c.DrawEllipse(violetGlow, null, new Point(nx, ny), 32, 22);
                c.DrawEllipse(cyanGlow, null, new Point(nx + 4, ny - 2), 18, 13);

                c.DrawEllipse(null, violetPen, new Point(nx, ny), 22, 8.5);
                c.DrawEllipse(null, mintPen, new Point(nx, ny), 14, 5.5);

                Point s0 = new Point(nx + Math.Cos(age * 1.9) * 16, ny + Math.Sin(age * 1.9) * 7);
                Point s1 = new Point(nx + Math.Cos(age * 1.9 + 2.1) * 18, ny + Math.Sin(age * 1.9 + 2.1) * 8);
                Point s2 = new Point(nx + Math.Cos(age * 1.9 + 4.2) * 15, ny + Math.Sin(age * 1.9 + 4.2) * 6);
                c.DrawLine(mintPen, s0, s1);
                c.DrawLine(violetPen, s1, s2);
                DrawStar(c, nx, ny, 6.2 + 1.2 * Math.Sin(age * 5.0), age * 45, goldCore);
                DrawStar(c, s0.X, s0.Y, 3.8, age * 90, mintCore);
                DrawStar(c, s1.X, s1.Y, 3.6, -age * 80, violetCore);
                DrawStar(c, s2.X, s2.Y, 3.4, age * 70, goldCore);
                c.Pop();
            }

            private void RenderStaticSneeze(DrawingContext c, Point p, double age)
            {
                if (age >= 0.15 && age < 1.35)
                {
                    double build = Bell((age - 0.15) / 1.15);
                    double hx = p.X, hy = p.Y - 46;
                    c.PushOpacity(build);
                    c.DrawEllipse(violetGlow, null, new Point(hx, hy), 22, 16);
                    double j = Math.Sin(age * 46.0) * 4.0;
                    c.DrawLine(violetPen, new Point(hx - 18, hy + 2), new Point(hx - 10, hy - 6 + j));
                    c.DrawLine(violetPen, new Point(hx - 10, hy - 6 + j), new Point(hx - 3, hy - 1));
                    c.DrawLine(goldPen, new Point(hx + 18, hy + 2), new Point(hx + 10, hy - 7 - j));
                    c.DrawLine(goldPen, new Point(hx + 10, hy - 7 - j), new Point(hx + 4, hy - 2));
                    c.Pop();
                }
                double burstT = (age - 1.28) / 1.15;
                if (burstT > 0 && burstT < 1.0)
                {
                    double fade = 1.0 - burstT;
                    double ox = p.X - 8, oy = p.Y - 22;
                    c.PushOpacity(fade);
                    c.DrawEllipse(goldGlow, null, new Point(ox, oy), 26 * (0.4 + 0.6 * burstT), 20 * (0.4 + 0.6 * burstT));
                    for (int k = 0; k < 7; k++)
                    {
                        double a = -2.6 + k * 0.48;
                        double dist = 12.0 + 44.0 * burstT;
                        double sx = ox + Math.Cos(a) * dist;
                        double sy = oy + Math.Sin(a) * dist + 14.0 * burstT * burstT;
                        Brush b = (k % 3 == 0) ? mintCore : (k % 3 == 1 ? violetCore : goldCore);
                        DrawStar(c, sx, sy, 5.2 * fade, age * 140 + k * 40, b);
                    }
                    c.Pop();
                }
            }

            private void RenderBobaShake(DrawingContext c, Point p, double age, double dur)
            {
                double env = Ease(age / 0.35) * Ease((dur - age) / 0.50);
                if (env <= 0.01) return;
                double shakeWindow = Bell((age - 0.35) / 2.40);
                double shake = Math.Sin(age * 22.0) * shakeWindow;
                double cx = p.X - 24.0 + 5.5 * shake;
                double cy = p.Y - 8.0 - 4.0 * Math.Abs(shake);
                double deg = 14.0 * shake;

                c.PushOpacity(env);
                c.DrawEllipse(goldGlow, null, new Point(cx, cy), 22, 22);
                c.DrawLine(strawPen, new Point(cx + 2, cy - 19), new Point(cx, cy - 8));
                DrawTransformed(c, cupGeo, teaBody, teaOutline, cx, cy, 1.15, 1.15, deg);
                c.DrawEllipse(teaTop, teaOutline, new Point(cx, cy - 10), 9.5, 3.0);
                c.DrawEllipse(bobaPearl, null, new Point(cx - 3.5, cy + 7.5), 2.1, 2.1);
                c.DrawEllipse(bobaPearl, null, new Point(cx + 0.5, cy + 8.0), 2.1, 2.1);
                c.DrawEllipse(bobaPearl, null, new Point(cx + 4.0, cy + 7.0), 2.0, 2.0);
                if (shakeWindow > 0.1)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double ph = (age * 2.2 + k * 0.33) % 1.0;
                        double sx = cx + (k - 1) * 11.0;
                        double sy = cy - 18.0 - ph * 18.0;
                        DrawStar(c, sx, sy, 4.2 * (1.0 - ph), age * 90 + k * 45, goldCore);
                    }
                }
                c.Pop();
            }

            private void RenderGoldenFan(DrawingContext c, Point p, double age, double dur)
            {
                double env = Ease(age / 0.50) * Ease((dur - age) / 0.60);
                if (env <= 0.01) return;
                double fx = p.X - 22.0;
                double fy = p.Y + 4.0;
                double waveDeg = -18.0 + 26.0 * Math.Sin(age * 4.2);

                c.PushOpacity(env);
                c.DrawEllipse(goldGlow, null, new Point(fx, fy - 12), 26, 22);
                DrawTransformed(c, fanGeo, fanFill, fanRib, fx, fy, 1.15, 1.15, waveDeg);
                for (int k = 0; k < 4; k++)
                {
                    double ph = (age * 0.95 + k * 0.25) % 1.0;
                    double sx = fx - 12.0 - ph * 26.0;
                    double sy = fy - 18.0 - ph * 16.0 + Math.Sin(ph * 6.0 + k) * 4.0;
                    DrawStar(c, sx, sy, 4.4 * (1.0 - ph * 0.7), age * 80 + k * 40, goldCore);
                }
                c.Pop();
            }
        }
    }
}
