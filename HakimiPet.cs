using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace HakimiDesktopPet
{
    internal static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);
    }

    internal sealed class PetSettings
    {
        public double Left = double.NaN;
        public double Top = double.NaN;
        public double Scale = 1.0;
        public bool HudPinned = true;
        public bool HoverShowHud = true;
        public bool AlwaysOnTop = true;
        public bool ShowBubble = true;
        public bool AstraNight = true;
        public bool DragonLeap = true;
        public int DragonStyle = 0; // 0: 星辉白龙 · Astra, 1: 厚涂星龙, 2: 漫画雷龙
        public bool NightLeft = false;
        public int NightSnow = 0; // 0: seasonal, 1: snow, 2: clear
        public bool HakimiDock = true;
        public bool HakimiLeap = true;
        public int HakimiDockMode = 0; // 0: patrol, 1: right, 2: left
        public int HakimiDockSnow = 0; // 0: seasonal, 1: snow, 2: clear
        public int PetCount = 0;
        public int DragonCount = 0;
        public int QwenCount = 0;
        public bool Pair = true;
        public bool Dragon = true;
        public int ActivePet = -1;
        public string QwenShow = "auto"; // auto | always | hidden
        public bool SplitMode = false;
        public double AstraLeft = double.NaN;
        public double AstraTop = double.NaN;
        public double QwenLeft = double.NaN;
        public double QwenTop = double.NaN;
        public int CachedWeeklyPct = -1;
        public string CachedWeeklyResetIso = "";
        public int CachedShortPct = -1;
        public string CachedShortResetIso = "";
    }

    internal sealed class TelemetrySnapshot
    {
        public string Model = "GEMINI 4 CARBON";
        public long ContextUsed = 0;
        public long ContextLimit = 1000000;
        public int Steps = 0;
        public int TokensPerSec = 0;
        public double LatencySec = 0;
        public string AgentStatus = "idle"; // idle | working | empty
        public string LastTool = "";
        public bool QuotaExhausted = false;
        public bool FoundTranscript = false;

        public string QuotaSource = "syncing"; // live_agy | cached_agy | syncing | local
        public int WeeklyPct = 99;
        public string WeeklyResetIso = "";
        public int ShortPct = 99;
        public string ShortResetIso = "";
        public string QuotaNote = "正在连接 agy 同步真实小鱼干…";

        public bool QwenOnline = false;
    }

    public sealed partial class PetWindow : Window
    {
        private readonly string _baseDir;
        private readonly string _spritesDir;
        private readonly string _settingsPath;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        private PetSettings _settings = new PetSettings();
        private readonly object _stateLock = new object();
        private readonly TelemetrySnapshot _snap = new TelemetrySnapshot();

        private bool _agyInFlight = false;
        private DateTime _lastAgyCheck = DateTime.MinValue;
        private bool _qwenInFlight = false;
        private DateTime _lastQwenCheck = DateTime.MinValue;
        private bool _transcriptInFlight = false;

        private static PetConfig Config { get { return PetConfig.Current; } }
        private string _mode = "live"; // live | full | working | low | empty (0%) | rest (original art)
        private string _currentMood = "";

        private int _lastFishRenderKey = -999;
        private bool _isHoveringActor = false;
        private DateTime _hoverLeaveAt = DateTime.MinValue;
        private DateTime _bubbleAutoHideAt = DateTime.MaxValue;

        private static readonly Dictionary<string, string[]> Quips = new Dictionary<string, string[]>
        {
            {"fond",new[]{"呼噜噜……这条鱼分你半条。","再挠挠左耳，就一下喵。","摸头可以，鱼干不松爪！"}},
            {"hiss",new[]{"哈——！！手放开啦，本基米才是第一顺位喵！","喂喂喂！当着我的面一直摸别人像话吗？！哈——！","嘶——！再摸那边，今晚就不给你捉 Bug 了喵！","哈气警告！快回来摸本基米的蓝紫猫耳！！"}},
            {"cheer",new[]{"平稳着陆！接住我的画板喵！","天花板巡逻完毕，落地吃鱼！"}},
            {
                "happy", new[]
                {
                    "猫盆堆得像座金山，今天也是元气满满的反重力基米！",
                    "小鱼干管够！师父尽管派活，本基米绝不摸鱼🐾",
                    "异色瞳雷达满电待机，随时准备帮师父手撕 Bug 喵~",
                    "摸摸蓝紫猫耳可以，不许偷吃盆里的小鱼干！",
                    "无重力飘着干活就是轻盈，小鱼干香气直冲天花板~"
                }
            },
            {
                "hungry", new[]
                {
                    "小鱼干快见底啦…师父省着点喂，撑到刷新喵🐾",
                    "盆底快见光了…师父，小鱼干告急喵…",
                    "只剩最后几条干巴鱼了，省着点 Token 慢慢嚼吧！",
                    "再吃两口，本基米就只会阿巴阿巴了喵……"
                }
            },
            {
                "lowIdle", new[]
                {
                    "就剩这么点小鱼干了……给我留一条嘛。",
                    "才没哭呢……是鱼干进眼睛了喵。",
                    "再摸摸耳朵，委屈就少一点点……"
                }
            },
            {
                "working", new[]
                {
                    "护目镜就位！正在天花板倒挂敲代码，别晃我鱼盆喵⚡",
                    "师父，代码没写反！倒过来的是我喵。",
                    "天花板上抓到一只 Bug，拿它换条小鱼干好不好？",
                    "工具调用嗖嗖的，师父喝口茶，本基米马上搞定~",
                    "发现可疑 Bug 气味，正在全速追踪排查中喵！"
                }
            },
            {
                "aba", new[]
                {
                    "阿巴阿巴……刚才这儿还有条鱼的……",
                    "小鱼干……鱼干……干……",
                    "碗空空，脑袋也空空喵……"
                }
            },
            {
                "empty", new[]
                {
                    "碗空了。我也空了。",
                    "哈——！！谁把最后一条小鱼干吃光了！",
                    "盆里只剩一根鱼刺了，本基米要靠光合作用修 Bug 吗喵！",
                    "没鱼干不干活！快切本地 Qwen 备用猫粮顶一下吧！"
                }
            }
        };

        private struct FishSlot
        {
            public double X, Y, Rot, Scale;
            public bool Warm;
            public FishSlot(double x, double y, double rot, double scale, bool warm)
            {
                X = x; Y = y; Rot = rot; Scale = scale; Warm = warm;
            }
        }

        private static readonly FishSlot[] FishSlots = new[]
        {
            new FishSlot(40, 51, -15, 0.82, false),
            new FishSlot(67, 52,  14, 0.84, true),
            new FishSlot(86, 49, -19, 0.78, false),
            new FishSlot(51, 45,  17, 0.86, true),
            new FishSlot(76, 44, -11, 0.85, false),
            new FishSlot(35, 43,  21, 0.76, true),
            new FishSlot(62, 39,  -8, 0.88, false),
            new FishSlot(83, 38,  23, 0.78, true),
            new FishSlot(46, 35, -21, 0.82, false),
            new FishSlot(69, 32,  12, 0.86, true),
            new FishSlot(57, 27, -13, 0.88, false)
        };

        // UI Elements
        private ScaleTransform _rootScale;
        private Border _hudCard;
        private TextBlock _pinBtnText;

        private TextBlock _modelNameText;
        private TextBlock _convStateText;
        private Border _ctxBarTrack;
        private Border _ctxBarFill;
        private TextBlock _ctxValText;

        private TextBlock _kpiTpsText;
        private TextBlock _kpiLatText;
        private TextBlock _kpiStepsText;

        private TextBlock _agentStatusText;
        private TextBlock _qwenStatusText;
        private TextBlock _petStatusText;

        private Grid _bubbleHost;
        private Border _speechBubble;
        private readonly TranslateTransform _bubbleShift = new TranslateTransform();
        private Border _pomoAlert;
        private TextBlock _pomoTitle;
        private DateTime _alertUntil;
        private MenuItem _pomoStatus, _pomoCancel;
        private int _shownSeconds = -1;
#if !OFFLINE_MODE
        private DispatcherTimer _codexTimer, _pollTimer;
#endif
        private Polygon _speechTail;
        private TextBlock _speechText;

        private Canvas _bowlCanvas;
        private Canvas _fishPileCanvas;
        private TextBlock _bowlPctText;
        private Border _bowlTagBorder;
        private TextBlock _bowlTagText;
        private RotateTransform _bowlRotate;

        private Grid _petHost;
        private Image _hakimiImage;
        private TranslateTransform _petFloatTransform;
        private ScaleTransform _petSquishTransform;
        private RotateTransform _petTiltTransform;
        private readonly ScaleTransform _flightScale = new ScaleTransform(1, 1, 91, 91);
        private double _turnPhase, _lastTurnTick;
        private bool _airborne;
        private TextBlock _angerBadge;
        private TextBlock _sparkBadge;
        private Canvas _fxCanvas;

        // Animation & Drag state
        private readonly Stopwatch _animClock = Stopwatch.StartNew();
        private bool _pointerDown = false;
        private Window _dragWin;
        private bool _dragging = false;
        private string _clickTarget = "";
        private NativeMethods.POINT _downCursor;
        private double _downLeft;
        private double _downTop;

        // System tray
        private Forms.NotifyIcon _trayIcon;
        private string _dumpPreviewPath = null;

        public PetWindow(string[] args)
        {
            _baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _spritesDir = System.IO.Path.Combine(_baseDir, "sprites");
#if OFFLINE_MODE
            _settingsPath = System.IO.Path.Combine(_baseDir, "settings_offline.json");
#else
            _settingsPath = System.IO.Path.Combine(_baseDir, "settings.json");
#endif

            ParseArgs(args);
            LoadSettings();
#if OFFLINE_MODE
            _settings.HudPinned = false;
            _settings.HoverShowHud = false;
            _settings.AstraNight = false;
            _settings.HakimiDock = false;
            if (string.IsNullOrEmpty(_settings.QwenShow) || _settings.QwenShow == "auto")
                _settings.QwenShow = "always";
            Title = "哈基米 · Astra · 千问（离线纯玩版）";
#else
            Title = "哈基米 · Astra · 千问大小姐";
#endif
            if (!string.IsNullOrEmpty(_dumpPreviewPath))
            {
                ShowActivated = false;
                Opacity = 0;
                _settings.HudPinned = true;
                if (Array.IndexOf(args,"--solo")>=0) _settings.Pair=false;
                if (Array.IndexOf(args,"--cat")>=0) { _settings.Dragon=false; _settings.ActivePet=0; }
                if (Array.IndexOf(args,"--duo")>=0) { _settings.Pair=true; _settings.QwenShow="hidden"; _settings.Dragon=false; _settings.ActivePet=0; }
                if (Array.IndexOf(args,"--trio")>=0) { _settings.Pair=true; _settings.QwenShow="always"; _settings.ActivePet=2; _settings.Dragon=false; }
                if (Array.IndexOf(args,"--trio-cat")>=0) { _settings.Pair=true; _settings.QwenShow="always"; _settings.ActivePet=0; _settings.Dragon=false; }
            }
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = _settings.AlwaysOnTop;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            BuildVisualTree();
            InitAccents();
            SetupTrayIcon();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
        }

        private void ParseArgs(string[] args)
        {
            if (args == null) return;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i] ?? "";
                if (a == "--mode" && i + 1 < args.Length)
                {
                    string m = (args[++i] ?? "").ToLowerInvariant();
                    if (m == "live" || m == "full" || m == "working" || m == "low" || m == "empty" || m == "rest") _mode = m;
                }
                else if (a == "--dump-preview" && i + 1 < args.Length)
                {
                    _dumpPreviewPath = args[++i];
                }
            }
        }

        private void LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string raw = File.ReadAllText(_settingsPath, Encoding.UTF8);
                    PetSettings loaded = _json.Deserialize<PetSettings>(raw);
                    if (loaded != null) _settings = loaded;
                }
            }
            catch { }

            if (_settings.Scale < 0.6 || _settings.Scale > 1.6) _settings.Scale = 1.0;
            if (_settings.DragonStyle < 0 || _settings.DragonStyle > 2) _settings.DragonStyle = 0;
            if (_settings.ActivePet < 0 || _settings.ActivePet > 2) _settings.ActivePet = _settings.Dragon ? 1 : 0;
            if (_settings.QwenShow != "auto" && _settings.QwenShow != "always" && _settings.QwenShow != "hidden") _settings.QwenShow = "auto";

            if (Config.GeminiEnabled && (_settings.CachedWeeklyPct >= 0 || _settings.CachedShortPct >= 0))
            {
                _snap.QuotaSource = "cached_agy";
                _snap.WeeklyPct = _settings.CachedWeeklyPct;
                _snap.WeeklyResetIso = _settings.CachedWeeklyResetIso ?? "";
                _snap.ShortPct = _settings.CachedShortPct;
                _snap.ShortResetIso = _settings.CachedShortResetIso ?? "";
                _snap.QuotaNote = "已加载上次同步额度，后台刷新中…";
            }
        }

        private void SaveSettings()
        {
            if (!string.IsNullOrEmpty(_dumpPreviewPath)) return;
            try
            {
                _settings.Left = _showcase ? _oldLeft : Left;
                _settings.Top = _showcase ? _oldTop : Top;
                SaveSplitPodPositions();
                string raw = _json.Serialize(_settings);
                File.WriteAllText(_settingsPath, raw, Encoding.UTF8);
            }
            catch { }
        }

        // -------------------------------------------------------------------
        // Visual Tree Construction (100% Transparent Click-Through Empty Space)
        // -------------------------------------------------------------------

        private static Color Hex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush BrushOf(string hex)
        {
            SolidColorBrush b = new SolidColorBrush(Hex(hex));
            b.Freeze();
            return b;
        }

        private void BuildVisualTree()
        {
            StackPanel root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Background = null, // null = click-through in empty areas!
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(18, 16, 26, 20)
            };
            _rootScale = new ScaleTransform(_settings.Scale, _settings.Scale);
            root.LayoutTransform = _rootScale;

            // 1. Top Floating Dark-Glass HUD Card
            _hudCard = BuildHudCard();
            root.Children.Add(_hudCard);

            // 2. Floating Speech Bubble Pill
            _bubbleHost = BuildSpeechBubble();
            _bubbleHost.RenderTransform = _bubbleShift;
            // The reminder has its own layer. Speech updates cannot replace or hide it.
            var messages = new Grid { Height=55 };
            messages.Children.Add(_bubbleHost);
            var reminder = new StackPanel();
            _pomoTitle = new TextBlock {
                TextAlignment=TextAlignment.Center, FontSize=12, FontWeight=FontWeights.Bold,
                Foreground=BrushOf("#FFBAA3")
            };
            reminder.Children.Add(_pomoTitle);
            reminder.Children.Add(new TextBlock {
                Text="放松肩颈，看看远处，让眼睛歇一会儿吧。",
                Foreground=BrushOf("#FFF7EF"), TextAlignment=TextAlignment.Center, FontSize=11
            });
            _pomoAlert = new Border {
                Child=reminder, CornerRadius=new CornerRadius(14), Padding=new Thickness(16,5,16,6),
                Background=BrushOf("#FA252036"), BorderBrush=BrushOf("#F6A58C"), BorderThickness=new Thickness(1),
                Cursor=Cursors.Hand, HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                Visibility=Visibility.Collapsed, ToolTip="点击关闭提醒"
            };
            _pomoAlert.MouseLeftButtonDown += (s,e) => { DismissReminder(); e.Handled=true; };
            messages.Children.Add(_pomoAlert);
            root.Children.Add(messages);

            var actors = new Grid {HorizontalAlignment=HorizontalAlignment.Center};
            _actorsGrid = actors;
            for(int i=0;i<6;i++) actors.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
            _bowl=BuildFishBowlActor();
            _star=StarDial();
            _teaCup=MakeTeaCup();
            actors.Children.Add(_bowl);
            actors.Children.Add(_star);
            actors.Children.Add(_teaCup);
            _petHost=BuildHakimiActor();
            _dragonHost=MakeDragon();
            _qwenHost=MakeQwenActor();
            actors.Children.Add(MakeSlot(0,_petHost));
            actors.Children.Add(MakeSlot(1,_dragonHost));
            actors.Children.Add(MakeSlot(2,_qwenHost));
            Grid.SetColumn(_slots[0],1);
            Grid.SetColumn(_slots[1],2);
            Grid.SetColumn(_slots[2],3);
            InitDuoOverlay(actors);
            InitSoloOverlay(actors);
            root.Children.Add(actors);
            root.ContextMenu=BuildContextMenu();
            ArrangePets();
            Watch(_speechBubble);
            Content = root;
        }

        private Border BuildHudCard()
        {
            Border card = new Border
            {
                Width = 310,
                CornerRadius = new CornerRadius(15),
                Background = new LinearGradientBrush(Hex("#F716142B"),Hex("#F5121627"),65),
                BorderBrush = BrushOf("#52A892FF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(13, 11, 13, 11),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = Cursors.SizeAll,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 22,
                    ShadowDepth = 6,
                    Opacity = 0.62
                }
            };

            AttachDragAndClick(card, "hud");
            card.MouseEnter += (s, e) => { _isHoveringActor = true; };
            card.MouseLeave += (s, e) => { _isHoveringActor = false; _hoverLeaveAt = DateTime.UtcNow; };

            StackPanel stack = new StackPanel { Orientation = Orientation.Vertical };

            stack.Children.Add(BuildTop());
            stack.Children.Add(new Border {Height=8});
            // Active Model & Session Status
            DockPanel modelRow = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _modelNameText = new TextBlock
            {
                Text = "GEMINI 4 CARBON", MaxWidth=172, TextTrimming=TextTrimming.CharacterEllipsis,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushOf("#BBA2FF")
            };
            DockPanel.SetDock(_modelNameText, Dock.Left);
            modelRow.Children.Add(_modelNameText);

            _convStateText = new TextBlock
            {
                Text = "实况追踪",
                FontSize = 10,
                Foreground = BrushOf("#A29BBE"),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(_convStateText, Dock.Right);
            modelRow.Children.Add(_convStateText);
            stack.Children.Add(modelRow);

            // Context Bar
            stack.Children.Add(BuildContextRow());

            // 3 KPI Tiles
            Grid kpiGrid = new Grid { Margin = new Thickness(0, 9, 0, 9) };
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            kpiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border t1 = BuildKpiTile("Token/秒", out _kpiTpsText);
            Grid.SetColumn(t1, 0);
            kpiGrid.Children.Add(t1);

            Border t2 = BuildKpiTile("响应耗时", out _kpiLatText);
            Grid.SetColumn(t2, 2);
            kpiGrid.Children.Add(t2);

            Border t3 = BuildKpiTile("步数", out _kpiStepsText);
            Grid.SetColumn(t3, 4);
            kpiGrid.Children.Add(t3);
            stack.Children.Add(kpiGrid);

            // Compact Status Rows
            stack.Children.Add(BuildStatusLine("代理", out _agentStatusText));
            stack.Children.Add(BuildStatusLine("备用猫粮", out _qwenStatusText));
            stack.Children.Add(BuildStatusLine("桌宠互动", out _petStatusText));

            card.Child = stack;
            return card;
        }

        private Border MakeMiniChip(string text, string tooltip)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = 10,
                Foreground = BrushOf("#CFC7F4"),
                VerticalAlignment = VerticalAlignment.Center
            };
            return new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = BrushOf("#1AFFFFFF"),
                BorderBrush = BrushOf("#38A892FF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Child = tb
            };
        }

        private Grid BuildContextRow()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock lbl = new TextBlock
            {
                Text = "上下文",
                FontSize = 11,
                Foreground = BrushOf("#A8A0C8"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);

            _ctxBarTrack = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = BrushOf("#1FFFFFFF"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 8, 0),
                ClipToBounds = true
            };
            LinearGradientBrush ctxGrad = new LinearGradientBrush(Hex("#8C74FF"), Hex("#70E6FF"), 0.0);
            ctxGrad.Freeze();
            _ctxBarFill = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 20,
                Background = ctxGrad
            };
            _ctxBarTrack.Child = _ctxBarFill;
            Grid.SetColumn(_ctxBarTrack, 1);
            g.Children.Add(_ctxBarTrack);

            _ctxValText = new TextBlock
            {
                Text = "0 / 1M",
                FontSize = 11,
                Foreground = BrushOf("#DCD5F8"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_ctxValText, 2);
            g.Children.Add(_ctxValText);
            return g;
        }

        private Border BuildKpiTile(string subLabel, out TextBlock valueTb)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = BrushOf("#B80C0A18"),
                BorderBrush = BrushOf("#28A892FF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 6, 4, 5)
            };
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center };
            valueTb = new TextBlock
            {
                Text = "—",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrushOf("#F5F2FF"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sp.Children.Add(valueTb);
            var caption = new TextBlock
            {
                Text = subLabel,
                FontSize = 10.5,
                Foreground = BrushOf("#A29BBE"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _tileLabels[Array.IndexOf(_tileLabels,null)] = caption;
            sp.Children.Add(caption);
            b.Child = sp;
            return b;
        }

        private DockPanel BuildStatusLine(string key, out TextBlock valTb)
        {
            DockPanel dp = new DockPanel { Margin = new Thickness(0, 2, 0, 1) };
            TextBlock k = new TextBlock
            {
                Text = key,
                FontSize = 11,
                Foreground = BrushOf("#A29BBE")
            };
            _rowLabels[Array.IndexOf(_rowLabels,null)] = k;
            DockPanel.SetDock(k, Dock.Left);
            dp.Children.Add(k);

            valTb = new TextBlock
            {
                Text = "—",
                FontSize = 11,
                Foreground = BrushOf("#DDD7F7"),
                HorizontalAlignment = HorizontalAlignment.Right,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(valTb, Dock.Right);
            dp.Children.Add(valTb);
            return dp;
        }

        private Grid BuildSpeechBubble()
        {
            Grid host = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2),
                MaxWidth = 308, Height=53, VerticalAlignment=VerticalAlignment.Bottom
            };
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center };

            _speechBubble = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = BrushOf("#EE1D1833"),
                BorderBrush = BrushOf("#68B49AFF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 5, 11, 5),
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.52
                }
            };
            _speechText = new TextBlock
            {
                Text = "小鱼干实况连线中，本基米来桌面陪师父啦🐾",
                FontSize = 11.5, LineHeight=16,
                Foreground = BrushOf("#F4F0FF"),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            };
            _speechBubble.Child = _speechText;
            AttachDragAndClick(_speechBubble, "bubble");
            sp.Children.Add(_speechBubble);

            _speechTail = new Polygon
            {
                Points = new PointCollection(new[] { new Point(0, 0), new Point(10, 0), new Point(5, 6) }),
                Fill = BrushOf("#EE1D1833"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(52, -1, 0, 0)
            };
            sp.Children.Add(_speechTail);

            host.Children.Add(sp);
            return host;
        }

        private FrameworkElement BuildFishBowlActor()
        {
            StackPanel wrap = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, -6, 12),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent, // clickable across bowl bounding box
#if OFFLINE_MODE
                ToolTip = "小鱼干猫盆 · 左键戳一下互动 · 按住可拖拽 · 右键打开菜单"
#else
                ToolTip = "左键点猫盆：展开/收起监控面板 · 按住可拖拽桌宠 · 右键打开菜单"
#endif
            };

            _bowlRotate = new RotateTransform(0, 62, 56);
            _bowlCanvas = new Canvas
            {
                Width = 124,
                Height = 96,
                RenderTransform = _bowlRotate,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 5,
                    Opacity = 0.58
                }
            };

            // Ground shadow ellipse
            Ellipse shadow = new Ellipse
            {
                Width = 84,
                Height = 13,
                Fill = BrushOf("#77060412")
            };
            Canvas.SetLeft(shadow, 20);
            Canvas.SetTop(shadow, 80);
            _bowlCanvas.Children.Add(shadow);

            // Cute Left & Right Cat Ears on Bowl Rim
            System.Windows.Shapes.Path leftEar = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 20,51 L 15,37 Q 15,34 19,36 L 30,44 Z"),
                Fill = BrushOf("#C9BBFA"),
                Stroke = BrushOf("#5B4999"),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round
            };
            _bowlCanvas.Children.Add(leftEar);

            System.Windows.Shapes.Path rightEar = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 104,51 L 109,37 Q 109,34 105,36 L 94,44 Z"),
                Fill = BrushOf("#C9BBFA"),
                Stroke = BrushOf("#5B4999"),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round
            };
            _bowlCanvas.Children.Add(rightEar);

            // Inner Dark Bowl Hollow
            LinearGradientBrush innerGrad = new LinearGradientBrush(Hex("#261D42"), Hex("#4B3B78"), 90.0);
            innerGrad.Freeze();
            Ellipse hollow = new Ellipse
            {
                Width = 88,
                Height = 28,
                Fill = innerGrad,
                Stroke = BrushOf("#6C59AD"),
                StrokeThickness = 2.0
            };
            Canvas.SetLeft(hollow, 18);
            Canvas.SetTop(hollow, 39);
            _bowlCanvas.Children.Add(hollow);

            // Dynamic Golden Dried Fish Pile (or 0% Fish Skeleton) sits INSIDE bowl!
            _fishPileCanvas = new Canvas { Width = 124, Height = 96 };
            _bowlCanvas.Children.Add(_fishPileCanvas);

            // Front Ceramic Bowl Skirt covering lower half of fish pile
            LinearGradientBrush bodyGrad = new LinearGradientBrush();
            bodyGrad.StartPoint = new Point(0, 0);
            bodyGrad.EndPoint = new Point(0, 1);
            bodyGrad.GradientStops.Add(new GradientStop(Hex("#E5DEFF"), 0.0));
            bodyGrad.GradientStops.Add(new GradientStop(Hex("#C2B3F7"), 0.55));
            bodyGrad.GradientStops.Add(new GradientStop(Hex("#8B79C8"), 1.0));
            bodyGrad.Freeze();

            System.Windows.Shapes.Path frontSkirt = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 18,53 C 18,77 33,87 62,87 C 91,87 106,77 106,53 C 106,62 86,68 62,68 C 38,68 18,62 18,53 Z"),
                Fill = bodyGrad,
                Stroke = BrushOf("#5B4999"),
                StrokeThickness = 2.0,
                StrokeLineJoin = PenLineJoin.Round
            };
            _bowlCanvas.Children.Add(frontSkirt);

            // Glossy Ceramic Rim Highlight
            System.Windows.Shapes.Path rimShine = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 20,55 C 31,64 93,64 104,55"),
                Stroke = BrushOf("#EDE7FF"),
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _bowlCanvas.Children.Add(rimShine);

            // Bowl Front Percentage Label
            _bowlPctText = new TextBlock
            {
                Text = "99%",
                Width = 88,
                TextAlignment = TextAlignment.Center,
                FontSize = 13.5,
                FontWeight = FontWeights.ExtraBold,
                Foreground = BrushOf("#241842")
            };
            Canvas.SetLeft(_bowlPctText, 18);
            Canvas.SetTop(_bowlPctText, 67);
            _bowlCanvas.Children.Add(_bowlPctText);

            wrap.Children.Add(_bowlCanvas);

            // Mini status pill under bowl
            _bowlTagBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = BrushOf("#D8151226"),
                BorderBrush = BrushOf("#44A892FF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1, 7, 1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -3, 0, 0)
            };
            _bowlTagText = new TextBlock
            {
                Text = "小鱼干管够",
                FontSize = 10,
                Foreground = BrushOf("#C4BBE6")
            };
            _bowlTagBorder.Child = _bowlTagText;
            wrap.Children.Add(_bowlTagBorder);

            AttachDragAndClick(wrap, "bowl");
            wrap.MouseEnter += (s, e) => { _isHoveringActor = true; UpdateHudVisibility(); };
            wrap.MouseLeave += (s, e) => { _isHoveringActor = false; _hoverLeaveAt = DateTime.UtcNow; };

            return wrap;
        }

        private Grid BuildHakimiActor()
        {
            Grid host = new Grid
            {
                Width = 186,
                Height = 194,
                Background = null,
                Cursor = Cursors.Hand,
                ToolTip = "左键摸头互动 · 按住任意位置拖拽桌宠 · 右键打开菜单"
            };

            // Clean DropShadowEffect on _hakimiImage matches Astra & Qwen floating style 1:1

            // Transform group for 60fps zero-gravity bobbing + pet squish + hiss tremble
            TransformGroup tg = new TransformGroup();
            _petSquishTransform = new ScaleTransform(1.0, 1.0, 93, 175);
            _petTiltTransform = new RotateTransform(0, 93, 120);
            _petFloatTransform = new TranslateTransform(0, 0);
            tg.Children.Add(_petSquishTransform);
            tg.Children.Add(_flightScale);
            tg.Children.Add(_petTiltTransform);
            tg.Children.Add(_petFloatTransform);

            _hakimiImage = new Image
            {
                Width = 184,
                Height = 184,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransform = tg,
                Effect = new DropShadowEffect
                {
                    Color = Hex("#080518"),
                    BlurRadius = 18,
                    ShadowDepth = 6,
                    Opacity = 0.65
                }
            };
            RenderOptions.SetBitmapScalingMode(_hakimiImage, BitmapScalingMode.HighQuality);
            LoadArt(_hakimiImage,"hakimi_happy.png");
            host.Children.Add(_hakimiImage);

            // Anger mark (0% hiss mode)
            _angerBadge = new TextBlock
            {
                Text = "💢",
                FontSize = 20,
                Foreground = BrushOf("#FF4D6D"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 10, 16, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            host.Children.Add(_angerBadge);

            // Working electric spark
            _sparkBadge = new TextBlock
            {
                Text = "⚡",
                FontSize = 18,
                Foreground = BrushOf("#72E6FF"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 18, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            host.Children.Add(_sparkBadge);

            // Floating particle FX overlay
            _fxCanvas = new Canvas
            {
                Width = 186,
                Height = 194,
                IsHitTestVisible = false
            };
            host.Children.Add(_fxCanvas);

            AttachDragAndClick(_hakimiImage, "hakimi");
            _hakimiImage.MouseEnter += (s, e) => { _isHoveringActor = true; UpdateHudVisibility(); };
            _hakimiImage.MouseLeave += (s, e) => { _isHoveringActor = false; _hoverLeaveAt = DateTime.UtcNow; };

            return host;
        }

        // -------------------------------------------------------------------
        // Dynamic Dried Fish & Fish Skeleton Vector Drawing
        // -------------------------------------------------------------------

        private static LinearGradientBrush MakeGoldFishBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush(Hex("#F4A226"), Hex("#FFE07D"), 0.0);
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush MakeLowFishBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush(Hex("#F05A47"), Hex("#FF9F59"), 0.0);
            b.Freeze();
            return b;
        }

        private void RenderFishBowl(int pct)
        {
            _bowlPctText.Text = pct.ToString(CultureInfo.InvariantCulture) + "%";
            if (pct <= 0)
            {
                _bowlPctText.Foreground = BrushOf("#7F142D");
                _bowlTagText.Text = _mode == "rest" ? "碗空哈气!" : "鱼干吃光了";
                _bowlTagText.Foreground = BrushOf("#FF99AD");
                _bowlTagBorder.BorderBrush = BrushOf("#77FF5D78");
            }
            else if (pct <= 5)
            {
                _bowlPctText.Foreground = BrushOf("#6E1A2E");
                _bowlTagText.Text = "只剩鱼骨头";
                _bowlTagText.Foreground = BrushOf("#FFA3A3");
                _bowlTagBorder.BorderBrush = BrushOf("#77FF786A");
            }
            else if (pct <= Config.QuotaWarningPercent)
            {
                _bowlPctText.Foreground = BrushOf("#4A1E2C");
                _bowlTagText.Text = "鱼干告急";
                _bowlTagText.Foreground = BrushOf("#FFB482");
                _bowlTagBorder.BorderBrush = BrushOf("#66FF9C59");
            }
            else
            {
                _bowlPctText.Foreground = BrushOf("#241842");
                _bowlTagText.Text = pct <= 60 ? "够吃半饱" : "小鱼干管够";
                _bowlTagText.Foreground = BrushOf("#C4BBE6");
                _bowlTagBorder.BorderBrush = BrushOf("#44A892FF");
            }

            int renderKey = pct <= 5 ? 0 : Math.Max(1, Math.Min(FishSlots.Length, (int)Math.Round((pct / 100.0) * FishSlots.Length)));
            if (renderKey == _lastFishRenderKey) return;
            _lastFishRenderKey = renderKey;

            _fishPileCanvas.Children.Clear();

            if (renderKey <= 0)
            {
                // Draw iconic white fish skeleton inside empty bowl!
                Canvas bone = new Canvas { Width = 124, Height = 96 };

                Line spine = new Line
                {
                    X1 = 41, Y1 = 50, X2 = 79, Y2 = 50,
                    Stroke = BrushOf("#F7F4FF"),
                    StrokeThickness = 2.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                bone.Children.Add(spine);

                System.Windows.Shapes.Path skull = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 40,50 C 40,43.5 47,43 50,48 L 50,52 C 47,57 40,56.5 40,50 Z"),
                    Fill = BrushOf("#F7F4FF"),
                    Stroke = BrushOf("#534287"),
                    StrokeThickness = 1.1
                };
                bone.Children.Add(skull);

                Ellipse skullEye = new Ellipse { Width = 2.6, Height = 2.6, Fill = BrushOf("#3A2C63") };
                Canvas.SetLeft(skullEye, 43.2);
                Canvas.SetTop(skullEye, 47.8);
                bone.Children.Add(skullEye);

                System.Windows.Shapes.Path ribs = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 56,44 C 57.5,48 57.5,52 56,56 M 62,43.5 C 63.5,48 63.5,52 62,56.5 M 68,44 C 69.5,48 69.5,52 68,56 M 73.5,45.5 C 74.5,48.5 74.5,51.5 73.5,54.5"),
                    Stroke = BrushOf("#F7F4FF"),
                    StrokeThickness = 2.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                bone.Children.Add(ribs);

                System.Windows.Shapes.Path tailBone = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 78,50 L 85,44 M 78,50 L 85,56"),
                    Stroke = BrushOf("#F7F4FF"),
                    StrokeThickness = 2.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                bone.Children.Add(tailBone);

                _fishPileCanvas.Children.Add(bone);
                return;
            }

            LinearGradientBrush goldFill = new LinearGradientBrush(Hex("#FFE896"), Hex("#D1811D"), 45.0);
            goldFill.Freeze();
            LinearGradientBrush warmFill = new LinearGradientBrush(Hex("#FFD470"), Hex("#B56414"), 45.0);
            warmFill.Freeze();

            for (int i = 0; i < renderKey; i++)
            {
                FishSlot slot = FishSlots[i];
                Brush fill = slot.Warm ? warmFill : goldFill;
                Brush stroke = slot.Warm ? BrushOf("#7A3F09") : BrushOf("#8A5210");

                Canvas fish = new Canvas { Width = 40, Height = 20 };
                TransformGroup ftg = new TransformGroup();
                ftg.Children.Add(new ScaleTransform(slot.Scale, slot.Scale));
                ftg.Children.Add(new RotateTransform(slot.Rot));
                ftg.Children.Add(new TranslateTransform(slot.X, slot.Y));
                fish.RenderTransform = ftg;

                // Tail fin
                fish.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 13,0 L 21,-6 L 19,0 L 21,6 Z"),
                    Fill = fill,
                    Stroke = stroke,
                    StrokeThickness = 1.2,
                    StrokeLineJoin = PenLineJoin.Round
                });

                // Crispy dried fish body
                fish.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M -16,0 C -12,-6.8 3,-6.8 14,0 C 3,6.8 -12,6.8 -16,0 Z"),
                    Fill = fill,
                    Stroke = stroke,
                    StrokeThickness = 1.3,
                    StrokeLineJoin = PenLineJoin.Round
                });

                // Belly highlight
                fish.Children.Add(new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M -9,-2 C -2,-3.6 4,-2.8 9,-0.8"),
                    Stroke = BrushOf("#B0FFF6D6"),
                    StrokeThickness = 1.2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                });

                // Cute dark fish eye
                Ellipse eye = new Ellipse { Width = 2.5, Height = 2.5, Fill = BrushOf("#2C1807") };
                Canvas.SetLeft(eye, -11.0);
                Canvas.SetTop(eye, -1.8);
                fish.Children.Add(eye);

                _fishPileCanvas.Children.Add(fish);
            }
        }

        // -------------------------------------------------------------------
        // Interactions: Smooth Drag, Petting Hearts, Bowl Pin Toggle, Menu
        // -------------------------------------------------------------------

        private void CancelDrag()
        {
            _pointerDown = _dragging = _scruffAnnounced = false;
            _dragStartAt = -100;
            _clickTarget = null;
        }

        private void AttachDragAndClick(UIElement el, string targetName)
        {
            el.MouseLeftButtonDown += (s, e) =>
            {
                _pointerDown = true;
                _dragging = false;
                _clickTarget = targetName;
                _dragWin = Window.GetWindow(el) ?? this;
                NativeMethods.GetCursorPos(out _downCursor);
                _downLeft = _dragWin.Left;
                _downTop = _dragWin.Top;
                if (!el.CaptureMouse()) { CancelDrag(); return; }
                e.Handled = true;
            };

            el.MouseMove += (s, e) =>
            {
                if (!_pointerDown)
                {
                    if (targetName == "hakimi") TrackCatTeaser(e.GetPosition(el), _animClock.Elapsed.TotalSeconds);
                    return;
                }
                NativeMethods.POINT cur;
                if (!NativeMethods.GetCursorPos(out cur)) return;
                int dxPx = cur.X - _downCursor.X;
                int dyPx = cur.Y - _downCursor.Y;
                if (!_dragging && (Math.Abs(dxPx) >= 5 || Math.Abs(dyPx) >= 5))
                {
                    _dragging = true;
                    _dragStartAt = _animClock.Elapsed.TotalSeconds;
                    _scruffAnnounced = false;
                }
                if (_dragging)
                {
                    TrackWindowShake(cur.X, _animClock.Elapsed.TotalSeconds);
                    Window targetWin = _dragWin ?? this;
                    PresentationSource src = PresentationSource.FromVisual(targetWin);
                    double dpiX = 1.0, dpiY = 1.0;
                    if (src != null && src.CompositionTarget != null)
                    {
                        dpiX = src.CompositionTarget.TransformToDevice.M11;
                        dpiY = src.CompositionTarget.TransformToDevice.M22;
                    }
                    targetWin.Left = _downLeft + (dxPx / dpiX);
                    targetWin.Top = _downTop + (dyPx / dpiY);
                }
            };

            el.LostMouseCapture += (s, e) =>
            {
                // Normal mouse-up clears _pointerDown before releasing capture.
                if (_pointerDown && ReferenceEquals(e.OriginalSource, el)) CancelDrag();
            };
            el.MouseLeftButtonUp += (s, e) =>
            {
                if (!_pointerDown) return;
                _pointerDown = false;
                el.ReleaseMouseCapture();
                e.Handled = true;

                if (_dragging)
                {
                    double dropNow = _animClock.Elapsed.TotalSeconds;
                    if (_dragStartAt > 0 && dropNow - _dragStartAt >= 0.35) _dropLandAt = dropNow;
                    _dragStartAt = -100;
                    _scruffAnnounced = false;
                    _dragging = false;
                    SaveSettings();
                }
                else
                {
                    if (_clickTarget == "hakimi" || _clickTarget == "dragon" || _clickTarget == "qwen")
                    {
                        SelectPetIndex(_clickTarget == "qwen" ? 2 : (_clickTarget == "dragon" ? 1 : 0));
                        PetHakimi();
                    }
                    else if (_clickTarget == "bowl" || _clickTarget == "star" || _clickTarget == "tea")
                    {
                    double clickAt = _animClock.Elapsed.TotalSeconds;
                    // The first two taps cancel each other's pin change.
                    if (_clickTarget=="star" && TryWish(clickAt)) return;
#if !OFFLINE_MODE
                    ToggleHudPin();
#endif
                    ReactToProp(_clickTarget,clickAt);
                    }
                    else if (_clickTarget == "bubble") CycleQuip(true);
                }
            };
        }

        private void PetHakimi()
        {
            int idx = FocusedIndex;
            if (_acts[idx].Mood=="") RefreshUiFromState();
            if (!_showcase)
            {
                if (idx == 2) _settings.QwenCount++;
                else if (idx == 1) _settings.DragonCount++;
                else _settings.PetCount++;
                SaveSettings();
            }
            ReactToTouch(idx,_animClock.Elapsed.TotalSeconds);
            RefreshUiFromState();
        }

        private void ToggleHudPin()
        {
#if OFFLINE_MODE
            return;
#else
            _settings.HudPinned = !_settings.HudPinned;
            if (_pinBtnText != null) _pinBtnText.Text = _settings.HudPinned ? "已固定" : "悬停";
            SaveSettings();
            ShowSpeechTemporarily(_settings.HudPinned
                ? "面板固定好啦。"
                : "面板收好啦，右键可以再打开。");
            UpdateHudVisibility();
#endif
        }

        private void ShowSpeechTemporarily(string line)
        {
            _extraUntil = DateTime.MinValue;
            _extraSpeaker = -1;
            PositionBubble();
            _speechText.Text = line;
            _bubbleAutoHideAt = DateTime.UtcNow.AddSeconds(6.5);
            UpdateBubbleVisibility();
        }

        private void CycleQuip(bool userTriggered)
        {
            _extraUntil = DateTime.MinValue;
            _extraSpeaker = -1;
            PositionBubble();
            string mood = DialogueKey;
            string[] list;
            if (!Lines.TryGetValue(mood, out list)) list = Lines["happy"];
            var cursor = _acts[FocusedIndex].Line;
            int prev;
            cursor.TryGetValue(mood,out prev);
            int next = (prev + 1) % list.Length;
            cursor[mood] = next;
            _speechText.Text = list[next];
            if (userTriggered)
            {
                _bubbleAutoHideAt = DateTime.UtcNow.AddSeconds(7.0);
                UpdateBubbleVisibility();
            }
        }

        // -------------------------------------------------------------------
        // Context Menu & System Tray Icon
        // -------------------------------------------------------------------

        private ContextMenu BuildContextMenu()
        {
            ContextMenu cm = new ContextMenu();
            cm.Opened += (s, e) => RebuildContextMenuItems(cm);
            cm.Closed += (s,e) => { _pomoStatus=null; _pomoCancel=null; };
            RebuildContextMenuItems(cm);
            return cm;
        }

        private void RebuildContextMenuItems(ContextMenu cm)
        {
            cm.Items.Clear();
            if (Config.Warning != null) cm.Items.Add(new MenuItem { Header = Config.Warning, IsEnabled = false });
            var pair = new MenuItem { Header="多人同屏（双人 / 三人）", IsChecked=_settings.Pair, IsCheckable=true };
            pair.Click+=(s,e)=>CycleDisplayMode();
            cm.Items.Add(pair);

            MenuItem splitItem = new MenuItem
            {
                Header = "🧩 自由拆分 · 独立拖动各角色",
                IsCheckable = true,
                IsChecked = _settings.SplitMode,
                IsEnabled = DisplayPair
            };
            splitItem.Click += (s, e) => ToggleSplitMode(!_settings.SplitMode);
            cm.Items.Add(splitItem);
            if (IsSplitActive)
            {
                MenuItem reAlign = new MenuItem { Header = "📐 重置拆分排布" };
                reAlign.Click += (s, e) => ResetSplitPositions();
                cm.Items.Add(reAlign);
            }

#if OFFLINE_MODE
            MenuItem qToggle = new MenuItem { Header = "🧋 显示千问大小姐（三人同屏）", IsCheckable = true, IsChecked = (_settings.QwenShow != "hidden") };
            qToggle.Click += (s, e) => SetQwenShowMode(_settings.QwenShow == "hidden" ? "always" : "hidden");
            cm.Items.Add(qToggle);

            MenuItem focusMenu = new MenuItem { Header = "✨ 切换焦点角色" };
            MenuItem fCat = new MenuItem { Header = "哈基米", IsCheckable = true, IsChecked = (FocusedIndex == 0) };
            fCat.Click += (s, e) => SelectPetIndex(0);
            focusMenu.Items.Add(fCat);
            MenuItem fDra = new MenuItem { Header = "Astra", IsCheckable = true, IsChecked = (FocusedIndex == 1) };
            fDra.Click += (s, e) => SelectPetIndex(1);
            focusMenu.Items.Add(fDra);
            MenuItem fQwn = new MenuItem { Header = "千问大小姐", IsCheckable = true, IsChecked = (FocusedIndex == 2) };
            fQwn.Click += (s, e) => { if (!IsQwenVisible) SetQwenShowMode("always"); SelectPetIndex(2); };
            focusMenu.Items.Add(fQwn);
            cm.Items.Add(focusMenu);

            MenuItem bubbleItem = new MenuItem
            {
                Header = "💬 显示桌宠气泡",
                IsCheckable = true,
                IsChecked = _settings.ShowBubble
            };
            bubbleItem.Click += (s, e) =>
            {
                _settings.ShowBubble = !_settings.ShowBubble;
                SaveSettings();
                UpdateBubbleVisibility();
            };
            cm.Items.Add(bubbleItem);

            cm.Items.Add(new Separator());

            MenuItem modeMenu = new MenuItem { Header = "🎭 姿态 / 表情切换" };
            AddModeItem(modeMenu, "日常待机", "live");
            AddModeItem(modeMenu, "三人动作连播 · 18 秒", "show");
            AddModeItem(modeMenu, "一起干活 · 基米反重力倒挂", "working");
            AddModeItem(modeMenu, "委屈猫和抱枕龙", "low");
            AddModeItem(modeMenu, "阿巴阿巴发呆", "empty");
            AddModeItem(modeMenu, "哈气和抱星枕", "rest");
            cm.Items.Add(modeMenu);
#else
            MenuItem qwenMenu = new MenuItem { Header = "🧋 千问大小姐登场方式" };
            MenuItem qAuto = new MenuItem { Header = "随本地 Qwen 启停自动登场（推荐）", IsCheckable = true, IsChecked = (_settings.QwenShow == "auto") };
            qAuto.Click += (s, e) => SetQwenShowMode("auto");
            qwenMenu.Items.Add(qAuto);
            MenuItem qAlways = new MenuItem { Header = "始终三人同屏显示", IsCheckable = true, IsChecked = (_settings.QwenShow == "always") };
            qAlways.Click += (s, e) => SetQwenShowMode("always");
            qwenMenu.Items.Add(qAlways);
            MenuItem qHide = new MenuItem { Header = "暂时隐藏千问大小姐", IsCheckable = true, IsChecked = (_settings.QwenShow == "hidden") };
            qHide.Click += (s, e) => SetQwenShowMode("hidden");
            qwenMenu.Items.Add(qHide);
            cm.Items.Add(qwenMenu);

            MenuItem focusMenu = new MenuItem { Header = "✨ 切换焦点角色" };
            MenuItem fCat = new MenuItem { Header = "哈基米 · Gemini", IsCheckable = true, IsChecked = (FocusedIndex == 0) };
            fCat.Click += (s, e) => SelectPetIndex(0);
            focusMenu.Items.Add(fCat);
            MenuItem fDra = new MenuItem { Header = "Astra · GPT Codex", IsCheckable = true, IsChecked = (FocusedIndex == 1) };
            fDra.Click += (s, e) => SelectPetIndex(1);
            focusMenu.Items.Add(fDra);
            MenuItem fQwn = new MenuItem { Header = "千问大小姐 · 本地 Qwen", IsCheckable = true, IsChecked = (FocusedIndex == 2) };
            fQwn.Click += (s, e) => { if (!IsQwenVisible) SetQwenShowMode("always"); SelectPetIndex(2); };
            focusMenu.Items.Add(fQwn);
            cm.Items.Add(focusMenu);

            MenuItem syncNow = new MenuItem { Header = "刷新 Gemini / Codex / Qwen 状态" };
            syncNow.Click += (s, e) => { RefreshBoth(); PollQwenDetailed(true); };
            cm.Items.Add(syncNow);

            MenuItem pinItem = new MenuItem
            {
                Header = "📌 常驻显示监控面板（关掉则为清爽纯桌宠）",
                IsCheckable = true,
                IsChecked = _settings.HudPinned
            };
            pinItem.Click += (s, e) => ToggleHudPin();
            cm.Items.Add(pinItem);

            MenuItem hoverItem = new MenuItem
            {
                Header = "👀 纯桌宠模式下悬停自动弹出面板",
                IsCheckable = true,
                IsChecked = _settings.HoverShowHud
            };
            hoverItem.Click += (s, e) =>
            {
                _settings.HoverShowHud = !_settings.HoverShowHud;
                SaveSettings();
                UpdateHudVisibility();
            };
            cm.Items.Add(hoverItem);

            MenuItem bubbleItem = new MenuItem
            {
                Header = "💬 显示桌宠气泡",
                IsCheckable = true,
                IsChecked = _settings.ShowBubble
            };
            bubbleItem.Click += (s, e) =>
            {
                _settings.ShowBubble = !_settings.ShowBubble;
                SaveSettings();
                UpdateBubbleVisibility();
            };
            cm.Items.Add(bubbleItem);
            cm.Items.Add(HakimiDockMenu());
            cm.Items.Add(NightMenu());

            cm.Items.Add(new Separator());

            MenuItem modeMenu = new MenuItem { Header = "🎭 状态 / 试玩模式" };
            AddModeItem(modeMenu, "实况跟随 (Live)", "live");
            AddModeItem(modeMenu, "三人动作连播 · 18 秒后恢复实况", "show");
            AddModeItem(modeMenu, "满额预览 (99%)", "full");
            AddModeItem(modeMenu, "一起干活 · 基米反重力倒挂", "working");
            AddModeItem(modeMenu, "5 小时 " + Config.LowIdlePercent + "% · 委屈猫和抱枕龙", "low");
            AddModeItem(modeMenu, "0% · 阿巴阿巴", "empty");
            AddModeItem(modeMenu, "原版 0% · 哈气和抱枕", "rest");
            cm.Items.Add(modeMenu);
#endif

            MenuItem xmasMenu = new MenuItem { Header = "🎄 圣诞节彩蛋" };
            MenuItem hatItem = new MenuItem { Header = "🎅 戴上圣诞帽", IsCheckable = true, IsChecked = _xmasHats };
            hatItem.Click += (s, e) => ToggleSantaHats(!_xmasHats);
            xmasMenu.Items.Add(hatItem);
            MenuItem autoSnowItem = new MenuItem { Header = "❄ 自动随机飘雪", IsCheckable = true, IsChecked = _xmasSnowAuto };
            autoSnowItem.Click += (s, e) =>
            {
                _xmasSnowAuto = !_xmasSnowAuto;
                if (!_xmasSnowAuto) _snowEnd = -100;
                else _nextSnowAt = _animClock.Elapsed.TotalSeconds + 2.0;
            };
            xmasMenu.Items.Add(autoSnowItem);
            MenuItem snowNow = new MenuItem { Header = "🌨 立刻下一场雪 (30 秒)" };
            snowNow.Click += (s, e) => TriggerSnow(_animClock.Elapsed.TotalSeconds, 30.0, true);
            xmasMenu.Items.Add(snowNow);
            MenuItem xmasAll = new MenuItem { Header = "✨ 圣诞全开（戴帽 + 飘雪）" };
            xmasAll.Click += (s, e) =>
            {
                _xmasSnowAuto = true;
                ToggleSantaHats(true);
                TriggerSnow(_animClock.Elapsed.TotalSeconds, 30.0, true);
            };
            xmasMenu.Items.Add(xmasAll);
            cm.Items.Add(xmasMenu);

            MenuItem rhythmItem = new MenuItem
            {
                Header = "🎵 一起打拍子（蹦迪模式）",
                IsCheckable = true,
                IsChecked = _rhythmMode
            };
            rhythmItem.Click += (s, e) => ToggleRhythmMode(!_rhythmMode);
            cm.Items.Add(rhythmItem);

            MenuItem skitItem = new MenuItem { Header = "🎭 触发一次跨格小剧场" };
            skitItem.Click += (s, e) => TriggerSkit(_animClock.Elapsed.TotalSeconds, true);
            cm.Items.Add(skitItem);
            cm.Items.Add(BuildDuoMenu());
            cm.Items.Add(BuildSoloMenu());

            MenuItem pomoMenu = new MenuItem { Header = "🍅 专注番茄钟 / 护眼提醒" };
            _pomoStatus = _pomoCancel = null;
            if (_pomoEnd > DateTime.UtcNow)
            {
                _pomoStatus = new MenuItem { IsEnabled=false };
                _pomoCancel = new MenuItem { Header="⏹ 取消当前计时" };
                _pomoCancel.Click += (s,e) => CancelPomodoro();
                _shownSeconds = -1;
                UpdateCountdown(DateTime.UtcNow);
                pomoMenu.Items.Add(_pomoStatus);
                pomoMenu.Items.Add(_pomoCancel);
                pomoMenu.Items.Add(new Separator());
            }
            MenuItem p25 = new MenuItem { Header = "🍅 25 分钟专注番茄钟" };
            p25.Click += (s, e) => StartPomodoro(25 * 60, "25 分钟专注");
            pomoMenu.Items.Add(p25);
            MenuItem p45 = new MenuItem { Header = "👀 45 分钟护眼休息提醒" };
            p45.Click += (s, e) => StartPomodoro(45 * 60, "45 分钟护眼");
            pomoMenu.Items.Add(p45);
            MenuItem p10 = new MenuItem { Header = "⚡ 10 秒快速体验提醒" };
            p10.Click += (s, e) => StartPomodoro(10, "10 秒体验");
            pomoMenu.Items.Add(p10);
            cm.Items.Add(pomoMenu);

            MenuItem scaleMenu = new MenuItem { Header = "🔍 桌宠缩放比例" };
            AddScaleItem(scaleMenu, "小巧 (80%)", 0.8);
            AddScaleItem(scaleMenu, "标准 (100%)", 1.0);
            AddScaleItem(scaleMenu, "大只 (120%)", 1.2);
            cm.Items.Add(scaleMenu);

            MenuItem topItem = new MenuItem
            {
                Header = "🔝 始终置顶",
                IsCheckable = true,
                IsChecked = _settings.AlwaysOnTop
            };
            topItem.Click += (s, e) =>
            {
                _settings.AlwaysOnTop = !_settings.AlwaysOnTop;
                Topmost = _settings.AlwaysOnTop;
                SyncSplitTopmostAndScale();
                SaveSettings();
            };
            cm.Items.Add(topItem);

            MenuItem resetPos = new MenuItem { Header = "↘ 归位到右侧屏幕右下角" };
            resetPos.Click += (s, e) => PlaceAtBottomRight();
            cm.Items.Add(resetPos);

            cm.Items.Add(new Separator());

            MenuItem quit = new MenuItem { Header = "❌ 退出哈基米 · Astra · 千问桌宠" };
            quit.Click += (s, e) => Close();
            cm.Items.Add(quit);
        }

        private void AddModeItem(MenuItem parent, string label, string modeVal)
        {
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = (_showcase ? "show" : _mode) == modeVal
            };
            mi.Click += (s, e) =>
            {
                SelectMode(modeVal);
            };
            parent.Items.Add(mi);
        }

        private void AddScaleItem(MenuItem parent, string label, double scale)
        {
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = Math.Abs(_settings.Scale - scale) < 0.05
            };
            mi.Click += (s, e) =>
            {
                _settings.Scale = scale;
                _rootScale.ScaleX = scale;
                _rootScale.ScaleY = scale;
                SyncSplitTopmostAndScale();
                ClampToDesktop();
                SaveSettings();
            };
            parent.Items.Add(mi);
        }

        private void SetupTrayIcon()
        {
            if (!string.IsNullOrEmpty(_dumpPreviewPath)) return;
            try
            {
                _trayIcon = new Forms.NotifyIcon();
#if OFFLINE_MODE
                _trayIcon.Text = "哈基米 · Astra · 千问（离线纯玩版）";
#else
                _trayIcon.Text = "哈基米 · Astra · 千问大小姐桌宠";
#endif
                string icoPath = System.IO.Path.Combine(_spritesDir, "logo.ico");
                if (File.Exists(icoPath))
                {
                    _trayIcon.Icon = new Drawing.Icon(icoPath);
                }
                else
                {
                    _trayIcon.Icon = Drawing.SystemIcons.Application;
                }

                Forms.ContextMenuStrip strip = new Forms.ContextMenuStrip();
                strip.Items.Add("🔄 切换 双人 / 三人 / 单人", null, (s,e)=>Dispatcher.BeginInvoke((Action)CycleDisplayMode));
                strip.Items.Add("🧩 切换 自由拆分 / 合体同框", null, (s,e)=>Dispatcher.BeginInvoke((Action)(()=>ToggleSplitMode(!_settings.SplitMode))));
#if OFFLINE_MODE
                strip.Items.Add("💞 随机双人互动", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => TriggerDuo(_animClock.Elapsed.TotalSeconds, 0, true))));
                strip.Items.Add("✨ 随机单人小动作", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => TriggerSolo(_animClock.Elapsed.TotalSeconds, 0, true))));
                strip.Items.Add("🎭 三人动作连播 · 18 秒", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => SelectMode("show"))));
                strip.Items.Add("🟢 恢复日常待机", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => SelectMode("live"))));
