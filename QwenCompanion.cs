using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        private const string Azure = "#7AC4FF";
        private const string PorcelainGold = "#FFE19C";

        private static readonly Dictionary<string, string[]> QwenLines = new Dictionary<string, string[]>
        {
            {"fond",new[]{"唔……这颗珍珠好嚼，准你再摸一下。","小声点，别让隔壁两只听见我吸奶茶。","扇子先搁下，喝一口再说。"}},
            {"huff",new[]{"哼，本小姐才不稀罕呢，全糖奶茶自己喝！","当着本小姐的面偏心隔壁，这笔账先记在折扇上。","摇扇降温中……某人眼里好像没有本小姐呢。","哼！再不来哄本小姐，下次代码审查可要加倍严厉了哦。"}},
            {"cheer",new[]{"啪！长卷收好，折扇开场。","笔搁下了，轮到本小姐请茶了！"}},
            {
                "happy", new[]
                {
                    "本小姐的账本摊好了，珍珠奶茶满杯，今天审哪段代码？",
                    Config.QwenDevice + " 无限续杯，才不像隔壁那两只天天数鱼干数星星呢~",
                    "摸头？哼，看在你准时投喂全糖奶茶的份上准你一下。",
                    "青花折扇一展，断网也能陪师父手撕一切硬活。"
                }
            },
            {
                "working", new[]
                {
                    "折扇生风，" + Config.QwenDevice + " 满载推演中——别催，好茶要慢火！",
                    "长卷已展开，本小姐正在替你逐行挑刺呢。",
                    "正在本地热锅猛烤 Token，这波一分钱额度都不花！"
                }
            },
            {
                "hungry", new[]
                {
                    "这本账本快写满啦，记得抽空 /compact 翻新页哦。",
                    "奶茶喝得有点猛，上下文快到顶啦，师父省着点塞~"
                }
            },
            {
                "empty", new[]
                {
                    "本地 Qwen 还没开炉呢，本小姐先摇扇小憩一会儿…",
                    Config.QwenStartHint + "，本小姐立刻满血登场。"
                }
            }
        };

        private sealed class QwenTelemetry
        {
            public bool Online = false;
            public bool Busy = false;
            public long CtxUsed = 0;
            public long CtxLimit = Config.QwenContextTokens;
            public long CacheTokens = 0;
            public long DecodedTokens = 0;
        }

        private readonly QwenTelemetry _qwen = new QwenTelemetry();
        private bool _lastAutoQwenOnline = false;

        private Image _qwenImage;
        private Grid _qwenHost;
        private FrameworkElement _teaCup;
        private TextBlock _qwenMark;
        private Canvas _qwenFx;
        private TranslateTransform _qwenDrift = new TranslateTransform();
        private ScaleTransform _qwenBounce = new ScaleTransform(1, 1, 93, 161);
        private string _qwenMood = "empty";

        // Porcelain Milk Tea Cup dynamic vector pieces
        private Border _teaLiquid;
        private TextBlock _teaPctText;
        private Border _teaTagBorder;
        private TextBlock _teaTagText;
        private readonly ScaleTransform _teaScale = new ScaleTransform(1, 1, 48, 58);
        private double _teaBaseHeight = 46;

        private bool IsQwenVisible
        {
            get
            {
#if OFFLINE_MODE
                return _showcase || _settings.QwenShow != "hidden";
#else
                if (_showcase || _settings.QwenShow == "always") return true;
                if (_settings.QwenShow == "hidden") return false;
                // Default "auto": automatically appears when local llama-server is online!
                return _qwen.Online;
#endif
            }
        }

        private Grid MakeQwenActor()
        {
            Grid host = new Grid
            {
                Width = 186,
                Height = 194,
                Background = null,
                Cursor = Cursors.Hand,
#if OFFLINE_MODE
                ToolTip = "千问大小姐 · 左键摸头互动 · 按住拖动 · 右键打开菜单"
#else
                ToolTip = "千问大小姐 · 点我查看 " + Config.QwenModel + " 详情，按住拖动"
#endif
            };

            // Clean DropShadowEffect on _qwenImage matches Astra & Hakimi floating style 1:1

            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_qwenBounce);
            tg.Children.Add(_acts[2].Lean);
            tg.Children.Add(_qwenDrift);

            _qwenImage = new Image
            {
                Width = 184,
                Height = 184,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransform = tg,
                Effect = new DropShadowEffect
                {
                    Color = Hex("#080518"),
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.55
                }
            };
            RenderOptions.SetBitmapScalingMode(_qwenImage, BitmapScalingMode.HighQuality);
            LoadArt(_qwenImage, "qwen_happy.png");
            host.Children.Add(_qwenImage);

            _qwenMark = Label("✦", 18, PorcelainGold, true);
            _qwenMark.HorizontalAlignment = HorizontalAlignment.Right;
            _qwenMark.VerticalAlignment = VerticalAlignment.Top;
            _qwenMark.Margin = new Thickness(0, 14, 18, 0);
            _qwenMark.IsHitTestVisible = false;
            host.Children.Add(_qwenMark);

            _qwenFx = new Canvas
            {
                Width = 186,
                Height = 194,
                IsHitTestVisible = false
            };
            host.Children.Add(_qwenFx);

            Watch(_qwenImage);
            AttachDragAndClick(_qwenImage, "qwen");
            return host;
        }

        private FrameworkElement MakeTeaCup()
        {
            StackPanel wrap = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 7),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
