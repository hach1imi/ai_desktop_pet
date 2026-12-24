using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using System.Windows.Media.Effects;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        private const string Jade = "#75EBD2", Iris = "#C2A9FF";
        private static readonly Dictionary<string,string[]> DragonLines = new Dictionary<string,string[]> {
            {"fond",new[]{"摸到龙角啦，星星也跟着亮了一下。","靠近点，分你一小片星光。","再摸两下，尾巴就藏不住了……"}},
            {"shy",new[]{"呜哇——角、角很敏感的啦！","别一直戳龙角呀，星星都要掉下来了……","好痒好痒，尾巴快藏不住了啦！","再、再摸龙角，我就用翅膀遮脸了哦！"}},
            {"cheer",new[]{"合上小电脑，送你一颗金星！","伸伸翅膀，陪我看一会儿星星吧。"}},
            {"happy",new[]{"星星收好啦，今天一起做点什么？","摸角可以，别碰掉我的星星哦。","哈基米管小鱼干，我管星星。","下一座存档点，会藏在哪里呢？"}},
            {"working",new[]{"正在写代码，尾巴借我当个支架。","键盘有点小，龙爪刚刚好。","小鱼干归她，这颗星星留给你。","嘘，灵感刚刚落在龙角上。"}},
            {"hungry",new[]{"星光快见底啦，留一点给最后一关。","电量有限，摸头不限。"}},
            {"lowIdle",new[]{"我抱着星星眯一会儿，有事就叫我……","尾巴借你当毯子，星星得留给我。","还剩一点星光，够做个好梦了……"}},
            {"aba",new[]{"阿巴阿巴……我刚刚数到第几颗星了？","脑袋空空……尾巴还在上班……","最后一颗星星……被我当枕头了……"}},
            {"empty",new[]{"星星睡着了，等额度重置再叫醒我吧。","让我靠着尾巴打个盹……"}}
        };
        private int FocusedIndex
        {
            get
            {
                if (_showcase) return _demoFocus;
                if (_settings.ActivePet == 2 && IsQwenVisible) return 2;
                if (_settings.ActivePet == 1) return 1;
                return 0;
            }
        }
        private Dictionary<string,string[]> Lines
        {
            get
            {
                int idx = FocusedIndex;
                return idx == 2 ? QwenLines : (idx == 1 ? DragonLines : Quips);
            }
        }
        private readonly Dictionary<string,BitmapSource> _art = new Dictionary<string,BitmapSource>();
        private Image _dragon;
        private Grid _dragonHost;
        private FrameworkElement _bowl, _star;
        private TextBlock _starText, _dragonMark, _starTagText;
        private Border _starLiquid, _starTagBorder;
        private readonly List<UIElement> _jarStars = new List<UIElement>();
        private readonly TranslateTransform _jarFloat = new TranslateTransform();
        private readonly ScaleTransform _starScale = new ScaleTransform(1, 1, 49, 58);
        private int _lastStarRenderKey = -999;
        private TranslateTransform _drift = new TranslateTransform();
        private ScaleTransform _bounce = new ScaleTransform(1,1,93,161);
        private Canvas _dragonFx;
        private Border _switch;
        private string _dragonMood = "";
        private readonly TextBlock[] _tileLabels = new TextBlock[3];
        private readonly TextBlock[] _rowLabels = new TextBlock[3];
        private readonly Meter[] _meters = {new Meter(),new Meter(),new Meter(),new Meter(),new Meter(),new Meter()};
        private readonly Border[] _panes = new Border[3];
        private ColumnDefinition _qwenPaneCol;
        private readonly TextBlock[] _indicators = new TextBlock[3];
        private readonly TextBlock[] _tags = new TextBlock[3];
        private readonly Grid[] _slots = new Grid[3];
        private sealed class Meter { public TextBlock Value,Reset; public Border Fill; public Grid Track; }
        private static TextBlock Label(string s,double size,string color,bool bold)
        {
            return new TextBlock {Text=s,FontSize=size,Foreground=BrushOf(color),FontWeight=bold?FontWeights.Bold:FontWeights.Normal,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        private static string Pct(int n) {return n<0 ? "—" : n.ToString()+"%";}
        private static int MinLeft(int x,int y) {return x<0 ? y : y<0 ? x : Math.Min(x,y);}
        private static string Iso(DateTime dt) {return dt==DateTime.MinValue ? "" : dt.ToString("o");}
        private static string CompactTime(string iso)
        {
            DateTime dt;
            if(!DateTime.TryParse(iso,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out dt)) return "";
            TimeSpan delta = dt-DateTime.UtcNow;
            if(delta.TotalMinutes<=0) return "待更新";
            if(delta.TotalDays>=1) return delta.Days+"天"+delta.Hours+"时";
            return delta.Hours+"时"+delta.Minutes.ToString("00")+"分";
        }

        private FrameworkElement MakeMeter(int n)
        {
            var meter = _meters[n];
            var row = new StackPanel { Margin=new Thickness(0,4,0,0) };
            var top = new DockPanel();
            string lbl = n==4 ? "上下文" : n==5 ? "奶茶" : (n%2==0?"5 小时":"每周");
            var name = Label(lbl,10,"#C5C2DD",false);
            name.Width=37;
            top.Children.Add(name);
            meter.Value=Label("—",11.5,"#FAFAFF",true);
            top.Children.Add(meter.Value);
            meter.Reset=Label("",9.7,"#B9B5D0",false);
            meter.Reset.HorizontalAlignment=HorizontalAlignment.Right;
            top.Children.Add(meter.Reset);
            row.Children.Add(top);
            meter.Track=new Grid {Height=4,Margin=new Thickness(0,3,0,0)};
            meter.Track.Children.Add(new Border {Background=BrushOf("#23FFFFFF"),CornerRadius=new CornerRadius(2)});
            meter.Fill=new Border {CornerRadius=new CornerRadius(2),RenderTransform=new ScaleTransform(0,1)};
            meter.Track.Children.Add(meter.Fill);
            row.Children.Add(meter.Track);
            return row;
        }
        private void SetMeter(int index,int value,string reset)
        {
            Meter m = _meters[index];
            m.Value.Text=Pct(value);
            m.Reset.Text=CompactTime(reset);
            var track=(StackPanel)m.Track.Parent;
            DateTime when;
            string note=DateTime.TryParse(reset,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,out when) ?
                "  ·  "+when.ToLocalTime().ToString("MM/dd HH:mm")+" 重置" : "";
            track.ToolTip=(value<0?"等待新额度记录":"剩余 "+Pct(value))+note;
            var brush=value<=Config.QuotaWarningPercent ? new LinearGradientBrush(Hex("#FF786A"),Hex("#FFBC68"),0) :
                index<2 ? new LinearGradientBrush(Hex("#997AFF"),Hex("#DBB9FF"),0) :
                new LinearGradientBrush(Hex("#37C1C4"),Hex("#96F7D8"),0);
            brush.Freeze();
            m.Fill.Background=brush;
            ((ScaleTransform)m.Fill.RenderTransform).ScaleX=Math.Max(0,Math.Min(1,value/100.0));
        }
        private void SetQwenMeter(int index,string valText,string rightText,double fillRatio,bool warm)
        {
            Meter m = _meters[index];
            m.Value.Text = valText;
            m.Reset.Text = rightText;
            var brush = warm
                ? new LinearGradientBrush(Hex("#F4B24A"), Hex("#FFE59A"), 0)
                : new LinearGradientBrush(Hex("#4E92F8"), Hex("#A8D8FF"), 0);
            brush.Freeze();
            m.Fill.Background = brush;
            ((ScaleTransform)m.Fill.RenderTransform).ScaleX = Math.Max(0, Math.Min(1, fillRatio));
        }

        private FrameworkElement BuildTop()
        {
            var stack = new StackPanel();
            var tools = new DockPanel {Margin=new Thickness(0,0,0,7)};
            var actions = new StackPanel {Orientation=Orientation.Horizontal};
            DockPanel.SetDock(actions,Dock.Right);
            tools.Children.Add(actions);
            tools.Children.Add(Label("剩余额度   /   距重置",11,"#C6C2DA",true));
            _switch=MakeMiniChip("双人","点击循环切换：自动(双人/起Qwen自动三人) → 常驻三人 → 单人");
            _switch.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;CycleDisplayMode();};
            actions.Children.Add(_switch);
            var refresh=MakeMiniChip("刷新","刷新 Gemini 额度、Codex 用量与本地 Qwen 状态");
            refresh.Margin=new Thickness(5,0,5,0);
            refresh.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;RefreshBoth();};
            actions.Children.Add(refresh);
            var pin=MakeMiniChip(_settings.HudPinned?"已固定":"悬停","切换常驻 / 悬停查看");
            _pinBtnText=(TextBlock)pin.Child;
            pin.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;ToggleHudPin();};
            actions.Children.Add(pin);
            stack.Children.Add(tools);
            var grid = new Grid();
            for(int i=0;i<3;i++)
            {
                int petIdx = i;
                var colDef = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) };
                if (i == 2) _qwenPaneCol = colDef;
                grid.ColumnDefinitions.Add(colDef);
                string titleStr = i==0 ? "Gemini" : i==1 ? "GPT · Codex" : "Qwen · 本地";
                string accent = i==0 ? Iris : i==1 ? Jade : Azure;
                Thickness m = i==0 ? new Thickness(0,0,3,0) : i==1 ? new Thickness(3,0,3,0) : new Thickness(3,0,0,0);
                var pane=new Border {Padding=new Thickness(9,6,9,9),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11),
                    Margin=m,Cursor=Cursors.Hand};
                _panes[i]=pane;
                var content=new StackPanel();
                var title=new DockPanel();
                title.Children.Add(Label(titleStr,11.5,accent,true));
                _indicators[i]=Label(i==2?"待命":"同步中",9.5,"#C2BFD3",false);
                _indicators[i].HorizontalAlignment=HorizontalAlignment.Right;
                title.Children.Add(_indicators[i]);
                content.Children.Add(title);
                content.Children.Add(MakeMeter(i*2));
                content.Children.Add(MakeMeter(i*2+1));
                pane.Child=content;
                pane.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;SelectPetIndex(petIdx);};
                Grid.SetColumn(pane,i);
                grid.Children.Add(pane);
            }
            stack.Children.Add(grid);
            return stack;
        }

        private void SelectPet(bool dragon)
        {
            SelectPetIndex(dragon ? 1 : 0);
        }
        private void SelectPetIndex(int index)
        {
            if(_showcase) { _demoFocus=index; ArrangePets(); RefreshUiFromState(); return; }
            if (index == 2 && !IsQwenVisible) index = 0;
            if (_settings.ActivePet != index)
            {
                _settings.ActivePet = index;
                _settings.Dragon = (index == 1);
                _spokenMood = "";
                ArrangePets();
                SaveSettings();
            }
            RefreshUiFromState();
        }
        private void TogglePair()
        {
            CycleDisplayMode();
        }
        private void CycleDisplayMode()
        {
            if(_showcase) SelectMode("live");
            double right=Left+ActualWidth, bottom=Top+ActualHeight;
            if (_settings.Pair && !IsQwenVisible)
            {
                // Duo -> Trio (summon Qwen!)
                _settings.QwenShow = "always";
                _settings.Pair = true;
            }
            else if (_settings.Pair && IsQwenVisible)
            {
                // Trio -> Solo
                _settings.Pair = false;
            }
            else
            {
                // Solo -> Auto Duo (automatically expands to Trio whenever Qwen starts!)
                _settings.Pair = true;
                _settings.QwenShow = "auto";
                if (!IsQwenVisible && _settings.ActivePet == 2)
                {
                    _settings.ActivePet = 0;
                    _settings.Dragon = false;
                }
            }
            ArrangePets();
            RefreshUiFromState();
            UpdateLayout();
            Left=right-ActualWidth;
            Top=bottom-ActualHeight;
            ClampToDesktop();
            SaveSettings();
        }
        private void ArrangePets()
        {
            _wishAt=-100;
            _wishTaps=0;
            bool pair = DisplayPair;
            bool showQwen = IsQwenVisible;
            bool trio = pair && showQwen;
            int activeIdx = FocusedIndex;

            ((TextBlock)_switch.Child).Text = !pair ? "单人" : (trio ? "三人" : "双人");
            _hudCard.Width = !pair ? 310 : (trio ? 598 : 508);

            // Top HUD 3rd pane (Qwen) column collapses completely to 0 when Qwen is not visible
            if (_qwenPaneCol != null)
            {
                _qwenPaneCol.Width = showQwen ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                _panes[2].Visibility = showQwen ? Visibility.Visible : Visibility.Collapsed;
                _panes[1].Margin = showQwen ? new Thickness(3,0,3,0) : new Thickness(3,0,0,0);
            }

            // Rations visibility & placement
            _bowl.Visibility = pair || activeIdx == 0 ? Visibility.Visible : Visibility.Collapsed;
            PositionJar(false);
            _teaCup.Visibility = trio || (!pair && activeIdx == 2) ? Visibility.Visible : Visibility.Collapsed;

            Grid.SetColumn(_bowl, 0);
            Grid.SetColumn(_teaCup, pair ? 5 : 0);

            _bowl.Margin = new Thickness(0, 0, trio ? -20 : (pair ? -26 : -6), pair ? 7 : 12);
            _teaCup.Margin = trio ? new Thickness(-14, 0, 0, 7) : new Thickness(0, 0, -4, 12);

            PositionBubble();

            for(int i=0;i<3;i++)
            {
                bool active = (activeIdx == i);
                bool vis = (i < 2 ? (pair || active) : (showQwen && (pair || active)));
                _slots[i].Visibility = vis ? Visibility.Visible : Visibility.Collapsed;
                _slots[i].Width = trio ? 156 : (pair ? 176 : 186);
                _slots[i].Height = pair ? 222 : 194;
                var art = (Viewbox)_slots[i].Children[0];
                art.Height = 194;
                // The width-constrained trio leaves extra space above the nameplate.
                art.Margin = new Thickness(0, trio ? 14 : (pair ? 4 : 0), 0, 0);
                ((Border)_tags[i].Parent).Visibility = pair ? Visibility.Visible : Visibility.Collapsed;

                string activeBg = i==0 ? "#30294E" : i==1 ? "#163639" : "#152B49";
                string activeBd = i==0 ? "#AC91FA" : i==1 ? "#60D7BD" : "#6EB8FF";
                _panes[i].Background = BrushOf(active ? activeBg : "#211F35");
                _panes[i].BorderBrush = BrushOf(active ? activeBd : "#423D5C");
            }
            // Keep badges clear of ears, horns and beret.
            _sparkBadge.Margin = _angerBadge.Margin = new Thickness(0, 2, 4, 0);
            _dragonMark.Margin = _qwenMark.Margin = new Thickness(0, 3, 4, 0);
            _modelNameText.Foreground = BrushOf(activeIdx==2 ? Azure : (activeIdx==1 ? Jade : Iris));
            _ctxBarFill.Background = activeIdx==2
                ? new LinearGradientBrush(Hex("#4D8FF8"), Hex(PorcelainGold), 0)
                : new LinearGradientBrush(Hex(activeIdx==1 ? "#41B4C8" : "#9979FF"), Hex(activeIdx==1 ? Jade : "#89D3FF"), 0);
            ApplySplitLayout();
        }
        private void PositionBubble()
        {
            if (IsSplitActive)
            {
                _speechTail.Margin = new Thickness(0, -1, 0, 0);
                _bubbleShift.X = 0;
                SyncSplitBubbles();
                return;
            }
            int speaker = _extraSpeaker < 0 ? FocusedIndex : _extraSpeaker;
            bool pair = DisplayPair;
            _speechTail.Margin = new Thickness(pair ? 0 : 82, -1, 0, 0);
            _bubbleShift.X = !pair ? 0 : IsQwenVisible ? (speaker-1)*156 : (speaker==1 ? 88 : -88);
        }

        // Float a miniature of the real jar in the gap without adding a grid column.
        private void PositionJar(bool peek)
        {
            if (IsSplitActive)
            {
                _jarPeeking = false;
                _star.Visibility = Visibility.Visible;
                _star.RenderTransform = Transform.Identity;
                _star.Margin = new Thickness(-14, 0, 0, 7);
                return;
            }
            bool pair=DisplayPair, trio=pair && IsQwenVisible;
            peek = peek && trio;
            _jarPeeking = peek;
            _star.Visibility = (peek || (pair ? !trio : FocusedIndex==1)) ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(_star, peek ? 1 : pair ? 4 : 0);
            Grid.SetColumnSpan(_star, peek ? 2 : 1);
            Panel.SetZIndex(_star, peek ? 10 : 0);
            _star.Margin = peek ? new Thickness(0,0,0,35) : pair ? new Thickness(-18,0,0,7) : new Thickness(0);
            _star.RenderTransformOrigin = new Point(.5,1);
            _star.RenderTransform = peek ? _peekScale : Transform.Identity;
        }
        private readonly ScaleTransform _peekScale = new ScaleTransform(.52,.52);
        private bool _jarPeeking;

        private void Watch(UIElement el)
        {
            el.MouseEnter+=(s,e)=>{_isHoveringActor=true; UpdateHudVisibility();};
            el.MouseLeave+=(s,e)=>{_isHoveringActor=false;_hoverLeaveAt=DateTime.UtcNow;};
        }
        private FrameworkElement MakeSlot(int n, Grid actor)
        {
            var slot = new Grid { Height=194 };
            _slots[n]=slot;
            var box = new Viewbox {Child=actor,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top};
            slot.Children.Add(box);
            var tag=MakeMiniChip("",
#if OFFLINE_MODE
                "点击互动 · 按住拖动");
#else
                "点击收起或固定面板");