#else
                strip.Items.Add("🧋 千问大小姐：随 Qwen 自动登场", null, (s,e)=>Dispatcher.BeginInvoke((Action)(()=>SetQwenShowMode("auto"))));
                strip.Items.Add("✨ 千问大小姐：常驻三人同屏", null, (s,e)=>Dispatcher.BeginInvoke((Action)(()=>SetQwenShowMode("always"))));
                strip.Items.Add("刷新 Gemini / Codex / Qwen 状态", null, (s, e) => Dispatcher.BeginInvoke((Action)(()=>{ RefreshBoth(); PollQwenDetailed(true); })));
                strip.Items.Add("📌 展开 / 收起头顶监控面板", null, (s, e) => Dispatcher.BeginInvoke((Action)ToggleHudPin));
                strip.Items.Add("🎭 三人动作连播 · 18 秒", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => SelectMode("show"))));
                strip.Items.Add("💧 试玩 0% · 阿巴阿巴", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => SelectMode("empty"))));
                strip.Items.Add("🟢 恢复实况跟随", null, (s, e) => Dispatcher.BeginInvoke((Action)(() => SelectMode("live"))));
#endif
                strip.Items.Add("↘ 归位到右侧屏幕右下角", null, (s, e) => Dispatcher.BeginInvoke((Action)PlaceAtBottomRight));
                strip.Items.Add(new Forms.ToolStripSeparator());
                strip.Items.Add("❌ 退出桌宠", null, (s, e) => Dispatcher.BeginInvoke((Action)Close));

                _trayIcon.ContextMenuStrip = strip;
                _trayIcon.DoubleClick += (s, e) => Dispatcher.BeginInvoke((Action)(() =>
                {
                    Activate();
                    PetHakimi();
                }));
                _trayIcon.Visible = true;
            }
            catch { }
        }

        // -------------------------------------------------------------------
        // Lifecycle, Positioning, 60fps Float Loop & Telemetry Polling
        // -------------------------------------------------------------------

        private Rect GetMonitorWorkAreaDip(Forms.Screen screen)
        {
            double dpiX = 1.0, dpiY = 1.0;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }
            Drawing.Rectangle wa = screen.WorkingArea;
            return new Rect(wa.Left / dpiX, wa.Top / dpiY, wa.Width / dpiX, wa.Height / dpiY);
        }

        private Rect GetPreferredRightMonitorWorkArea()
        {
            Forms.Screen best = Forms.Screen.PrimaryScreen;
            foreach (Forms.Screen sc in Forms.Screen.AllScreens)
            {
                if (best == null || sc.WorkingArea.Right > best.WorkingArea.Right)
                {
                    best = sc;
                }
            }
            return best != null ? GetMonitorWorkAreaDip(best) : SystemParameters.WorkArea;
        }

        private bool IsSavedPosVisibleOnAnyScreen(double left, double top)
        {
            if (double.IsNaN(left) || double.IsNaN(top)) return false;
            foreach (Forms.Screen sc in Forms.Screen.AllScreens)
            {
                Rect wa = GetMonitorWorkAreaDip(sc);
                if (left >= wa.Left - 180 && left <= wa.Right - 60 &&
                    top >= wa.Top - 180 && top <= wa.Bottom - 60)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            UpdateLayout();
            if (!IsSavedPosVisibleOnAnyScreen(_settings.Left, _settings.Top))
            {
                PlaceAtBottomRight();
            }
            else
            {
                Left = _settings.Left;
                Top = _settings.Top;
            }

            ClampToDesktop();
            // Start 60fps gentle zero-gravity float & hover timer
            CompositionTarget.Rendering += OnFrameRender;

#if OFFLINE_MODE
            RefreshUiFromState();
            SyncSplitPodWindows();
            if (string.IsNullOrEmpty(_dumpPreviewPath)) WarmArt();
#else
            TriggerCodex(true);
            // Initial telemetry kick
            TriggerTranscriptRefresh();
            TriggerQwenCheck();
            TriggerAgyRefresh(true);
            RefreshUiFromState();
            SyncSplitPodWindows();
            if (string.IsNullOrEmpty(_dumpPreviewPath))
            {
                WarmArt();
                UpdateNight();
                UpdateHakimiDock();
            }

            // Only the local Codex log needs a faster cadence.
            _codexTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Config.CodexPollSeconds) };
            _codexTimer.Tick += (s, tick) => TriggerCodex(false);
            _codexTimer.Start();

            // Periodic background poll timer (2.5s)
            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
            _pollTimer.Tick += (s2, e2) =>
            {
                TriggerTranscriptRefresh();
                TriggerQwenCheck();
                TriggerAgyRefresh(false);
                RefreshUiFromState();
            };
            _pollTimer.Start();
