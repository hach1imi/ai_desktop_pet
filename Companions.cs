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
        private TextBlock _starText, _dragonMark;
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
            _star.Visibility = (pair && !trio) || (!pair && activeIdx == 1) ? Visibility.Visible : Visibility.Collapsed;
            _teaCup.Visibility = trio || (!pair && activeIdx == 2) ? Visibility.Visible : Visibility.Collapsed;

            Grid.SetColumn(_bowl, 0);
            Grid.SetColumn(_star, pair ? 4 : 0);
            Grid.SetColumn(_teaCup, pair ? 5 : 0);

            _bowl.Margin = new Thickness(0, 0, trio ? -20 : (pair ? -26 : -6), pair ? 7 : 12);
            _star.Margin = pair ? new Thickness(-18, 0, 0, 7) : new Thickness(0);
            _teaCup.Margin = trio ? new Thickness(-14, 0, 0, 7) : new Thickness(0, 0, -4, 12);

            _speechTail.Margin = new Thickness(pair ? 0 : 82, -1, 0, 0);
            double bubbleShift = 0;
            if (trio) bubbleShift = activeIdx == 0 ? -156 : (activeIdx == 2 ? 156 : 0);
            else if (pair) bubbleShift = activeIdx == 1 ? 88 : -88;
            _bubbleHost.RenderTransform = new TranslateTransform(bubbleShift, 0);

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
        }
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
            var tag=MakeMiniChip("","点击收起或固定面板");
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
            AttachDragAndClick(tag,"bowl");
            Watch(tag);
            slot.Children.Add(tag);
            return slot;
        }
        private FrameworkElement StarDial()
        {
            var dial=new Grid {Width=116,Height=122,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.Hand,
                ToolTip="Codex 两档额度中的较低值 · 点击收起或固定面板"};
            var face=new Grid {Width=90,Height=90,Margin=new Thickness(0,0,0,18)};
            face.Children.Add(new Ellipse {Fill=new RadialGradientBrush(Hex("#21484C"),Hex("#171832")),Stroke=BrushOf("#83ECE0"),StrokeThickness=2});
            face.Children.Add(new Ellipse {Margin=new Thickness(6),Stroke=BrushOf("#68C9FBEB"),StrokeDashArray=new DoubleCollection{1,3}});
            var inner=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            var spark=Label("✦",18,"#FFE3A6",true);
            spark.HorizontalAlignment=HorizontalAlignment.Center;
            inner.Children.Add(spark);
            _starText=Label("—",18,Jade,true);
            inner.Children.Add(_starText);
            face.Children.Add(inner);
            dial.Children.Add(face);
            var tag=MakeMiniChip("星晶余量",dial.ToolTip.ToString());
            tag.Background=BrushOf("#F015172A");
            tag.VerticalAlignment=VerticalAlignment.Bottom;
            tag.HorizontalAlignment=HorizontalAlignment.Center;
            dial.Children.Add(tag);
            AttachDragAndClick(dial,"bowl");
            Watch(dial);
            return dial;
        }
        private Grid MakeDragon()
        {
            var host=new Grid {Width=186,Height=194,Cursor=Cursors.Hand,ToolTip="Astra · 点我查看 Codex 详情，按住拖动"};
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

        private void LoadArt(Image image,string file)
        {
            BitmapSource sprite;
            if (!_art.TryGetValue(file,out sprite))
            {
                sprite=DecodeArt(file);
                if (sprite==null) return;
                _art[file]=sprite;
            }
            if (image.Source!=sprite) image.Source=sprite;
        }

        // Avoid decoding several large PNGs on the UI thread at the first group action.
        // The worker only produces frozen bitmaps. The cache belongs to the dispatcher.
        private void WarmArt()
        {
            var pending=new List<string>();
            for (int i=0;i<PetFiles.Length;i++)
            {
                foreach (var pose in new[]{"happy","fond","look_left","look_right","cheer","empty","working","aba"})
                {
                    if ((i==0 && pose=="look_left") || (i==2 && pose=="look_right")) continue;
                    if (i==2 && pose=="aba") continue;
                    string name=PetFiles[i]+(i==0 && pose=="working" ? "antigravity" : pose)+".png";
                    if (!_art.ContainsKey(name)) pending.Add(name);
                }
            }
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