#endif
            tag.VerticalAlignment=VerticalAlignment.Bottom;
            tag.HorizontalAlignment=HorizontalAlignment.Center;
            tag.Background=BrushOf("#F01B192D");
            tag.BorderBrush=BrushOf(n==0?"#8D78BE":n==1?"#448E86":"#5894D8");
            tag.Padding=new Thickness(10,2,10,3);
            tag.Margin=new Thickness(0,0,0,7);
            tag.CornerRadius=new CornerRadius(12);
            _tags[n]=(TextBlock)tag.Child;
            _tags[n].Foreground=BrushOf(n==0?Iris:n==1?Jade:Azure);
            _tags[n].FontSize=11;
            _tags[n].FontWeight=FontWeights.SemiBold;
            // A nameplate is also the prop shortcut when the jar is hidden in trio mode.
            AttachDragAndClick(tag,n==1?"star":n==2?"tea":"bowl");
#if OFFLINE_MODE
            if(n==1) tag.ToolTip="连点三次向 Astra 许愿 · 按住拖动";
#else
            if(n==1) tag.ToolTip="点击切换面板，连点三次向 Astra 许愿";
#endif
            Watch(tag);
            slot.Children.Add(tag);
            return slot;
        }
        private FrameworkElement StarDial()
        {
            var wrap = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
#if OFFLINE_MODE
                ToolTip = "星晶许愿瓶 · 连点三次向 Astra 许愿 · 按住拖动"
#else
                ToolTip = "星晶许愿瓶 · 点击切换面板，连点三次向 Astra 许愿"
#endif
            };

            var c = new Canvas
            {
                Width = 98,
                Height = 104,
                RenderTransform = _starScale,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.54
                }
            };

            // Soft ground shadow
            var sh = new Ellipse { Width = 64, Height = 10, Fill = BrushOf("#70060412") };
            Canvas.SetLeft(sh, 17);
            Canvas.SetTop(sh, 91);
            c.Children.Add(sh);

            // Decorative antique-gold mini dragon-wing clasps embracing the crystal jar
            var wingBrush = new LinearGradientBrush(Hex("#FFF0B8"), Hex("#C8923A"), 90.0);
            wingBrush.Freeze();
            var wingStroke = BrushOf("#5A3C18");
            var leftWing = new Path
            {
                Data = Geometry.Parse("M 24,58 C 11,50 7,61 12,68 C 8,70 11,78 21,76 C 17,81 21,85 28,81 Z"),
                Fill = wingBrush, Stroke = wingStroke, StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round
            };
            var rightWing = new Path
            {
                Data = Geometry.Parse("M 74,58 C 87,50 91,61 86,68 C 90,70 87,78 77,76 C 81,81 77,85 70,81 Z"),
                Fill = wingBrush, Stroke = wingStroke, StrokeThickness = 1.1, StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(leftWing);
            c.Children.Add(rightWing);

            // Faceted translucent star-crystal wish jar body
            var jarClip = new Border
            {
                Width = 54,
                Height = 60,
                CornerRadius = new CornerRadius(15, 15, 22, 22),
                Background = new LinearGradientBrush(Hex("#D4182040"), Hex("#E610152B"), 90.0),
                BorderBrush = BrushOf("#9BECE0"),
                BorderThickness = new Thickness(1.8),
                ClipToBounds = true
            };
            var jarInner = new Grid();

            // Dynamic stardust nebula liquid fill anchored to bottom
            _starLiquid = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 36,
                Background = new LinearGradientBrush(Hex("#75EBD2"), Hex("#1E5968"), 90.0)
            };
            jarInner.Children.Add(_starLiquid);

            // Floating luminous 4-pointed crystal stars inside the jar
            var starsLayer = new Canvas { Width = 50, Height = 56, IsHitTestVisible = false, RenderTransform = _jarFloat };
            double[,] starPts = new double[,]
            {
                { 10, 38, 11 }, { 25, 41, 13 }, { 37, 36, 10 },
                { 15, 25, 12 }, { 31, 24, 11 }, { 21, 13, 13 }, { 34, 12, 9 }
            };
            string[] starFills = { "#C9FFF6", "#FFE9A3", "#E6D6FF", "#FFE9A3", "#A8F5E6", "#FFF5C8", "#D9C6FF" };
            string[] starEdges = { "#2994A6", "#B67C2E", "#7E5EB5", "#B67C2E", "#2A8E9E", "#BA8232", "#7E5EB5" };
            _jarStars.Clear();
            for (int i = 0; i < starPts.GetLength(0); i++)
            {
                double sz = starPts[i, 2];
                var starPath = new Path
                {
                    Data = Geometry.Parse("M 10,0 Q 11,8 19,10 Q 11,12 10,20 Q 8,12 1,10 Q 8,8 10,0 Z"),
                    Width = sz, Height = sz, Stretch = Stretch.Uniform,
                    Fill = BrushOf(starFills[i]), Stroke = BrushOf(starEdges[i]), StrokeThickness = 0.8
                };
                Canvas.SetLeft(starPath, starPts[i, 0]);
                Canvas.SetTop(starPath, starPts[i, 1]);
                starsLayer.Children.Add(starPath);
                _jarStars.Add(starPath);
            }
            jarInner.Children.Add(starsLayer);

            // Subtle glass specular gleam on the left curve
            var gleam = new Border
            {
                Width = 6, Height = 34, CornerRadius = new CornerRadius(3),
                Background = BrushOf("#36FFFFFF"),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(5, 8, 0, 0),
                IsHitTestVisible = false
            };
            jarInner.Children.Add(gleam);

            // Crisp percentage readout centered inside the jar
            _starText = new TextBlock
            {
                Text = "—",
                FontSize = 14,
                FontWeight = FontWeights.ExtraBold,
                Foreground = BrushOf("#FFFDF4"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Effect = new DropShadowEffect { Color = Hex("#090C1E"), BlurRadius = 5, ShadowDepth = 1, Opacity = 0.95 }
            };
            jarInner.Children.Add(_starText);
            jarClip.Child = jarInner;
            Canvas.SetLeft(jarClip, 22);
            Canvas.SetTop(jarClip, 33);
            c.Children.Add(jarClip);

            // Gilded neck collar & glass rim
            var neck = new Border
            {
                Width = 30, Height = 10, CornerRadius = new CornerRadius(4),
                Background = wingBrush, BorderBrush = wingStroke, BorderThickness = new Thickness(1.2)
            };
            Canvas.SetLeft(neck, 34);
            Canvas.SetTop(neck, 25);
            c.Children.Add(neck);

            // Cork stopper & golden crescent finial on top
            var cork = new Border
            {
                Width = 20, Height = 9, CornerRadius = new CornerRadius(4, 4, 2, 2),
                Background = new LinearGradientBrush(Hex("#E8C58E"), Hex("#A87946"), 90.0),
                BorderBrush = wingStroke, BorderThickness = new Thickness(1)
            };
            Canvas.SetLeft(cork, 39);
            Canvas.SetTop(cork, 18);
            c.Children.Add(cork);

            var finial = new Path
            {
                Data = Geometry.Parse("M 49,4 C 43,4 39,9 41,15 C 43,19 50,20 55,17 C 49,17 46,13 47,9 C 48,6 50,5 53,5 C 51,4 50,4 49,4 Z"),
                Fill = BrushOf("#FFF1B5"), Stroke = BrushOf("#8D5D1E"), StrokeThickness = 1.0, StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(finial);

            // Tiny glowing star charm hanging from the gilded collar
            var charm = new Path
            {
                Data = Geometry.Parse("M 49,29 Q 50,33 54,34 Q 50,35 49,39 Q 48,35 44,34 Q 48,33 49,29 Z"),
                Fill = BrushOf("#C5FFF9"), Stroke = BrushOf("#2A8E9E"), StrokeThickness = 0.9
            };
            c.Children.Add(charm);

            wrap.Children.Add(c);

            _starTagBorder = MakeMiniChip("星晶瓶", wrap.ToolTip.ToString());
            _starTagBorder.Background = BrushOf("#F015172A");
            _starTagBorder.BorderBrush = BrushOf("#558CE8DA");
            _starTagBorder.HorizontalAlignment = HorizontalAlignment.Center;
            _starTagBorder.Margin = new Thickness(0, -2, 0, 0);
            _starTagText = (TextBlock)_starTagBorder.Child;
            _starTagText.Foreground = BrushOf(Jade);
            wrap.Children.Add(_starTagBorder);

            AttachDragAndClick(wrap, "star");
            Watch(wrap);
            return wrap;
        }

        private void RenderStarJar(int stars)
        {
            _starText.Text = Pct(stars);
            int clamped = Math.Max(0, Math.Min(100, stars));
            int renderKey = stars < 0 ? -1 : clamped;
            if (renderKey == _lastStarRenderKey) return;
            _lastStarRenderKey = renderKey;

            if (stars < 0)
            {
                _starLiquid.Height = 10;
                _starLiquid.Background = new LinearGradientBrush(Hex("#443D66"), Hex("#201E38"), 90.0);
                foreach (var s in _jarStars) s.Opacity = 0.16;
                _starTagText.Text = "待同步";
                _starTagText.Foreground = BrushOf(Iris);
                return;
            }

            bool low = clamped <= Config.QuotaWarningPercent;
            _starLiquid.Height = clamped == 0 ? 4 : Math.Max(10, 48.0 * clamped / 100.0);
            _starLiquid.Background = clamped == 0
                ? new LinearGradientBrush(Hex("#3A3656"), Hex("#1E1C33"), 90.0)
                : low
                    ? new LinearGradientBrush(Hex("#FFCC78"), Hex("#C84E5A"), 90.0)
                    : new LinearGradientBrush(Hex("#75EBD2"), Hex("#1E5B6B"), 90.0);

            int lit = clamped == 0 ? 0 : Math.Min(_jarStars.Count, (int)Math.Ceiling(clamped * _jarStars.Count / 100.0));
            for (int i = 0; i < _jarStars.Count; i++)
            {
                _jarStars[i].Opacity = i < lit ? 0.96 : 0.08;
            }

            if (clamped == 0)
            {
                _starTagText.Text = "星光耗尽";
                _starTagText.Foreground = BrushOf("#FF8A80");
            }
            else if (low)
            {
                _starTagText.Text = "星光告急";
                _starTagText.Foreground = BrushOf("#FFCC78");
            }
            else
            {
                _starTagText.Text = "星晶瓶";
                _starTagText.Foreground = BrushOf(Jade);
            }
        }
        private Grid MakeDragon()
        {
            var host=new Grid {Width=186,Height=194,Cursor=Cursors.Hand,
#if OFFLINE_MODE
                ToolTip="Astra · 左键摸头互动 · 按住拖动 · 右键打开菜单"};
#else
                ToolTip="Astra · 点我查看 Codex 详情，按住拖动"};
#endif
            var transforms=new TransformGroup();
            transforms.Children.Add(_bounce);
            transforms.Children.Add(_acts[1].Lean);
            transforms.Children.Add(_drift);
            _dragon=new Image { Width=184, Height=184,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Top,
                RenderTransform=transforms,Effect=new DropShadowEffect {Color=Hex("#080518"),BlurRadius=14,ShadowDepth=4,Opacity=0.52}};
            RenderOptions.SetBitmapScalingMode(_dragon,BitmapScalingMode.HighQuality);
            host.Children.Add(_dragon);
            _dragonMark=Label("✦",20,Jade,true);
            _dragonMark.HorizontalAlignment=HorizontalAlignment.Right;
            _dragonMark.VerticalAlignment=VerticalAlignment.Top;
            _dragonMark.Margin=new Thickness(0,16,20,0);
            _dragonMark.IsHitTestVisible=false;
            host.Children.Add(_dragonMark);
            _dragonFx=new Canvas {Width=186,Height=194,IsHitTestVisible=false};
            host.Children.Add(_dragonFx);
            Watch(_dragon);
            AttachDragAndClick(_dragon,"dragon");
            return host;
        }

        private BitmapSource DecodeArt(string file)
        {
            try
            {
                using (var stream=System.IO.File.OpenRead(System.IO.Path.Combine(_spritesDir,file)))
                {
                    var bitmap=new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption=BitmapCacheOption.OnLoad;
                    bitmap.DecodePixelHeight=576;
                    bitmap.StreamSource=stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    return bitmap;
                }
            }
            catch (System.IO.IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (FormatException) { return null; }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }

        private readonly HashSet<string> _missingArt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private BitmapSource TryArt(string file)
        {
            BitmapSource sprite;
            if (_art.TryGetValue(file, out sprite)) return sprite;
            if (_missingArt.Contains(file)) return null;
            sprite = DecodeArt(file);
            if (sprite == null)
            {
                _missingArt.Add(file);
                string opposite = file.EndsWith("_look_left.png", StringComparison.OrdinalIgnoreCase)
                    ? file.Substring(0, file.Length - "_look_left.png".Length) + "_look_right.png"
                    : file.EndsWith("_look_right.png", StringComparison.OrdinalIgnoreCase)
                        ? file.Substring(0, file.Length - "_look_right.png".Length) + "_look_left.png"
                        : null;
                if (opposite != null)
                {
                    BitmapSource src = TryArt(opposite);
                    if (src != null)
                    {
                        var tb = new TransformedBitmap(src, new ScaleTransform(-1, 1));
                        tb.Freeze();
                        _missingArt.Remove(file);
                        _art[file] = tb;
                        return tb;
                    }
                }
                return null;
            }
            _art[file] = sprite;
            return sprite;
        }

        private void LoadArt(Image image,string file)
        {
            BitmapSource sprite = TryArt(file);
            if (sprite == null) return;
            if (image.Source != sprite) image.Source = sprite;
        }

        // Avoid decoding several large PNGs on the UI thread at the first group action.
        // The worker only produces frozen bitmaps. The cache belongs to the dispatcher.
        private void WarmArt()
        {
            var pending=new List<string>();
            var queued=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i=0;i<PetFiles.Length;i++)
            {
                foreach (var pose in new[]{"happy","fond","look_left","look_right","cheer","empty","working","aba","hiss","shy","huff"})
                {
                    if ((i==0 && pose=="look_left") || (i==2 && pose=="look_right")) continue;
                    if (i==2 && pose=="aba") continue;
                    if ((pose=="hiss" && i!=0) || (pose=="shy" && i!=1) || (pose=="huff" && i!=2)) continue;
                    string name=PetFiles[i]+(i==0 && pose=="working" ? "antigravity" : pose)+".png";
                    if (!_art.ContainsKey(name) && queued.Add(name)) pending.Add(name);
                }
            }
            // Also warm optional blink, loop (*_f2.png), and transition (*_t_*.png) frames.
            try
            {
                foreach (string full in System.IO.Directory.GetFiles(_spritesDir, "*.png"))
                {
                    string name = System.IO.Path.GetFileName(full);
                    bool isPet = name.StartsWith("hakimi_", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("astra_", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("qwen_", StringComparison.OrdinalIgnoreCase);
                    if (isPet && !_art.ContainsKey(name) && queued.Add(name)) pending.Add(name);
                }
            }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                foreach (string entry in pending)
                {
                    if (Dispatcher.HasShutdownStarted) return;
                    string name=entry;
                    var sprite=DecodeArt(name);
                    if (sprite==null) continue;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                        (Action)(() => { if (!_art.ContainsKey(name)) _art[name]=sprite; }));
                }
            });
        }
        private string _spokenMood="";
        private string SpeechMood
        {
            get
            {
                int idx = FocusedIndex;
                return idx == 2 ? _qwenMood : (idx == 1 ? _dragonMood : _currentMood);
            }
        }
        private void ClampToDesktop()
        {
            UpdateLayout();
            foreach(Forms.Screen sc in Forms.Screen.AllScreens)
            {
                Rect a=GetMonitorWorkAreaDip(sc);
                if(!a.Contains(new Point(Left+ActualWidth/2,Top+Math.Min(ActualHeight/2,150)))) continue;
                Left=Math.Max(a.Left,Math.Min(Left,a.Right-ActualWidth));
                Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-ActualHeight));
                return;
            }
            PlaceAtBottomRight();
        }
    }
}