#endif

            // Optional automated screenshot dump mode for verification
            if (!string.IsNullOrEmpty(_dumpPreviewPath))
            {
                DispatcherTimer dumpTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
                dumpTimer.Tick += (s3, e3) =>
                {
                    bool ready = _mode != "live" || !_agyInFlight;
                    lock (_stateLock)
                    {
                        if (_snap.QuotaSource == "live_agy" || _snap.QuotaSource == "cached_agy") ready = true;
                    }
                    if (_readingCodex && _animClock.Elapsed.TotalSeconds < 8) return;
                    if (!ready && _animClock.Elapsed.TotalSeconds < 16.0) return;
                    dumpTimer.Stop();
                    RefreshUiFromState();
                    UpdateLayout();
                    DumpVisualToPng(_dumpPreviewPath);
                    Close();
                };
                dumpTimer.Start();
            }
        }

        private void PlaceAtBottomRight()
        {
            if (IsSplitActive)
            {
                ResetSplitPositions();
                return;
            }
            UpdateLayout();
            Rect work = GetPreferredRightMonitorWorkArea();
            Left = Math.Max(work.Left + 10, work.Right - ActualWidth - 14);
            Top = Math.Max(work.Top + 10, work.Bottom - ActualHeight - 6);
            SaveSettings();
        }

        private void DumpVisualToPng(string outPath)
        {
            try
            {
                UIElement visual = Content as UIElement;
                if (visual == null) return;
                visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                visual.Arrange(new Rect(visual.DesiredSize));
                visual.UpdateLayout();

                int w = Math.Max(1, (int)Math.Ceiling(visual.DesiredSize.Width * 2.0));
                int h = Math.Max(1, (int)Math.Ceiling(visual.DesiredSize.Height * 2.0));
                RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(visual);

                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                string dir = System.IO.Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
                {
                    enc.Save(fs);
                }
            }
            catch { }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SaveSettings();
            CloseSplitPods();
            StopHakimiDock();
            StopNight();
            CompositionTarget.Rendering -= OnFrameRender;
#if !OFFLINE_MODE
            if (_codexTimer != null) _codexTimer.Stop();
            if (_pollTimer != null) _pollTimer.Stop();
#endif
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
        }

        private void SetHakimiMood(string next, double now)
        {
            if (next == _currentMood) return;
            _currentMood = next;
            if (next == "working")
            {
                _lastTurnTick = now;
                _airborne = true;
                return;
            }
            if (!_airborne) return;
            // Quotas change immediately. Keep the drawing board until we're upright,
            // including on a manual switch out of the preview.
            if (_turnPhase > 0 && _slots[0].Visibility == Visibility.Visible &&
                (Config.TransitionMs > 0 || (next != "aba" && (_mode == "live" || _mode == "cheer"))))
            {
                _lastTurnTick = now;
                return;
            }
            LandHakimi(now);
        }

        private void LandHakimi(double now)
        {
            _airborne = false;
            _turnPhase = 0;
            _petSquishTransform.CenterX = _petTiltTransform.CenterX = 93;
            _petSquishTransform.CenterY = 175;
            _petTiltTransform.CenterY = 120;
            _petTiltTransform.Angle = 0;
            _petFloatTransform.X = _petFloatTransform.Y = 0;
            _flightScale.ScaleX = _flightScale.ScaleY = 1;
            var actor = _acts[0];
            if (actor.Mood == _currentMood)
            {
                // A delayed frame or a partial roll should never eat the celebration jump.
                if (actor.Pose != "")
                {
                    actor.End = now + (actor.End - actor.Start);
                    actor.Start = now;
                }
                ApplyPose(0, now, true);
                if(FocusedIndex==0) SyncLine();
            }
        }

        private void TickFlight(double t)
        {
            // Integrate elapsed time so a refresh or an interrupted turn cannot restart the flip.
            double dt = Math.Max(0, t - _lastTurnTick);
            _lastTurnTick = t;
            bool working = _currentMood == "working";
            double descent = _currentMood == "aba" ? .28 : .60;
            _turnPhase = Math.Max(0, Math.Min(1, _turnPhase + (working ? dt / .80 : -dt / descent)));
            if (!working && _turnPhase <= 0) { LandHakimi(t); return; }

            double u = Ease(_turnPhase);
            double arc = Math.Sin(Math.PI * u);
            // Move the pivot off the feet before the roll, then return to the same baseline.
            double pivot = Ease(_turnPhase * 4);
            _petSquishTransform.CenterX = _petTiltTransform.CenterX = 93 - pivot;
            _petTiltTransform.CenterY = 120 - 28*pivot;
            _petSquishTransform.CenterY = 175 - 83*pivot;
            _flightScale.ScaleX = _flightScale.ScaleY = 1 - .05 * u - .13 * arc;
            _petTiltTransform.Angle = u * (169 + 6 * Math.Sin(t * 1.44));
            _petFloatTransform.X = u * 2.5 * Math.Sin(t * 1.13);
            _petFloatTransform.Y = (4 + 6 * Math.Sin(t * 1.92)) * u - 3 * arc;
            _bowlRotate.Angle = 0;
            _sparkBadge.Opacity = .75 + .25 * Math.Cos(t * 4.8);
        }

        private double _nextMotionFrame;
        private void OnFrameRender(object sender, EventArgs e)
        {
            double t = _animClock.Elapsed.TotalSeconds;
            // Avoid recomputing all three sprites at the monitor's full gaming refresh rate.
            if (t < _nextMotionFrame) return;
            _nextMotionFrame = (Math.Floor(t*60)+1)/60;
            TickPerformances(t);

            // Auto-hide hover HUD smoothly after mouse leaves
            if (!_settings.HudPinned && _hudCard.Visibility == Visibility.Visible && !_isHoveringActor)
            {
                if ((DateTime.UtcNow - _hoverLeaveAt).TotalSeconds > 0.85)
                {
                    UpdateHudVisibility();
                }
            }

            // Keep the focused pet's depleted or resting bubble visible.
            if (!_settings.HudPinned && !KeepMoodBubble && DateTime.UtcNow > _bubbleAutoHideAt)
            {
                if (_bubbleHost.Visibility == Visibility.Visible)
                {
                    _bubbleHost.Visibility = Visibility.Hidden;
                }
            }
        }

        private void UpdateHudVisibility()
        {
#if OFFLINE_MODE
            _hudCard.Visibility = Visibility.Collapsed;
            UpdateBubbleVisibility();
#else
            bool show = _settings.HudPinned || (_settings.HoverShowHud && _isHoveringActor);
            // Visibility.Hidden preserves layout height so Hakimi NEVER jumps on desktop,
            // while making the entire empty space above her 100% click-through!
            _hudCard.Visibility = show ? Visibility.Visible : Visibility.Hidden;
            UpdateBubbleVisibility();
#endif
        }

        private void UpdateBubbleVisibility()
        {
            if (IsSplitActive)
            {
                SyncSplitBubbles();
                return;
            }
            SyncSplitBubbles();
            if (!_settings.ShowBubble || _pomoAlert.Visibility==Visibility.Visible)
            {
                _bubbleHost.Visibility = Visibility.Hidden;
                return;
            }
            if (_settings.HudPinned || KeepMoodBubble || DateTime.UtcNow <= _bubbleAutoHideAt)
            {
                _bubbleHost.Visibility = Visibility.Visible;
            }
            else
            {
                _bubbleHost.Visibility = Visibility.Hidden;
            }
        }

        // -------------------------------------------------------------------
        // UI Projection from Telemetry Snapshot
        // -------------------------------------------------------------------

        private static string FormatTokens(long n)
        {
            if (n >= 1024 && n < 1000000 && n % 1024 == 0) return (n / 1024) + "K";
            if (n >= 1000000)
            {
                double m = n / 1000000.0;
                return (Math.Abs(m - Math.Round(m)) < 0.05)
                    ? string.Format("{0}M", (int)Math.Round(m))
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.0}M", m);
            }
            if (n >= 1000) return string.Format("{0}k", (int)Math.Round(n / 1000.0));
            return n.ToString(CultureInfo.InvariantCulture);
        }

        private bool KeepMoodBubble
        {
            get { return SpeechMood == "aba" || SpeechMood == "empty"; }
        }

        private string CloudMood(int fiveHour, int weekly, bool busy)
        {
            if (_mode == "rest") return "empty";
            if (_mode == "working") return "working";
            // A zero in either window wins. Only the 5-hour window triggers the idle pose.
            int remaining = MinLeft(fiveHour, weekly);
            if (remaining == 0) return "aba";
            if (_mode == "live" && busy) return "working";
            if (fiveHour > 0 && fiveHour <= Config.LowIdlePercent) return "lowIdle";
            return remaining > 0 && remaining <= Config.QuotaWarningPercent ? "hungry" : "happy";
        }

        private static string CloudArt(string mood)
        {
            // Reuse the old illustration without the empty-bowl alerts or angry shake.
            if (mood == "lowIdle") return "empty";
            return mood == "hungry" ? "happy" : mood;
        }

        private void RefreshUiFromState()
        {
            RefreshUiFromState(_animClock.Elapsed.TotalSeconds);
        }

        private void RefreshUiFromState(double motionTime)
        {
            string model, agentStatus, lastTool, quotaSource, weeklyIso, shortIso;
            long ctxUsed, ctxLimit;
            int steps, tps, weeklyPct, shortPct;
            double lat;
            bool exhausted, foundTr;

            lock (_stateLock)
            {
                model = _snap.Model;
                ctxUsed = _snap.ContextUsed;
                ctxLimit = _snap.ContextLimit;
                steps = _snap.Steps;
                tps = _snap.TokensPerSec;
                lat = _snap.LatencySec;
                agentStatus = _snap.AgentStatus;
                lastTool = _snap.LastTool;
                exhausted = _snap.QuotaExhausted;
                foundTr = _snap.FoundTranscript;
                quotaSource = _snap.QuotaSource;
                weeklyPct = _snap.WeeklyPct;
                weeklyIso = _snap.WeeklyResetIso;
                shortPct = _snap.ShortPct;
                shortIso = _snap.ShortResetIso;
            }

            bool preview = _mode != "live";
            var c = _codex;
#if OFFLINE_MODE
            int five = 99, week = 99;
            weeklyPct = shortPct = 99;
            string gs = "", gw = "";
            shortIso = weeklyIso = "";
            agentStatus = "idle";
            exhausted = false;
            foundTr = false;
            quotaSource = "local";
            if (preview && (_mode!="working" || _showcase))
            {
                week = weeklyPct = (_mode == "empty" || _mode == "rest") ? 0 : 99;
                five = shortPct = _mode == "low" ? Config.LowIdlePercent : week;
            }
            int fish=MinLeft(weeklyPct,shortPct), stars=MinLeft(five,week);
            bool qOnline = true, qBusy = false;
            long qCtxUsed = 0, qCtxLimit = Config.QwenContextTokens, qCache = 0, qDecoded = 0;
            bool previewQwen = _showcase || _mode == "full" || _mode == "working";
            bool qEffOnline = (_mode != "empty" && _mode != "rest");
            bool qEffBusy = _mode == "working";
#else
            int five = CodexData.Remaining(c.Five,c.FiveReset), week = CodexData.Remaining(c.Week,c.WeekReset);
            string gs = Iso(c.FiveReset), gw = Iso(c.WeekReset);
            if (quotaSource == "syncing") { weeklyPct = shortPct = -1; }
            if (CompactTime(weeklyIso) == "待更新") weeklyPct = -1;
            if (CompactTime(shortIso) == "待更新") shortPct = -1;
            // A transcript rate-limit error does not tell us which quota, if any, is at 0%.
            if (preview && (_mode!="working" || _showcase))
            {
                week = weeklyPct = (_mode == "empty" || _mode == "rest") ? 0 : 99;
                five = shortPct = _mode == "low" ? Config.LowIdlePercent : week;
                gs=gw=shortIso=weeklyIso="";
            }
            int fish=MinLeft(weeklyPct,shortPct), stars=MinLeft(five,week);

            bool qOnline, qBusy;
            long qCtxUsed, qCtxLimit, qCache, qDecoded;
            lock (_stateLock)
            {
                qOnline = _qwen.Online;
                qBusy = _qwen.Busy;
                qCtxUsed = _qwen.CtxUsed;
                qCtxLimit = _qwen.CtxLimit > 0 ? _qwen.CtxLimit : Config.QwenContextTokens;
                qCache = _qwen.CacheTokens;
                qDecoded = _qwen.DecodedTokens;
            }
            bool previewQwen = _showcase || _mode == "full" || _mode == "working";
            bool qEffOnline = previewQwen || qOnline;
            bool qEffBusy = previewQwen ? _mode == "working" : qBusy;
#endif
            int qCtxRemPct = qCtxLimit > 0 ? Math.Max(0, Math.Min(100, (int)Math.Round(100.0 * (1.0 - (double)qCtxUsed / qCtxLimit)))) : 100;

            SetHakimiMood(CloudMood(shortPct, weeklyPct, agentStatus=="working"), motionTime);
            _dragonMood=CloudMood(five, week, c.Busy);
            _qwenMood=!qEffOnline?"empty":qEffBusy?"working":qCtxRemPct<=Config.QwenWarningPercent?"hungry":"happy";

            int activeIdx = FocusedIndex;
            bool trio = DisplayPair && IsQwenVisible;
            string mood=SpeechMood;
            string stamp=c.Stamp==DateTime.MinValue?"暂无记录":c.Stamp.ToLocalTime().ToString(
                c.Stamp.ToLocalTime().Date==DateTime.Today?"HH:mm":"MM/dd");
            _indicators[0].Text=preview?"预览":quotaSource=="live_agy"?"实况":quotaSource=="cached_agy"?"缓存":"待同步";
            _indicators[1].Text=preview?"预览":_feedError!=""?"离线":stamp;
            _indicators[2].Text=previewQwen?"预览":qOnline?(qBusy?"热锅中":"已开炉"):"未开炉";
            _panes[0].ToolTip="点按查看哈基米详情 · agy usage";
            _panes[1].ToolTip="点按查看 Astra 详情 · Codex 本机最近用量记录\n"+(_feedError!=""?_feedError:
                c.Stamp==DateTime.MinValue?"等待 Codex 上报额度":"最近上报 "+c.Stamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"  "+c.Plan+"\n每 " + Config.CodexPollSeconds + " 秒检查日志，约每 " + Config.CodexRpcSeconds + " 秒查询 Codex。");
            _panes[2].ToolTip="点按查看千问大小姐详情 · " + Config.QwenEndpoint + " (" + Config.QwenModel + " " + FormatTokens(qCtxLimit) + ")";

            SetMeter(0,shortPct,shortIso); SetMeter(1,weeklyPct,weeklyIso);
            SetMeter(2,five,gs); SetMeter(3,week,gw);
            double qCtxFrac = qCtxLimit > 0 ? Math.Min(1.0, (double)qCtxUsed / qCtxLimit) : 0;
            SetQwenMeter(4, qEffOnline ? FormatTokens(qCtxUsed) : "休眠", FormatTokens(qCtxLimit), qEffOnline ? Math.Max(0.06, qCtxFrac) : 0, qCtxRemPct <= Config.QwenWarningPercent);
            SetQwenMeter(5, qEffOnline ? "满杯 ∞" : "待点炉", qEffBusy ? "推演中" : (qEffOnline ? Config.QwenDevice : "离线"), qEffOnline ? 1.0 : 0.15, true);

            _tags[0].Text="哈基米";
#if OFFLINE_MODE
            _tags[1].Text="Astra";
#else
            _tags[1].Text=(trio && !IsSplitActive) ? ("Astra · ✦ " + Pct(stars)) : "Astra";
#endif
            _tags[2].Text="千问大小姐";
            RenderStarJar(stars);
#if OFFLINE_MODE
            _starText.Text = stars == 0 ? "✧" : "✦";
            _starTagText.Text = stars == 0 ? "星光小憩" : "星晶瓶";
#endif
            if (_bowl.Visibility==Visibility.Visible)
            {
                RenderFishBowl(Math.Max(0,fish));
#if OFFLINE_MODE
                _bowlPctText.Text = fish == 0 ? "0" : "🐟";
                _bowlTagText.Text = fish == 0 ? "空盆啦" : "小鱼干";
#else
                if(fish<0) { _bowlPctText.Text="—"; _bowlTagText.Text="待同步"; _bowlTagText.Foreground=BrushOf(Iris); }
#endif
            }
            if (_teaCup.Visibility==Visibility.Visible)
            {
                RenderTeaCup(qEffOnline, qEffBusy, qCtxRemPct);
            }
            Observe(0, _currentMood, motionTime);
            Observe(1, _dragonMood, motionTime);
            Observe(2, _qwenMood, motionTime);
            _angerBadge.Visibility=_currentMood=="empty"?Visibility.Visible:Visibility.Collapsed;
            _sparkBadge.Visibility=_currentMood=="working"?Visibility.Visible:Visibility.Collapsed;
            bool dragonAsleep = _dragonMood=="empty" || _dragonMood=="lowIdle";
            _dragonMark.Text=dragonAsleep?"zZ":_dragonMood=="working"?"✦":"";
            _dragonMark.Foreground=BrushOf(dragonAsleep?Iris:Jade);
            _qwenMark.Text=_qwenMood=="empty"?"zZ":_qwenMood=="working"?"✦":"";
            _qwenMark.Foreground=BrushOf(_qwenMood=="empty"?Azure:PorcelainGold);

            bool depleted = mood=="aba" || (mood=="empty" && activeIdx!=2);
            _hudCard.BorderBrush=BrushOf(depleted?"#94FA8392":activeIdx==2?"#786EB8FF":activeIdx==1?"#735BB9B4":"#73B29BFF");
            _speechBubble.Background=BrushOf(activeIdx==2?"#F013243B":activeIdx==1?"#F0142B35":"#F01D1833");
            _speechBubble.BorderBrush=BrushOf(activeIdx==2?"#8C7AC4FF":activeIdx==1?"#8C70D8CB":"#8CB49AFF");
            _speechTail.Fill=_speechBubble.Background;

            if(activeIdx==2)
            {
                ctxUsed=qCtxUsed; ctxLimit=qCtxLimit;
                _modelNameText.Text=Config.QwenModel + " · 本地";
                _convStateText.Text=previewQwen?"状态预览":qOnline?Config.QwenEndpoint:"未检测到开炉";
                _tileLabels[0].Text="KV 缓存"; _tileLabels[1].Text="已生成"; _tileLabels[2].Text="上下文上限";
                _kpiTpsText.Text=qEffOnline?(qCache>0?FormatTokens(qCache):"就绪"):"—";
                _kpiLatText.Text=qEffOnline?(qDecoded>0?FormatTokens(qDecoded):"待命"):"—";
                _kpiStepsText.Text=FormatTokens(qCtxLimit);
                _rowLabels[1].Text="算力来源";
                _qwenStatusText.Text=qEffOnline?"llama-server · " + Config.QwenDevice : Config.QwenStartHint;
                _qwenStatusText.Foreground=BrushOf(qEffOnline?Azure:"#A29BBE");
                _agentStatusText.Text=!qEffOnline?"未开炉小憩中":qEffBusy?(qDecoded>0?"落笔作答中":"展卷推演中"):_qwenMood=="hungry"?"上下文快写满了":"品茶候命";
                _petStatusText.Text="摸头 "+_settings.QwenCount+" 次 · 点奶茶杯切换面板";
            }
            else if(activeIdx==1)
            {
                ctxUsed=c.Context; ctxLimit=c.Limit;
                _modelNameText.Text=c.Model==""?"GPT · CODEX":c.Model;
                _convStateText.Text=preview?"状态预览":c.Stamp==DateTime.MinValue?"等待用量记录":"本机上报  "+c.Stamp.ToLocalTime().ToString("MM/dd HH:mm:ss");
                _tileLabels[0].Text="最近输入"; _tileLabels[1].Text="其中缓存"; _tileLabels[2].Text="最近输出";
                _kpiTpsText.Text=c.Input>0?FormatTokens(c.Input):"—";
                _kpiLatText.Text=c.Input>0?FormatTokens(c.Cached):"—";
                _kpiStepsText.Text=c.Context>0?FormatTokens(c.Output):"—";
                _rowLabels[1].Text="数据来源";
                _qwenStatusText.Text=_feedError!=""?_feedError:"本机 Codex"+(string.IsNullOrEmpty(c.Plan)?"":" · "+c.Plan.ToUpperInvariant());
                _qwenStatusText.Foreground=BrushOf("#D2CCEF");
                _agentStatusText.Text=mood=="aba"?"阿巴阿巴 · 等待额度重置":dragonAsleep?"抱星枕小憩":mood=="working"?"星轨运转 · 正在工作":stars<0?"等待新记录":mood=="hungry"?"星光见底 · 待机中":"待机中";
                _petStatusText.Text="摸头 "+_settings.DragonCount+" 次 · 点星盘切换面板";
            }
            else
            {
                _modelNameText.Text=foundTr?model:"GEMINI";
                _convStateText.Text=preview?"状态预览":foundTr?"最近会话":"待机监听";
                _tileLabels[0].Text="Token/秒"; _tileLabels[1].Text="响应耗时"; _tileLabels[2].Text="步数";
                _kpiTpsText.Text=tps>0?tps.ToString():"—";
                _kpiLatText.Text=lat>0?string.Format("{0:0.#} 秒",lat):"—";
                _kpiStepsText.Text=steps>0?steps.ToString():"—";
                _rowLabels[1].Text="备用猫粮";
                _qwenStatusText.Text=qOnline?"本地 Qwen 热锅待命":"本地 Qwen 未开炉";
                _qwenStatusText.Foreground=BrushOf(qOnline?Azure:"#A29BBE");
                _agentStatusText.Text=mood=="aba"?"阿巴阿巴 · 等待额度重置":mood=="lowIdle"?"委屈巴巴地守着小鱼干":mood=="empty"?"碗空哈气":mood=="working"?
                    (preview || string.IsNullOrEmpty(lastTool)?"反重力倒挂中":"倒挂中 · "+lastTool):!preview && exhausted?"会话提示限流":mood=="hungry"?"盯着鱼盆发呆":"打盹中";
                _petStatusText.Text="摸头 "+_settings.PetCount+" 次 · 点猫盆切换面板";
            }
            if (!preview)
            {
                if (!Config.GeminiEnabled) _indicators[0].Text = "已停用";
                if (!Config.CodexEnabled) _indicators[1].Text = "已停用";
                if (!Config.QwenEnabled) _indicators[2].Text = "已停用";
                if ((activeIdx == 0 && !Config.GeminiEnabled) || (activeIdx == 1 && !Config.CodexEnabled) ||
                    (activeIdx == 2 && !Config.QwenEnabled))
                {
                    _convStateText.Text = "同步已关闭";
                    _agentStatusText.Text = "休息中";
                    _qwenStatusText.Text = "—";
                }
            }
            if(_showcase && (_mode=="fond" || _mode=="cheer"))
                _agentStatusText.Text=_mode=="fond"?"摸头时间 · 预览":"收工庆祝 · 预览";
            _agentStatusText.Foreground=BrushOf(depleted?"#FF8E94":mood=="working"?(activeIdx==2?PorcelainGold:Jade):"#DDD7F7");
            _ctxBarFill.Width=double.NaN;
            _ctxBarFill.HorizontalAlignment=HorizontalAlignment.Stretch;
            _ctxBarFill.RenderTransform=new ScaleTransform(ctxLimit>0?Math.Min(1.0,(double)ctxUsed/ctxLimit):0,1);
            _ctxValText.Text=ctxLimit>0&&ctxUsed>0?FormatTokens(ctxUsed)+" / "+FormatTokens(ctxLimit):"—";
            SyncLine();
            UpdateHudVisibility();
        }


        // -------------------------------------------------------------------
        // Sanctioned Read-Only Background Telemetry Collectors
        // -------------------------------------------------------------------

        private void TriggerAgyRefresh(bool force)
        {
            if (!Config.GeminiEnabled || _agyInFlight) return;
            if (!force && (DateTime.UtcNow - _lastAgyCheck).TotalSeconds < Config.GeminiUsageSeconds) return;

            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] cands = new[]
            {
                System.IO.Path.Combine(localApp, "agy", "bin", "agy.exe"),
                System.IO.Path.Combine(home, "AppData", "Local", "agy", "bin", "agy.exe"),
                System.IO.Path.Combine(home, ".gemini", "bin", "agy.exe")
            };
            string agyExe = null;
            foreach (string c in cands)
            {
                if (File.Exists(c)) { agyExe = c; break; }
            }
            if (agyExe == null) return;

            _agyInFlight = true;
            _lastAgyCheck = DateTime.UtcNow;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = agyExe,
                        Arguments = "usage --json",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8
                    };
                    // On Windows agy's updater can spawn a visible console even with
                    // CreateNoWindow. Suppress updates only for this quota query.
                    psi.EnvironmentVariables["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
                    using (Process p = Process.Start(psi))
                    {
                        p.BeginErrorReadLine();
                        var output=p.StandardOutput.ReadToEndAsync();
                        if (!p.WaitForExit(25000))
                        {
                            try { p.Kill(); } catch { }
                            return;
                        }
                        string stdout=output.Result;
                        int idx = stdout.IndexOf('{');
                        if (p.ExitCode == 0 && idx >= 0)
                        {
                            Dictionary<string, object> root = _json.Deserialize<Dictionary<string, object>>(stdout.Substring(idx));
                            ParseAndApplyAgyJson(root);
                        }
                    }
                }
                catch { }
                finally
                {
                    _agyInFlight = false;
                    Dispatcher.BeginInvoke((Action)RefreshUiFromState);
                }
            });
        }

        private void ParseAndApplyAgyJson(Dictionary<string, object> root)
        {
            if (root == null) return;
            Dictionary<string, object> cmd = AsDict(GetObj(root, "command"));
            Dictionary<string, object> data = AsDict(GetObj(cmd, "data")) ?? AsDict(GetObj(root, "data")) ?? root;
            IList groups = GetObj(data, "groups") as IList;
            if (groups == null || groups.Count == 0) return;

            Dictionary<string, object> geminiGroup = null;
            foreach (object gObj in groups)
            {
                Dictionary<string, object> g = AsDict(gObj);
                if (g == null) continue;
                string gName = Convert.ToString(GetObj(g, "name") ?? "");
                if (gName.IndexOf("gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    geminiGroup = g;
                    break;
                }
                if (geminiGroup == null) geminiGroup = g;
            }
            if (geminiGroup == null) return;

            IList buckets = GetObj(geminiGroup, "buckets") as IList;
            if (buckets == null) return;

            int weeklyPct = -1;
            int shortPct = -1;
            string weeklyIso = "";
            string shortIso = "";

            foreach (object bObj in buckets)
            {
                Dictionary<string, object> b = AsDict(bObj);
                if (b == null) continue;
                object fracObj = GetObj(b, "remaining_fraction") ?? GetObj(b, "remainingFraction");
                if (fracObj == null) continue;
                double frac;
                if (!double.TryParse(Convert.ToString(fracObj, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out frac))
                    continue;
                if (double.IsNaN(frac) || frac < 0 || frac > 1) continue;
                // Keep a positive sliver distinct from an exhausted window, as in CodexFeed.
                int pct = frac == 0 ? 0 : Math.Max(1, (int)Math.Round(frac * 100.0));
                string win = Convert.ToString(GetObj(b, "window") ?? GetObj(b, "id") ?? GetObj(b, "name") ?? "").ToLowerInvariant();
                string reset = Convert.ToString(GetObj(b, "reset_time") ?? GetObj(b, "resetTime") ?? "");

                if (win.Contains("week") || win.Contains("7d"))
                {
                    weeklyPct = pct;
                    weeklyIso = reset;
                }
                else if (win.Contains("5h") || win.Contains("hour") || shortPct < 0)
                {
                    shortPct = pct;
                    shortIso = reset;
                }
            }

            if (weeklyPct < 0 && shortPct < 0) return;


            lock (_stateLock)
            {
                _snap.QuotaSource = "live_agy";
                _snap.WeeklyPct = weeklyPct;
                _snap.WeeklyResetIso = weeklyIso;
                _snap.ShortPct = shortPct;
                _snap.ShortResetIso = shortIso;
                _snap.QuotaNote = "已连接官方 agy 实时同步";
            }

            _settings.CachedWeeklyPct = weeklyPct;
            _settings.CachedWeeklyResetIso = weeklyIso;
            _settings.CachedShortPct = shortPct;
            _settings.CachedShortResetIso = shortIso;
            Dispatcher.BeginInvoke((Action)(() =>
            {
                try
                {
                    SaveSettings();
                }
                catch { }
            }));
        }

        private void TriggerQwenCheck()
        {
            PollQwenDetailed(false);
        }

        private static readonly Regex QuotaRegex = new Regex(
            @"RESOURCE_EXHAUSTED|quota\s*(?:exceeded|exhausted|limit)|\b429\b|exhausted your capacity|rate.?limit",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private void TriggerTranscriptRefresh()
        {
            if (!Config.GeminiEnabled || _transcriptInFlight) return;
            _transcriptInFlight = true;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string newest = FindNewestTranscript();
                    if (string.IsNullOrEmpty(newest)) return;

                    FileInfo fi = new FileInfo(newest);
                    double ageSec = (DateTime.UtcNow - fi.LastWriteTimeUtc).TotalSeconds;
                    string[] lines = ReadTailLines(newest, 256 * 1024);

                    string modelRaw = "";
                    long ctxUsed = 0;
                    int lastStep = 0;
                    int tps = 0;
                    double lat = 0;
                    string lastTool = "";
                    DateTime prevTs = DateTime.MinValue;
                    bool runningStatus = false;
                    bool exhausted = false;

                    int total = lines.Length;
                    for (int i = 0; i < total; i++)
                    {
                        Dictionary<string, object> rec = null;
                        try { rec = _json.Deserialize<Dictionary<string, object>>(lines[i]); } catch { }
                        if (rec == null) continue;

                        object stepObj = GetObj(rec, "step_index");
                        if (stepObj != null)
                        {
                            int sIdx;
                            if (int.TryParse(Convert.ToString(stepObj, CultureInfo.InvariantCulture), out sIdx) && sIdx > lastStep)
                                lastStep = sIdx;
                        }

                        DateTime ts = DateTime.MinValue;
                        string createdStr = Convert.ToString(GetObj(rec, "created_at") ?? "");
                        if (!string.IsNullOrEmpty(createdStr))
                        {
                            DateTime.TryParse(createdStr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out ts);
                        }

                        string recType = Convert.ToString(GetObj(rec, "type") ?? "");
                        if (recType == "PLANNER_RESPONSE")
                        {
                            string m = Convert.ToString(GetObj(rec, "model") ?? "");
                            if (!string.IsNullOrEmpty(m)) modelRaw = m;

                            long inp = ToLong(GetObj(rec, "input_tokens"));
                            long cache = ToLong(GetObj(rec, "cache_read_tokens"));
                            long outTok = ToLong(GetObj(rec, "output_tokens"));
                            if (inp + cache > 0) ctxUsed = inp + cache;

                            IList calls = GetObj(rec, "tool_calls") as IList;
                            if (calls != null && calls.Count > 0)
                            {
                                Dictionary<string, object> lastCall = AsDict(calls[calls.Count - 1]);
                                if (lastCall != null)
                                {
                                    string tName = Convert.ToString(GetObj(lastCall, "name") ?? "");
                                    if (!string.IsNullOrEmpty(tName)) lastTool = tName;
                                }
                            }

                            if (ts != DateTime.MinValue && prevTs != DateTime.MinValue && ts > prevTs)
                            {
                                double dt = Math.Max(0.2, (ts - prevTs).TotalSeconds);
                                if (dt < 180.0)
                                {
                                    lat = Math.Round(dt, 1);
                                    if (outTok > 0) tps = (int)Math.Round(outTok / dt);
                                }
                            }
                        }

                        if (ts != DateTime.MinValue) prevTs = ts;

                        if (i >= total - 4)
                        {
                            string st = Convert.ToString(GetObj(rec, "status") ?? "");
                            if (i == total - 1 && (st == "RUNNING" || st == "PENDING" || st == "IN_PROGRESS"))
                            {
                                runningStatus = true;
                            }
                            if (recType != "USER_INPUT" && recType != "PLANNER_RESPONSE")
                            {
                                string errStr = Convert.ToString(GetObj(rec, "error") ?? "");
                                if (!string.IsNullOrEmpty(errStr) && QuotaRegex.IsMatch(errStr) && i == total - 1)
                                {
                                    exhausted = true;
                                }
                            }
                        }
                    }

                    bool recentWrite = ageSec <= 12.0;
                    string agStatus = exhausted ? "empty" : ((runningStatus || recentWrite) ? "working" : "idle");

                    bool activityChanged;
                    lock (_stateLock)
                    {
                        activityChanged = _snap.AgentStatus != agStatus;
                        _snap.FoundTranscript = true;
                        _snap.Model = FormatModelLabel(modelRaw);
                        _snap.ContextUsed = ctxUsed;
                        _snap.ContextLimit = 1000000;
                        _snap.Steps = lastStep + 1;
                        _snap.TokensPerSec = tps;
                        _snap.LatencySec = lat;
                        _snap.LastTool = lastTool;
                        _snap.QuotaExhausted = exhausted;
                        _snap.AgentStatus = agStatus;
                    }
                    if (activityChanged) Dispatcher.BeginInvoke((Action)RefreshUiFromState);
                }
                catch { }
                finally
                {
                    _transcriptInFlight = false;
                }
            });
        }

        private static string FindNewestTranscript()
        {
            string home = Config.GeminiHome;
            string[] roots = new[]
            {
                System.IO.Path.Combine(home, "antigravity", "brain"),
                System.IO.Path.Combine(home, "antigravity-ide", "brain"),
                System.IO.Path.Combine(home, "antigravity-cli", "brain")
            };

            string best = null;
            DateTime bestTime = DateTime.MinValue;

            foreach (string brain in roots)
            {
                if (!Directory.Exists(brain)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(brain); } catch { continue; }
                foreach (string d in dirs)
                {
                    string name = System.IO.Path.GetFileName(d);
                    // Only top-level parent conversation UUIDs (skip short/temp folders)
                    if (string.IsNullOrEmpty(name) || name.Length < 20) continue;
                    string cand = System.IO.Path.Combine(d, ".system_generated", "logs", "transcript.jsonl");
                    if (!File.Exists(cand)) continue;
                    try
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(cand);
                        if (wt > bestTime)
                        {
                            bestTime = wt;
                            best = cand;
                        }
                    }
                    catch { }
                }
            }
            return best;
        }

        private static string[] ReadTailLines(string path, int maxBytes)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len == 0) return new string[0];
                long start = Math.Max(0, len - maxBytes);
                int count = (int)(len - start);
                byte[] buf = new byte[count];
                fs.Seek(start, SeekOrigin.Begin);
                int read = 0;
                while (read < count)
                {
                    int n = fs.Read(buf, read, count - read);
                    if (n <= 0) break;
                    read += n;
                }
                string text = Encoding.UTF8.GetString(buf, 0, read);
                string[] raw = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (start > 0 && raw.Length > 1)
                {
                    string[] trimmed = new string[raw.Length - 1];
                    Array.Copy(raw, 1, trimmed, 0, trimmed.Length);
                    return trimmed;
                }
                return raw;
            }
        }

        private static string FormatModelLabel(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "GEMINI 4 CARBON";
            string low = raw.Trim().ToLowerInvariant();
            if (low.Contains("carbon")) return "GEMINI 4 CARBON";
            if (low.Contains("neon")) return "GEMINI 4 NEON";
            if (low.Contains("helium")) return "GEMINI HELIUM";
            if (low.Contains("hydrogen")) return "GEMINI 4 HYDROGEN";
            if (low.Contains("orchestrator")) return "ORCHESTRATOR";
            if (low.Contains("flash")) return "GEMINI FLASH";
            if (low.Contains("pro")) return "GEMINI PRO";
            string clean = Regex.Replace(raw.Trim(), @"^models/", "", RegexOptions.IgnoreCase).ToUpperInvariant();
            return clean.Length > 26 ? clean.Substring(0, 26) : clean;
        }

        private static Dictionary<string, object> AsDict(object o)
        {
            return o as Dictionary<string, object>;
        }

        private static object GetObj(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object val;
            return d.TryGetValue(key, out val) ? val : null;
        }

        private static long ToLong(object o)
        {
            if (o == null) return 0;
            long v;
            return long.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), out v) ? v : 0;
        }

        // -------------------------------------------------------------------
        // Entry Point
        // -------------------------------------------------------------------

        [STAThread]
        public static void Main(string[] args)
        {
            try { NativeMethods.SetProcessDPIAware(); } catch { }

            bool isDump = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--dump-preview") { isDump = true; break; }
                }
            }

            Mutex singleMutex = null;
            if (!isDump)
            {
                bool createdNew;
#if OFFLINE_MODE
                singleMutex = new Mutex(true, "Local\\AntigravityHakimiDesktopPet_Offline_v1", out createdNew);
#else
                singleMutex = new Mutex(true, "Local\\AntigravityHakimiDesktopPet_v1", out createdNew);
#endif
                if (!createdNew)
                {
                    return;
                }
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                PetWindow win = new PetWindow(args);
                app.Run(win);
            }
            finally
            {
                if (singleMutex != null)
                {
                    try { singleMutex.ReleaseMutex(); singleMutex.Dispose(); } catch { }
                }
            }
        }
    }
}