#if OFFLINE_MODE
                ToolTip = "手打烤珍珠奶茶杯 · 左键戳一下互动 · 按住拖动"
#else
                ToolTip = "本地全糖珍珠奶茶杯（无限续杯）· 点击收起或固定面板"
#endif
            };

            Canvas c = new Canvas
            {
                Width = 96,
                Height = 104,
                RenderTransform = _teaScale,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.56
                }
            };

            // Ground shadow
            Ellipse sh = new Ellipse { Width = 62, Height = 10, Fill = BrushOf("#70060412") };
            Canvas.SetLeft(sh, 17);
            Canvas.SetTop(sh, 91);
            c.Children.Add(sh);

            // Golden boba straw poking from lid
            System.Windows.Shapes.Path straw = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 51,32 L 58,9 L 64,10.5 L 57,32 Z"),
                Fill = new LinearGradientBrush(Hex("#FFE8A6"), Hex("#D69E3A"), 90.0),
                Stroke = BrushOf("#6E4A14"),
                StrokeThickness = 1.2,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(straw);

            // Cup translucent porcelain shell (clip group for milk tea + tapioca pearls)
            Border cupClip = new Border
            {
                Width = 52,
                Height = 58,
                CornerRadius = new CornerRadius(6, 6, 14, 14),
                Background = BrushOf("#CC19223B"),
                BorderBrush = BrushOf("#8EC8FF"),
                BorderThickness = new Thickness(1.8),
                ClipToBounds = true
            };
            Grid cupInner = new Grid();

            // Dynamic creamy milk-tea fill anchored to bottom
            _teaLiquid = new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Height = 46,
                Background = new LinearGradientBrush(Hex("#FFF2D4"), Hex("#D9A86C"), 90.0)
            };
            cupInner.Children.Add(_teaLiquid);

            // Cute dark glossy tapioca pearls at the bottom of the cup
            Canvas pearls = new Canvas { Width = 48, Height = 54, IsHitTestVisible = false };
            double[,] pearlPts = new double[,]
            {
                { 8, 42 }, { 16, 44 }, { 24, 42 }, { 32, 44 }, { 38, 41 },
                { 12, 36 }, { 21, 37 }, { 30, 36 }, { 26, 47 }, { 15, 48 }
            };
            for (int i = 0; i < pearlPts.GetLength(0); i++)
            {
                Ellipse boba = new Ellipse
                {
                    Width = 6.5,
                    Height = 6.5,
                    Fill = BrushOf("#362018"),
                    Stroke = BrushOf("#784E3A"),
                    StrokeThickness = 0.7
                };
                Canvas.SetLeft(boba, pearlPts[i, 0]);
                Canvas.SetTop(boba, pearlPts[i, 1]);
                pearls.Children.Add(boba);
            }
            cupInner.Children.Add(pearls);

            // Porcelain blue huiwen collar band near top of cup
            Border porcelainBand = new Border
            {
                Height = 6,
                VerticalAlignment = VerticalAlignment.Top,
                Background = BrushOf("#553864B8"),
                BorderBrush = BrushOf("#88FFE19C"),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            cupInner.Children.Add(porcelainBand);

            // Cup front status text
            _teaPctText = new TextBlock
            {
                Text = "∞",
                FontSize = 15,
                FontWeight = FontWeights.ExtraBold,
                Foreground = BrushOf("#251D3D"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -6, 0, 0)
            };
            cupInner.Children.Add(_teaPctText);

            cupClip.Child = cupInner;
            Canvas.SetLeft(cupClip, 22);
            Canvas.SetTop(cupClip, 34);
            c.Children.Add(cupClip);

            // Cup domed porcelain lid
            Border lid = new Border
            {
                Width = 60,
                Height = 11,
                CornerRadius = new CornerRadius(6, 6, 3, 3),
                Background = new LinearGradientBrush(Hex("#EEF6FF"), Hex("#9CC6FF"), 90.0),
                BorderBrush = BrushOf("#4B6BA8"),
                BorderThickness = new Thickness(1.5)
            };
            Canvas.SetLeft(lid, 18);
            Canvas.SetTop(lid, 26);
            c.Children.Add(lid);

            wrap.Children.Add(c);

            // Mini status pill under tea cup
            _teaTagBorder = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = BrushOf("#E8131B30"),
                BorderBrush = BrushOf("#667AC4FF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1.5, 7, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -2, 0, 0)
            };
            _teaTagText = new TextBlock
            {
                Text = "满杯奶茶",
                FontSize = 10,
                Foreground = BrushOf(Azure)
            };
            _teaTagBorder.Child = _teaTagText;
            wrap.Children.Add(_teaTagBorder);

            AttachDragAndClick(wrap, "tea");
            Watch(wrap);
            return wrap;
        }

        private void RenderTeaCup(bool online, bool busy, int remainingPct)
        {
            if (!online)
            {
                _teaBaseHeight = 16;
                _teaLiquid.Height = 16;
                _teaLiquid.Background = new LinearGradientBrush(Hex("#806F7A99"), Hex("#80464E6B"), 90.0);
                _teaPctText.Text = "休";
                _teaPctText.Foreground = BrushOf("#C4CAE0");
                _teaTagText.Text = "未开炉";
                _teaTagText.Foreground = BrushOf("#9AA3C2");
                _teaTagBorder.BorderBrush = BrushOf("#487C88B2");
                return;
            }

            double ratio = Math.Max(0.22, Math.Min(1.0, remainingPct / 100.0));
            _teaBaseHeight = Math.Round(48.0 * ratio);
            _teaLiquid.Height = _teaBaseHeight;
            _teaLiquid.Background = busy
                ? new LinearGradientBrush(Hex("#FFF0C2"), Hex("#E39F44"), 90.0)
                : new LinearGradientBrush(Hex("#FFF3D8"), Hex("#D9A76A"), 90.0);
            _teaPctText.Text = busy ? "炉" : "∞";
            _teaPctText.Foreground = BrushOf("#2B1C38");
            _teaTagText.Text = busy ? "热锅推演" : "满杯奶茶";
            _teaTagText.Foreground = BrushOf(busy ? PorcelainGold : Azure);
            _teaTagBorder.BorderBrush = BrushOf(busy ? "#88FFE19C" : "#667AC4FF");
        }

        private static Dictionary<string,object> PickQwenSlot(IList slots)
        {
            // Prefer a busy slot; its counters describe one request, not all contexts combined.
            Dictionary<string,object> first=null;
            foreach(object slot in slots)
            {
                var data=AsDict(slot);
                if(data==null) continue;
                if(first==null) first=data;
                if(object.Equals(GetObj(data,"is_processing"),true)) return data;
            }
            return first;
        }

        private void PollQwenDetailed(bool force)
        {
            if (!Config.QwenEnabled || _qwenInFlight) return;
            if (!force && (DateTime.UtcNow - _lastQwenCheck).TotalSeconds < (_qwen.Online ? 2.0 : 3.5)) return;
            bool firstProbe = _lastQwenCheck == DateTime.MinValue;
            _qwenInFlight = true;
            _lastQwenCheck = DateTime.UtcNow;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool ok = false;
                bool busy = false;
                long ctxUsed = 0;
                long ctxLimit = Config.QwenContextTokens;
                long cacheTok = 0;
                long decodedTok = 0;

                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://" + Config.QwenEndpoint + "/health");
                    req.Proxy = null;
                    req.AllowAutoRedirect = false;
                    req.Timeout = 450;
                    req.ReadWriteTimeout = 450;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        ok = ((int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300);
                    }

                    if (ok)
                    {
                        HttpWebRequest sreq = (HttpWebRequest)WebRequest.Create("http://" + Config.QwenEndpoint + "/slots");
                        sreq.Proxy = null;
                        sreq.AllowAutoRedirect = false;
                        sreq.Timeout = 600;
                        sreq.ReadWriteTimeout = 600;
                        using (HttpWebResponse sresp = (HttpWebResponse)sreq.GetResponse())
                        using (StreamReader sr = new StreamReader(sresp.GetResponseStream(), Encoding.UTF8))
                        {
                            string raw = sr.ReadToEnd();
                            if (!string.IsNullOrEmpty(raw))
                            {
                                object parsed = _json.DeserializeObject(raw);
                                IList slots = parsed as IList;
                                if (slots != null && slots.Count > 0)
                                {
                                    Dictionary<string, object> s0 = PickQwenSlot(slots);
                                    if (s0 != null)
                                    {
                                        long nCtx = ToLong(GetObj(s0, "n_ctx"));
                                        if (nCtx > 0) ctxLimit = nCtx;
                                        object procObj = GetObj(s0, "is_processing");
                                        if (procObj is bool) busy = (bool)procObj;

                                        long pTok = ToLong(GetObj(s0, "n_prompt_tokens"));
                                        long pProc = ToLong(GetObj(s0, "n_prompt_tokens_processed"));
                                        cacheTok = ToLong(GetObj(s0, "n_prompt_tokens_cache"));
                                        ctxUsed = Math.Max(pTok, pProc);

                                        IList nextArr = GetObj(s0, "next_token") as IList;
                                        if (nextArr != null && nextArr.Count > 0)
                                        {
                                            Dictionary<string, object> nt = AsDict(nextArr[0]);
                                            if (nt != null) decodedTok = ToLong(GetObj(nt, "n_decoded"));
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { ok = false; }
                finally
                {
                    bool onlineChanged, busyChanged;
                    lock (_stateLock)
                    {
                        onlineChanged = (_qwen.Online != ok);
                        busyChanged = (_qwen.Busy != busy);
                        _snap.QwenOnline = ok;
                        _qwen.Online = ok;
                        _qwen.Busy = busy;
                        _qwen.CtxUsed = ctxUsed;
                        _qwen.CtxLimit = ctxLimit;
                        _qwen.CacheTokens = cacheTok;
                        _qwen.DecodedTokens = decodedTok;
                    }
                    _qwenInFlight = false;

                    if (onlineChanged)
                    {
                        Dispatcher.BeginInvoke((Action)(() => OnQwenOnlineChanged(ok, firstProbe)));
                    }
                    else if(busyChanged) Dispatcher.BeginInvoke((Action)RefreshUiFromState);
                }
            });
        }

        private void OnQwenOnlineChanged(bool nowOnline, bool firstProbe)
        {
            bool prev = _lastAutoQwenOnline;
            _lastAutoQwenOnline = nowOnline;
            if (_showcase) return;
            if (_settings.QwenShow == "auto")
            {
                double right = Left + ActualWidth;
                double bottom = Top + ActualHeight;
                if (!nowOnline && _settings.ActivePet == 2)
                {
                    _settings.ActivePet = 0;
                    _settings.Dragon = false;
                }
                ArrangePets();
                RefreshUiFromState();
                UpdateLayout();
                // On launch the saved position already belongs to the full layout.
                // Only a later offline-to-online change should move it or switch focus.
                if (firstProbe && nowOnline)
                {
                    ClampToDesktop();
                    return;
                }
                if (!double.IsNaN(right) && ActualWidth > 0)
                {
                    Left = right - ActualWidth;
                    Top = bottom - ActualHeight;
                    ClampToDesktop();
                }
                if (nowOnline && !prev)
                {
                    SelectPetIndex(2);
                    ShowSpeechTemporarily("本小姐的 " + FormatTokens(_qwen.CtxLimit) + " 本地大炉点着啦！全糖珍珠奶茶就位，硬活尽管递过来~");
                }
            }
            else
            {
                RefreshUiFromState();
            }
        }

        private void SetQwenShowMode(string showMode)
        {
            if(_showcase) SelectMode("live");
            double right = Left + ActualWidth;
            double bottom = Top + ActualHeight;
            _settings.QwenShow = showMode;
            if (showMode == "always")
            {
                _settings.Pair = true;
            }
            else if (!IsQwenVisible && _settings.ActivePet == 2)
            {
                _settings.ActivePet = 0;
                _settings.Dragon = false;
            }
            ArrangePets();
            RefreshUiFromState();
            UpdateLayout();
            Left = right - ActualWidth;
            Top = bottom - ActualHeight;
            ClampToDesktop();
            SaveSettings();
        }
    }
}
