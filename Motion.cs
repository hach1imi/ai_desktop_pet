using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // The long-lived mood always comes from telemetry. A short pose never edits it.
        private sealed class Performance
        {
            public string Mood="", Mode="", Pose="", Sprite="";
            public double Since, Start, End, NextRest, Touch=-100, Look, LookEnd, NoticeAt, AnimStart, NextBlink, BlinkEnd;
            public int LookTarget=-1, Direction, Facing, FrameIndex;
            public ImageSource BaseFrame, SecondFrame, BlinkFrame;
            public bool Quiet, DoubleBlink;
            public readonly Dictionary<string,int> Line = new Dictionary<string,int>();
            public readonly RotateTransform Lean = new RotateTransform(0,92,109);
            public readonly Accent[] Accents = new Accent[10];
            public PoseTransition Transition;

            public void StopLooking()
            {
                LookTarget=-1;
                Facing=Direction=0;
            }

            public void Play(string pose, double now, double seconds, bool quiet)
            {
                Pose = pose;
                Quiet = quiet;
                Start = now;
                End = now+seconds;
            }
        }
        private readonly Performance[] _acts = {new Performance(), new Performance(), new Performance()};
        private static readonly string[] PetFiles = {"hakimi_", "astra_", "qwen_"};
        private bool _showcase;
        private double _showStart, _oldLeft, _oldTop;
        private int _demoFocus;
        // Keep the last two eligible touches: three consecutive hits must fit one window.
        private sealed class TouchWindow
        {
            private double older = -100, latest = -100;
            public void Reset() { older = latest = -100; }
            public bool Hit(double time)
            {
                bool triple = time - older <= 4.5;
                older = latest;
                latest = time;
                return triple;
            }
        }
        private readonly TouchWindow _jealous = new TouchWindow(), _shy = new TouchWindow(), _huff = new TouchWindow();
        private double _hissPulse = -100, _shyPulse = -100, _huffPulse = -100;
        private readonly double[] _recentPets = { -100, -100, -100 };
        private readonly double[] _wakeAt = { -100, -100, -100 };
        private double _harmonyAt = -100, _propBowlAt = -100, _propStarAt = -100, _propTeaAt = -100;
        private double _dizzyAt = -100, _shakeLastAt = -100, _lastCheerAt = -100;
        private int _shakeLastX, _shakeDir, _shakeTurns, _lastCheerPet = -1;
        private double _chaseUntil = -100, _chaseTargetX, _chaseLastX, _chaseLastAt = -100;
        private int _chaseDir, _chaseWags;
        private bool DisplayPair { get { return _showcase || _settings.Pair; } }
        private Dictionary<string,string[]> ScriptFor(int i)
        {
            return i==0 ? Quips : i==1 ? DragonLines : QwenLines;
        }

        private void NextLine(int i, string key)
        {
            var cursor=_acts[i].Line;
            int last;
            cursor[key]=cursor.TryGetValue(key,out last) ? (last+1)%ScriptFor(i)[key].Length : 0;
        }

        private void SelectMode(string mode)
        {
            bool start = mode == "show";
            bool resize = start != _showcase;
            if (start && !_showcase) { _oldLeft=Left; _oldTop=Top; }
            _showcase = start;
            if (start)
            {
                _showStart=_animClock.Elapsed.TotalSeconds;
                _demoFocus=0;
                mode="fond";
            }
            _mode=mode;
            _bubbleAutoHideAt=DateTime.UtcNow.AddSeconds(8);
            if(resize || start) ArrangePets();
            RefreshUiFromState();
            if (!resize || !IsLoaded) return;
            UpdateLayout();
            if (!start) { Left=_oldLeft; Top=_oldTop; }
            ClampToDesktop();
        }

        private void TickShow(double now)
        {
            double age=now-_showStart;
            if(age>=18) { SelectMode("live"); return; }
            string scene=age<3?"fond":age<8?"working":age<12?"cheer":age<15?"low":"empty";
            if (_mode==scene) return;
            _mode=scene;
            _demoFocus=scene=="working"?1:scene=="cheer"?2:scene=="low"?0:1;
            ArrangePets();
            RefreshUiFromState(now);
        }

        private static bool Free(string mood) { return mood=="happy" || mood=="hungry"; }
        private void Observe(int i,string mood,double now)
        {
            var a=_acts[i];
            if (a.Mood==mood && a.Mode==_mode) return;
            bool stopped=a.Mood=="working" && now-a.Since>=2 && a.Mode=="live"
                         && _mode=="live" && Free(mood) && _slots[i].Visibility==Visibility.Visible;
            if (a.Mode!=_mode) a.StopLooking();
            (i==0 ? _jealous : i==1 ? _shy : _huff).Reset();
            a.Mood=mood;
            a.Since=now;
            a.Mode=_mode;
            a.NextRest=now+23+9*i;
            a.Touch=-100;
            a.Pose="";
            if (_showcase && (_mode=="fond" || _mode=="cheer"))
                a.Play(_mode,now,double.PositiveInfinity,false);
            else if (stopped)
            {
                NextLine(i,"cheer");
                a.Play("cheer",now+(i==0 && _airborne ? .60 : 0),2.35,false);
                if (_lastCheerPet>=0 && _lastCheerPet!=i && now-_lastCheerAt<=2.6)
                {
                    _harmonyAt = now;
                    SayExtra("收工大吉！小鱼干、星光、全糖奶茶通通安排上！", "all/cheer", 5);
                }
                else if (i <= 1 && DuoReady(false))
                {
                    TriggerDuo(now, 5, false);
                }
                _lastCheerPet = i;
                _lastCheerAt = now;
            }
            ApplyPose(i,now);
        }

        private ImageSource FindTransitionFrame(int i, string fromKey, string toKey)
        {
            if (string.IsNullOrEmpty(fromKey) || string.IsNullOrEmpty(toKey) || fromKey == toKey) return null;
            string p = PetFiles[i];
            ImageSource hit = TryArt(p + "t_" + fromKey + "_" + toKey + ".png")
                ?? TryArt(p + "t_" + toKey + "_" + fromKey + ".png");
            if (hit != null) return hit;
            string fNorm = (fromKey == "hungry" || fromKey == "look_left" || fromKey == "look_right") ? "happy" : fromKey;
            string tNorm = (toKey == "hungry" || toKey == "look_left" || toKey == "look_right") ? "happy" : toKey;
            if (fNorm == tNorm) return null;
            return TryArt(p + "t_" + fNorm + "_" + tNorm + ".png")
                ?? TryArt(p + "t_" + tNorm + "_" + fNorm + ".png");
        }

        private void TickSpriteFrames(int i, double t)
        {
            var a = _acts[i];
            if (string.IsNullOrEmpty(a.Sprite) || a.Transition.IsTransitioning(t)) return;
            if (i == 0 && _airborne) return;
            string key = a.Sprite;

            // 1. Multi-frame pose loop (e.g. hiss_f2, fond_f2, shy_f2, huff_f2, working_f2, cheer_f2, empty_f2, aba_f2) when present.
            ImageSource f2 = a.SecondFrame;
            if (f2 != null)
            {
                double step = key == "hiss" ? .18 : key == "cheer" ? .22 : key == "shy" ? .24 : key == "huff" ? .26 : key == "fond" ? .28 : key == "working" ? .36 : key == "aba" ? .42 : key == "empty" ? .68 : .25;
                int idx = ((int)Math.Floor(Math.Max(0, t - a.AnimStart) / step)) & 1;
                a.FrameIndex = idx;
                ImageSource target = idx == 1 ? f2 : a.BaseFrame;
                if (target != null) a.Transition.SwapFrame(target);
                return;
            }
            a.FrameIndex = 0;

            // 2. Natural idle blink (happy_blink.png) with occasional double-blink.
            if (key == "happy" || key == "hungry")
            {
                ImageSource blink = a.BlinkFrame;
                if (blink != null)
                {
                    if (a.NextBlink <= 0) a.NextBlink = t + 2.4 + 1.1 * i;
                    if (t >= a.NextBlink && t >= a.BlinkEnd)
                    {
                        a.BlinkEnd = t + .13;
                        int h = ((int)(t * 97) + i * 31) & 15;
                        if (!a.DoubleBlink && h < 4)
                        {
                            a.DoubleBlink = true;
                            a.NextBlink = a.BlinkEnd + .14;
                        }
                        else
                        {
                            a.DoubleBlink = false;
                            a.NextBlink = a.BlinkEnd + 3.0 + (h * .17);
                        }
                    }
                    ImageSource target = t < a.BlinkEnd ? blink : a.BaseFrame;
                    if (target != null) a.Transition.SwapFrame(target);
                }
            }
        }

        private void ApplyPose(int i, double now, bool landing=false)
        {
            var a=_acts[i];
            string action=a.Pose=="" ? a.Mood : a.Pose;
            // A glance changes the art, never the source mood, quota or dialogue.
            if (a.Facing!=0 && Free(a.Mood) && a.Pose=="")
                action=a.Facing<0 ? "look_left" : "look_right";
            string key=i==0 && _airborne ? "antigravity" : CloudArt(action);
            Image picture=i==0?_hakimiImage:i==1?_dragon:_qwenImage;
            var previous=picture.Source;
            string prevKey=a.Sprite;
            if (a.Sprite!=key)
            {
                string file=PetFiles[i]+key+".png";
                var basis = TryArt(file);
                a.BaseFrame = basis ?? TryArt(PetFiles[i] + CloudArt(a.Mood) + ".png");
                if (a.BaseFrame != null) picture.Source = a.BaseFrame;
                a.SecondFrame = basis == null ? null : TryArt(PetFiles[i] + key + "_f2.png");
                a.BlinkFrame = key == "happy" ? TryArt(PetFiles[i] + "happy_blink.png") : null;
                a.Sprite=key;
                a.FrameIndex=0;
                a.AnimStart=now;
            }
            ImageSource mid = prevKey != key ? FindTransitionFrame(i, prevKey, key) : null;
            double midDur = mid == null ? 0 : (key == "hiss" || prevKey == "hiss" ? .095 : (key == "shy" || prevKey == "shy" || key == "huff" || prevKey == "huff") ? .090 : .085);
            a.Transition.Begin(now,previous,key,action,_slots[i].Visibility==Visibility.Visible,landing,mid,midDur);
        }

        private void TrackWindowShake(int cursorX, double now)
        {
            if (now - _shakeLastAt > 0.75) { _shakeTurns = 0; _shakeDir = 0; _shakeLastX = cursorX; _shakeLastAt = now; return; }
            int dx = cursorX - _shakeLastX;
            if (Math.Abs(dx) < 26) return;
            int dir = Math.Sign(dx);
            if (_shakeDir != 0 && dir != _shakeDir)
            {
                _shakeTurns++;
                if (_shakeTurns >= 3 && now - _dizzyAt > 3.0)
                {
                    _dizzyAt = now;
                    _shakeTurns = 0;
                    SayExtra("呜哇别晃啦，小鱼干和星星都要甩飞出去啦喵！", "all/dizzy", 4.5);
                }
            }
            _shakeDir = dir;
            _shakeLastX = cursorX;
            _shakeLastAt = now;
        }

        private void TrackCatTeaser(Point pt, double now)
        {
            if (_slots[0].Visibility != Visibility.Visible || !Free(_acts[0].Mood) || _airborne || _acts[0].Pose != "") return;
            if (now - _chaseLastAt > 0.65) { _chaseWags = 0; _chaseDir = 0; _chaseLastX = pt.X; _chaseLastAt = now; return; }
            double dx = pt.X - _chaseLastX;
            if (Math.Abs(dx) < 12) return;
            int dir = Math.Sign(dx);
            if (_chaseDir != 0 && dir != _chaseDir) _chaseWags++;
            _chaseDir = dir;
            _chaseLastX = pt.X;
            _chaseLastAt = now;
            if (_chaseWags >= 2 || now < _chaseUntil)
            {
                _chaseTargetX = Math.Max(-1, Math.Min(1, (pt.X - 92.0) / 72.0));
                _chaseUntil = now + 1.1;
            }
        }

        // Three quick taps send a star across the existing FX layer; never spend quota.
        private double _wishFirst=-100, _wishAt=-100;
        private int _wishTaps, _wishGuest=-1;
        private Point _wishEnd;
        private bool TryWish(double now)
        {
            if (now - _wishFirst > 2.0) _wishTaps=0;
            if (_wishTaps++ == 0) _wishFirst=now;
            if (_wishTaps<3) return false;
            _wishTaps=0;
            _propStarAt=_wishAt=now;
            bool cat=_slots[0].Visibility==Visibility.Visible;
            bool tea=_slots[2].Visibility==Visibility.Visible;
            _wishGuest=cat && (!tea || _wishGuest!=0) ? 0 : tea ? 2 : -1;
            if (_wishGuest>=0)
            {
                Canvas fx=_wishGuest==0 ? _fxCanvas : _qwenFx;
                _wishEnd=fx.TranslatePoint(new Point(94,46),_dragonFx);
                SetLookAt(1,_wishGuest,now,1.8);
                SetLookAt(_wishGuest,1,now,1.8);
            }
            SayExtra(_wishGuest==0 ? "这颗星送给哈基米，许愿小鱼干永远吃不完✦" :
                     _wishGuest==2 ? "给大小姐的奶茶加颗星，今天是银河限定款✦" :
                     "愿望收到啦，先藏在我的龙角里，等它发芽✦", "1/wish", 4.6);
            return true;
        }

        private void ReactToProp(string prop, double now)
        {
            if (prop == "bowl")
            {
                _propBowlAt = now;
                if (_slots[0].Visibility == Visibility.Visible && Free(_acts[0].Mood) && !_airborne)
                {
                    _acts[0].NoticeAt = now;
                    SayExtra("不许偷碰盆里的小鱼干喵！", "0/bowl", 4);
                }
            }
            else if (prop == "star")
            {
                _propStarAt = now;
                if (_slots[1].Visibility == Visibility.Visible && Free(_acts[1].Mood))
                {
                    _acts[1].NoticeAt = now;
                    SayExtra("星晶瓶摇一摇，星光更亮了一点呢✦", "1/star", 4);
                }
            }
            else if (prop == "tea")
            {
                _propTeaAt = now;
                if (_slots[2].Visibility == Visibility.Visible && Free(_acts[2].Mood))
                {
                    _acts[2].NoticeAt = now;
                    SayExtra("咕嘟……全糖珍珠奶茶续命成功！", "2/tea", 4);
                }
            }
        }

        private void ReactToTouch(int i, double now)
        {
            _extraUntil = DateTime.MinValue;
            var a=_acts[i];
            bool interrupted=now-a.Touch<.55 || a.Facing!=0;
            a.Touch=now;
            a.StopLooking();
            _recentPets[i]=now;
            if (i==0) _jealous.Reset();
            if (i!=1) _shy.Reset();
            if (i==2) _huff.Reset();
            if ((i==1 && a.Mood=="lowIdle") || (i>0 && a.Mood=="empty")) _wakeAt[i]=now;

            // Check for Astra horn-shy streak (petting Astra 3+ times in a row).
            bool astraShy = false;
            if (i==1 && Free(a.Mood) && (!_showcase || _mode=="fond"))
            {
                if (_shy.Hit(now))
                {
                    bool alreadyShy = a.Pose == "shy";
                    _shyPulse = now;
                    if (alreadyShy)
                    {
                        a.End = now + 3.2;
                        a.Transition.InterruptGesture(now);
                    }
                    else
                    {
                        a.Play("shy", now, 3.2, false);
                        ApplyPose(1, now);
                    }
                    a.NextRest = Math.Max(a.NextRest, a.End + 6);
                    NextLine(1, "shy");
                    _spokenMood = "";
                    SyncLine();
                    astraShy = true;
                }
            }

            if (!astraShy)
            {
                if (Free(a.Mood) && (!_showcase || _mode=="fond") && !(i==0 && _airborne))
                {
                    NextLine(i,"fond");
                    a.Play("fond",now,2.5,false);
                    a.NextRest=now+29+i*7;
                    ApplyPose(i,now);
                    _spokenMood="";
                    SyncLine();
                }
                else
                {
                    if (interrupted) a.Transition.InterruptGesture(now);
                    CycleQuip(true);
                }
            }

            // Harmony easter egg: petting every visible companion within 6.5s calms all jealousy!
            int visCount = 0, pettedCount = 0;
            for (int k = 0; k < 3; k++)
            {
                if (_slots[k].Visibility != Visibility.Visible) continue;
                visCount++;
                if (now - _recentPets[k] <= 6.5) pettedCount++;
            }
            if (visCount >= 2 && pettedCount == visCount && now - _harmonyAt > 8.0)
            {
                _harmonyAt = now;
                _jealous.Reset();
                _huff.Reset();
                _shy.Reset();
                _recentPets[0] = _recentPets[1] = _recentPets[2] = -100;
                for (int k = 0; k < 3; k++)
                {
                    if (_slots[k].Visibility != Visibility.Visible) continue;
                    if (_acts[k].Pose == "hiss" || _acts[k].Pose == "huff")
                    {
                        _acts[k].Play("fond", now, 1.8, true);
                        ApplyPose(k, now);
                    }
                }
                SayExtra("雨露均沾！今天大家都超开心，谁也不许吃醋啦~", "all/harmony", 5);
                return;
            }

            // Repeatedly petting another companion makes idle Hakimi puff up and hiss.
            bool hakimiHissed = false;
            if (i>0 && _slots[0].Visibility==Visibility.Visible && Free(_acts[0].Mood)
                && !_airborne && (!_showcase || _mode=="fond"))
            {
                if (_jealous.Hit(now))
                {
                    var h = _acts[0];
                    bool alreadyHissing = h.Pose == "hiss";
                    h.StopLooking();
                    _hissPulse = now;
                    if (alreadyHissing)
                    {
                        h.End = now + 3.4;
                        h.Transition.InterruptGesture(now);
                    }
                    else
                    {
                        h.Play("hiss", now, 3.4, false);
                        ApplyPose(0, now);
                    }
                    h.NextRest = Math.Max(h.NextRest, h.End + 6);
                    NextLine(0, "hiss");
                    int hk;
                    h.Line.TryGetValue("hiss", out hk);
                    string[] hLines = Quips["hiss"];
                    SayExtra(hLines[hk % hLines.Length], "0/hiss", 5);
                    hakimiHissed = true;
                }
            }

            // Repeatedly ignoring Qwen makes her haughtily raise her fan and huff.
            bool qwenHuffed = false;
            if (i!=2 && _slots[2].Visibility==Visibility.Visible && Free(_acts[2].Mood)
                && (!_showcase || _mode=="fond"))
            {
                if (_huff.Hit(now))
                {
                    var q = _acts[2];
                    bool alreadyHuffing = q.Pose == "huff";
                    q.StopLooking();
                    _huffPulse = now;
                    if (alreadyHuffing)
                    {
                        q.End = now + 3.4;
                        q.Transition.InterruptGesture(now);
                    }
                    else
                    {
                        q.Play("huff", now, 3.4, false);
                        ApplyPose(2, now);
                    }
                    q.NextRest = Math.Max(q.NextRest, q.End + 6);
                    if (!hakimiHissed)
                    {
                        NextLine(2, "huff");
                        int qk;
                        q.Line.TryGetValue("huff", out qk);
                        string[] qLines = QwenLines["huff"];
                        SayExtra(qLines[qk % qLines.Length], "2/huff", 5);
                    }
                    qwenHuffed = true;
                }
            }

            // One pending target per visible neighbour. Repeated taps extend the
            // same glance instead of sending the observer back to the first frame.
            for(int j=0;j<3;j++)
            {
                if(i==j || _slots[j].Visibility!=Visibility.Visible) continue;
                if(j==0 && hakimiHissed) continue;
                if(j==2 && qwenHuffed) continue;
                var other=_acts[j];
                int direction=RelativeDirection(j, i);
                if (other.Direction!=direction || now>=other.LookEnd)
                {
                    other.Direction=direction;
                    other.NoticeAt=other.Look=now+(other.Facing==0 ? .09*Math.Abs(i-j) : 0);
                }
                else
                {
                    if (now>other.LookEnd-.38) other.Transition.InterruptGesture(now);
                    if (now-other.NoticeAt>.6) other.NoticeAt=now;
                }
                other.LookTarget=i;
                other.LookEnd=now+2.25;
                other.NextRest=Math.Max(other.NextRest,other.LookEnd+4);
            }
        }

        private int RelativeDirection(int observer, int target)
        {
            int fallback = Math.Sign(target - observer);
            if (observer < 0 || observer > 2 || target < 0 || target > 2 || observer == target) return fallback;
            Grid sObs = _slots[observer], sTgt = _slots[target];
            if (sObs == null || sTgt == null || !sObs.IsVisible || !sTgt.IsVisible) return fallback;
            try
            {
                double ox = sObs.PointToScreen(new Point(sObs.ActualWidth * 0.5, sObs.ActualHeight * 0.5)).X;
                double tx = sTgt.PointToScreen(new Point(sTgt.ActualWidth * 0.5, sTgt.ActualHeight * 0.5)).X;
                double dx = tx - ox;
                if (Math.Abs(dx) > 12.0) return dx > 0 ? 1 : -1;
            }
            catch { }
            return fallback;
        }

        private void TickLook(int i, double t, bool visible)
        {
            var a=_acts[i];
            if(a.LookTarget<0) return;
            if(!visible || _slots[a.LookTarget].Visibility!=Visibility.Visible || t>=a.LookEnd)
            {
                bool turned=a.Facing!=0;
                a.StopLooking();
                if(turned) ApplyPose(i,t);
                return;
            }
            int liveDir = RelativeDirection(i, a.LookTarget);
            if (liveDir != 0) a.Direction = liveDir;
            if(t<a.Look || a.Facing==a.Direction) return;
            a.Facing=a.Direction;
            a.Touch=-100;
            // Retire a prior cuddle but let a fresh work-complete action play out.
            if(a.Pose=="fond")
            {
                a.Pose="";
                if (i==FocusedIndex) SyncLine();
            }
            ApplyPose(i,t);
        }

        private string DialogueKey
        {
            get
            {
                int i=FocusedIndex;
                var a=_acts[i];
                if(a.Pose!="" && !a.Quiet && !(i==0 && _airborne)) return a.Pose;
                return a.Mood==""?"happy":a.Mood;
            }
        }

        private void SyncLine()
        {
            if (_extraUntil > DateTime.UtcNow) return;
            _extraSpeaker = -1;
            PositionBubble();
            int i=FocusedIndex;
            string mood=DialogueKey;
            string who=i.ToString()+"/"+mood;
            if(_spokenMood==who) return;
            _spokenMood=who;
            int k;
            _acts[i].Line.TryGetValue(mood,out k);
            string[] list=Lines[mood];
            _speechText.Text=list[k%list.Length];
            _bubbleAutoHideAt=DateTime.UtcNow.AddSeconds(8);
            UpdateBubbleVisibility();
        }

        private static double Bell(double p)
        {
            return p<=0 || p>=1 ? 0 : .5-.5*Math.Cos(2*Math.PI*p);
        }

        // Bounded, wall-clock based timing. No dispatcher timers or new UI elements per tap.
        private void TickPerformances(double t)
        {
            if (_showcase) TickShow(t);
            if (_star != null && _star.Visibility == Visibility.Visible)
            {
                double sp = t - _propStarAt >= 0 && t - _propStarAt < .55 ? Bell((t - _propStarAt) / .55) : 0;
                _jarFloat.Y = 2.2 * Math.Sin(t * 2.1) - 5.5 * sp;
                _starScale.ScaleX = 1 + .09 * sp;
                _starScale.ScaleY = 1 - .07 * sp + .06 * Math.Sin(sp * Math.PI);
            }
            if (_teaCup != null && _teaCup.Visibility == Visibility.Visible)
            {
                double tp = t - _propTeaAt >= 0 && t - _propTeaAt < .65 ? Bell((t - _propTeaAt) / .65) : 0;
                _teaScale.ScaleX = 1 - .08 * tp;
                _teaScale.ScaleY = 1 + .09 * tp;
                if (_teaLiquid != null)
                    _teaLiquid.Height = Math.Max(8, _teaBaseHeight - 10.0 * tp);
            }
            for(int i=0;i<3;i++)
            {
                var a=_acts[i];
                if (a.Mood=="") continue;
                bool visible=_slots[i].Visibility==Visibility.Visible;
                TickLook(i,t,visible);
                if (a.Pose!="" && t>=a.End)
                {
                    a.Pose="";
                    ApplyPose(i,t);
                    if(i==FocusedIndex) SyncLine();
                }
                if(!visible)
                {
                    a.Transition.Hide();
                    if(i==0 && _airborne && _currentMood!="working") LandHakimi(t);
                    continue;
                }
                if (_mode=="live" && a.Mood=="happy" && a.Pose=="" && t>=a.NextRest)
                {
                    a.Play("fond",t,1.9+.16*i,true);
                    a.NextRest=t+39+7*i;
                    ApplyPose(i,t);
                }
                if(i==0 && _airborne) TickFlight(t);
                MoveActor(i,t);
                TickSpriteFrames(i,t);
                DrawAccents(i,t);
            }
            TickChristmas(t);
            TickExtras(t);
        }

        private void MoveActor(int i,double t)
        {
            var a=_acts[i];
            double age=t-a.Since, pose=t-a.Start;
            double time=t+2.1*i;
            double touch=t-a.Touch;
            double ping=touch>=0 && touch<.55 ? Math.Sin(touch*17)*Math.Exp(-touch*6.3) : 0;
            double x=0, y=0, angle=0, spring=0;
            bool flying=i==0 && _airborne;
            bool asleep=(i==1 && a.Mood=="lowIdle") || (a.Mood=="empty" && i>0);
            bool writing=a.Mood=="working";
            if(i==0) _bowlRotate.Angle=0;
            if (flying)
            {
                // The body tucks in slightly as the roll passes horizontal.
                spring = .015 * Math.Sin(Math.PI * _turnPhase);
            }
            else if (a.Pose=="cheer")
            {
                double jump=Bell(pose/.57)+.40*Bell((pose-.57)/.43);
                y=3-(i==1?15:12)*jump-3*Math.Sin(pose*3.4);
                angle=(i==2?-6:5)*Math.Sin(4.8*pose)*Math.Exp(-.7*pose);
                spring=.045*Bell((pose-.40)/.28);
            }
            else if (a.Pose=="hiss")
            {
                // Snappy crouch-pounce, bristling shiver, and rhythmic angry huffs.
                double pounce=Bell(pose/.34);
                double repulse=t-_hissPulse>=0 && t-_hissPulse<.50 ? Bell((t-_hissPulse)/.46) : 0;
                double burst=Math.Max(pounce, repulse);
                double huff=Bell((pose%1.05)/.38);
                double shiver=(2.6*burst + 1.35*huff + .55)*Math.Sin(pose*52);
                x=shiver + 2.2*burst;
                y=5.5 - 8.5*burst + 2.8*huff + 1.2*Math.Sin(pose*7.5);
                angle=-3.2 + 2.8*burst + 1.15*shiver;
                spring=.075*burst + .042*huff;
                if(i==0) _bowlRotate.Angle=1.25*shiver;
            }
            else if (a.Pose=="shy")
            {
                // Flustered horn-covering tuck-in with delicate shy tremble.
                double repulse=t-_shyPulse>=0 && t-_shyPulse<.48 ? Bell((t-_shyPulse)/.48) : 0;
                double tremble=(1.6*repulse + .55)*Math.Sin(pose*36);
                x=tremble;
                y=3.5 + 2.2*repulse + 1.4*Math.Sin(pose*4.2);
                angle=2.4*Math.Sin(pose*3.1) + .6*tremble;
                spring=.045*repulse + .020*Math.Sin(pose*6.5);
            }
            else if (a.Pose=="huff")
            {
                // Proud tsundere chin-lift and brisk rhythmic folding-fan sway.
                double repulse=t-_huffPulse>=0 && t-_huffPulse<.45 ? Bell((t-_huffPulse)/.45) : 0;
                double fanWave=Math.Sin(pose*10.5);
                x=2.2 + 1.8*repulse;
                y=-1.5 - 3.2*repulse + 1.5*Math.Abs(fanWave);
                angle=-4.2 - 3.0*repulse + 2.6*fanWave;
                spring=.032*repulse + .018*Math.Abs(fanWave);
            }
            else if (a.Pose=="fond")
            {
                double lean=Bell(pose/2.55);
                angle=(i==0?-6:i==1?5:2.5)*lean + 1.3*Math.Sin(pose*4);
                y=2+3*Math.Sin(3.2*pose)+(i==2?2.6*Math.Sin(pose*10)*lean:0);
                spring=.022*Math.Sin(pose*(i==0?10:5))*lean;
            }
            else if (a.Mood=="aba")
            {
                // A slow nod with a little catch, out of phase for the two characters.
                double nod=Bell((time%4.9)/3.9);
                y=3+4.6*nod; angle=(i==0?-1:1)*(1+5*nod);
                spring=.024*nod;
            }
            else if (asleep)
            {
                double breath=Math.Sin(time*1.62);
                y=4+2*breath; angle=1.8*Math.Sin(time*.81);
                spring=.014*breath;
            }
            else if (i==0 && a.Mood=="empty")
            {
                double shake=2.4*Math.Sin(t*58)*Bell(((t%2.6)-1.9)/.45);
                x=shake; y=2*Math.Sin(t*1.8); angle=.8*shake;
                _bowlRotate.Angle=1.1*shake;
                _angerBadge.Opacity=.78+.22*Math.Abs(Math.Sin(t*4.2));
            }
            else if (i==0 && a.Mood=="lowIdle")
            {
                double sniff=Bell((t%3.7)/.25)+.65*Bell(((t%3.7)-.32)/.2);
                y=4-2.4*sniff+2*Math.Sin(1.8*t);
                angle=-3+1.5*Math.Sin(1.8*t); spring=-.018*sniff;
            }
            else if (writing)
            {
                // A light double keystroke for Astra, a longer brush stroke for Qwen.
                double keys=Bell((age%1.45)/.23)+.8*Bell(((age%1.45)-.29)/.2);
                double stroke=Bell((age%2.8)/2.35);
                x=i==1?2*Math.Sin(t*1.45):4*stroke-2;
                y=2+3*Math.Sin(time*2.5)+(i==1?2.4*keys:2*stroke);
                angle=i==1?1.8*Math.Sin(t*2.5):5*stroke-2;
                spring=i==1 ? .014*keys:.012*stroke;
            }
            else
            {
                bool hungry=a.Mood=="hungry";
                double beat=Bell((time%(hungry?6.1:12.3))/1.9);
                // Cat leans toward her bowl, Astra circles gently, Qwen bows over her fan.
                x=i==0?-3*beat:i==1?2.1*Math.Cos(time*1.34):1.6*beat;
                y=1+(hungry?2.4:4.0)*Math.Sin(time*(i==0?2.1:i==1?1.74:1.45));
                angle=(i==0?-5.2:i==1?2.4:-3.1)*beat+1.1*Math.Sin(time*1.7);
                if(i==2) spring=.022*beat;
            }
            if(a.Facing!=0)
            {
                double weight=Ease((t-a.Look)/.24)*Ease((a.LookEnd-t)/.38);
                double turn=a.Facing*weight;
                // The inverted cat's head is below the pivot. Keep her roll intact.
                x=x*(1-.65*weight)+turn*(flying?10:7);
                angle=angle*(1-.8*weight)+turn*(flying?9*Math.Cos(Math.PI*_turnPhase):9);
                y-=weight*(2+2.5*Bell((t-a.Look)/.52));
            }
            if (i==0 && t-_propBowlAt>=0 && t-_propBowlAt<.55)
            {
                double bp=Bell((t-_propBowlAt)/.55);
                _bowlRotate.Angle += 9.5*bp*Math.Sin((t-_propBowlAt)*44);
            }
            if (i==1 && t-_propStarAt>=0 && t-_propStarAt<.75)
            {
                double sp=Bell((t-_propStarAt)/.75);
                y-=3.5*sp; angle+=5.5*sp;
            }
            if (i==0 && t<_chaseUntil && a.Pose=="" && !flying)
            {
                double cw=Ease((_chaseUntil-t)/.35);
                x+=_chaseTargetX*10.5*cw;
                angle+=_chaseTargetX*9.5*cw;
                y-=3.2*cw*Math.Abs(Math.Sin(t*11));
            }
            double dAge=t-_dizzyAt;
            if (dAge>=0 && dAge<2.6)
            {
                double fade=1-Ease((dAge-1.7)/.9);
                double wob=Math.Sin(dAge*15+i*1.1)*fade;
                x+=7.5*wob; angle+=11.5*wob; y+=2.5*Math.Cos(dAge*12)*fade;
            }
            double hAge=t-_harmonyAt;
            if (hAge>=0 && hAge<1.35)
            {
                double hop=Bell((hAge-i*.08)/.55)+.45*Bell((hAge-.55-i*.08)/.48);
                y-=10.5*hop;
                spring+=.05*hop;
            }
            double wAge=t-_wakeAt[i];
            if (wAge>=0 && wAge<.55)
            {
                double jolt=Bell(wAge/.38);
                y-=7.5*jolt;
                angle+=(i==1?-5:5)*jolt;
                spring+=.045*jolt;
            }
            if (a.Mood=="happy" && a.Pose=="" && a.Facing==0)
            {
                int hr=DateTime.Now.Hour;
                if (hr<5 || (hr==0 && DateTime.Now.Minute>=30))
                {
                    double nod=Bell((time%6.2)/2.6);
                    y+=2.4*nod; angle+=(i==0?-2.2:2.2)*nod;
                }
            }
            if (_dragging && _dragStartAt > 0)
            {
                double held = t - _dragStartAt;
                if (held >= 0.45)
                {
                    double sw = Ease((held - 0.45) / 0.25);
                    angle += sw * (7.5 * Math.Sin(t * 7.2 + i * 0.9));
                    spring -= 0.048 * sw;
                    y += 3.5 * sw;
                    if (i == 0) x += sw * 2.2 * Math.Sin(t * 28.0);
                }
            }
            double landAge = t - _dropLandAt;
            if (landAge >= 0 && landAge < 0.65)
            {
                double squash = Bell(landAge / 0.22);
                double rebound = Bell((landAge - 0.20) / 0.38);
                spring += 0.115 * squash - 0.045 * rebound;
                y += 6.5 * squash - 8.5 * rebound;
            }
            if (_rhythmMode && !flying && !asleep)
            {
                double beatHz = 118.0 / 60.0;
                double beatPhase = (t * beatHz) % 1.0;
                double bop = Bell(beatPhase / 0.55);
                double sway = Math.Sin(t * beatHz * Math.PI + i * 1.05);
                y -= 6.5 * bop;
                angle += 6.2 * sway;
                spring += 0.042 * bop;
            }
            double skitAge = t - _skitAt;
            if (InSkit(i) && skitAge >= 0 && skitAge < 3.2 && !flying && !asleep)
            {
                double sw = Bell(skitAge / 3.2);
                if (_skitKind == 0)
                {
                    if (i == 0) { x += 12.0 * sw; angle += 9.5 * sw; y -= 2.5 * sw; }
                    else if (i == 1) { angle -= 5.0 * sw; y -= 3.0 * Bell((skitAge - 0.4) / 1.2); }
                }
                else if (_skitKind == 1)
                {
                    if (i == 0) { x += 7.0 * sw; angle += 5.5 * sw; }
                    else if (i == 1) { x -= 7.0 * sw; angle -= 5.5 * sw; }
                    y -= 4.0 * Bell((skitAge - 0.6) / 1.2);
                }
                else if (_skitKind == 2)
                {
                    if (i == 2) { x -= 8.0 * sw; angle -= 6.5 * sw; }
                    else { y -= 4.5 * Bell((skitAge - 0.5) / 1.4); }
                }
            }
            if (!flying) ApplyDuoMotion(i, t, ref x, ref y, ref angle, ref spring);
            if (!flying) ApplySoloMotion(i, t, ref x, ref y, ref angle, ref spring);
            var body=a.Transition.Sample(t,new Posture(x,y+2*ping,angle,
                                                       spring+ping*(flying ? .060 : .102)));
            var drift=i==0?_petFloatTransform:i==1?_drift:_qwenDrift;
            var tilt=i==0?_petTiltTransform:a.Lean;
            drift.X=(flying?drift.X:0)+body.X;
            drift.Y=(flying?drift.Y:0)+body.Y;
            tilt.Angle=(flying?tilt.Angle:0)+body.Angle;
            var scale=i==0?_petSquishTransform:i==1?_bounce:_qwenBounce;
            scale.ScaleX=1+body.Squish;
            scale.ScaleY=1-body.Squish;
            double reveal=a.Transition.AccentStrength(t);
            (i==0?_fxCanvas:i==1?_dragonFx:_qwenFx).Opacity=reveal;
            if(i>0)
            {
                var mark=i==1?_dragonMark:_qwenMark;
                mark.Opacity=reveal*(asleep ? .65+.35*Math.Sin(time*1.62):.75+.25*Math.Sin(time*3.5));
            }
            else if(flying) _sparkBadge.Opacity*=reveal;
            else if(a.Mood=="empty") _angerBadge.Opacity*=reveal;
        }
        // Vector details are drawn once and reused. The pool bounds rapid-click cost.
        private sealed class Accent
        {
            public readonly Image Tile = new Image { Width=20, Height=20, Stretch=Stretch.Uniform,
                IsHitTestVisible=false, Opacity=0 };
            public readonly MatrixTransform Motion = new MatrixTransform();
            public Accent(Canvas layer)
            {
                Tile.RenderTransform=Motion;
                layer.Children.Add(Tile);
            }
        }
        private static DrawingImage DrawBadge(string path,string color,string edge)
        {
            var shape = new GeometryDrawing(BrushOf(color),new Pen(BrushOf(edge),1.5) {
                LineJoin=PenLineJoin.Round, StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round
            }, Geometry.Parse(path));
            var pic=new DrawingImage(shape);
            pic.Freeze();
            return pic;
        }

        private const string DiamondPath="M 10,0 Q 11,8 19,10 Q 11,12 10,20 Q 8,12 1,10 Q 8,8 10,0 Z";
        private static readonly DrawingImage Star=DrawBadge(DiamondPath,"#FFF2A8","#BC793A");
        private static readonly DrawingImage Ice=DrawBadge(DiamondPath,"#C5FFF9","#249BAE");
        private static readonly DrawingImage Heart=DrawBadge("M10,18 C-10,6 5,-3 10,5 C15,-3 30,6 10,18Z","#FFA6CB","#AE4880");
        private static readonly DrawingImage Petal=DrawBadge("M1,16 Q1,4 12,1 L13,5 L18,3 Q16,17 1,16Z","#FFDBEA","#BD7494");
        private static readonly DrawingImage Plum=DrawBadge("M10,6 C4,-3 16,-3 12,6 C21,0 24,12 14,10 C24,15 13,23 11,14 C11,24 -1,17 7,12 C-3,15 -2,3 7,8 Z","#FFFAE6","#DE9664");
        private static readonly DrawingImage Tear=DrawBadge("M8,0 Q21,19 8,19 Q-5,19 8,0Z","#C9F3FF","#6496CB");
        private static readonly DrawingImage Pearl=DrawBadge("M1,7 A6,6 0 1 1 13,7 A6,6 0 1 1 1,7Z","#FFF3BB","#C88853");
        private static readonly DrawingImage Zap=DrawBadge("M12,0 L3,11 9,11 7,19 17,7 11,7Z","#91F5FF","#2682BC");
        private static readonly DrawingImage SleepZ=DrawBadge("M1,2 L15,2 4,16 17,16 17,20 0,20 0,16 10,6 1,6Z","#E9DEFF","#8564BA");
        private static readonly DrawingImage Ring=DrawBadge("M1,8 A7,7 0 1 1 15,8 A7,7 0 1 1 1,8Z","#00FFFFFF","#68C8D0");
        private static readonly DrawingImage Notice=DrawBadge(
            "M1,8 L9,0 12,4 Z M4,11 L18,8 18,13 Z M1,14 L12,18 9,22 Z","#FFE894","#AE6739");
        private static readonly DrawingImage AngerVein=DrawBadge(
            "M4,7 Q7,7 7,4 L9,4 Q9,9 4,9 Z M16,7 Q13,7 13,4 L11,4 Q11,9 16,9 Z M4,13 Q7,13 7,16 L9,16 Q9,11 4,11 Z M16,13 Q13,13 13,16 L11,16 Q11,11 16,11 Z","#FF6B8B","#8E2A52");
        private static readonly DrawingImage Puff=DrawBadge(
            "M6,15 A4,4 0 1 1 8,7 A5,5 0 1 1 16,10 A3.5,3.5 0 1 1 14,16 Z","#FFF2F8","#9A6CC2");
        private static readonly DrawingImage Note=DrawBadge(
            "M 9,15 A 3.5,2.8 0 1 1 2,15 A 3.5,2.8 0 1 1 9,15 Z M 8.5,14 L 8.5,2 L 17,5 L 17,9 L 10.5,6.8 L 10.5,14 Z","#FFD9F2","#7E3A8A");

        private Grid _actorsGrid;
        private static bool IsChristmasSeason()
        {
            DateTime now = DateTime.Now;
            return (now.Month == 12 && now.Day >= 18) || (now.Month == 1 && now.Day <= 3);
        }
        private bool _xmasHats = IsChristmasSeason();
        private bool _xmasSnowAuto = IsChristmasSeason();
        private double _snowStart = -100, _snowEnd = -100, _nextSnowAt = -1, _hatPopAt = -100;
        private double _hatDropAt = -100, _nextHatDropAt = -1, _hatDropX, _hatDropY;
        private bool _wasUpsideDown, _hatDropAnnounced;
        private double _teaSnowAt = -100;
        private bool _teaSnowTriggered;
        private double _dragStartAt = -100, _dropLandAt = -100;
        private bool _scruffAnnounced, _rhythmMode;
        private DateTime _pomoEnd = DateTime.MinValue;
        private string _pomoLabel = "";
        private double _skitAt = -100, _nextSkitAt = -1;
        private int _skitKind = -1;
        private int _lastChimeHour = DateTime.Now.Hour;
        private static readonly string[] HatDropLines = {
            "呜哇！倒挂太嗨圣诞帽掉了——快调局部重力场吸回来喵！",
            "等等等我的圣诞帽！！反重力场功率拉满牵引回来喵✦",
            "差点把圣诞帽甩进地板里，紧急开启猫咪引力场喵！"
        };
        private static readonly string[] TeaSnowLines = {
            "哎呀，雪花掉进本小姐的珍珠奶茶里啦…变成雪顶奶茶了？❄",
            "飘雪刚好落进奶茶杯里，这下成了限定冰霜烤珍珠奶茶呢❄"
        };
        private Canvas _snowLayer;
        private struct SnowFlake
        {
            public double Seed, Speed, Size, Sway, Spin;
        }
        private readonly SnowFlake[] _flakes = new SnowFlake[18];
        // One reusable surface instead of 36 boxed WPF property updates per frame.
        private readonly Image _snowImage = new Image { Stretch=Stretch.Fill };
        private WriteableBitmap _snowSurface;
        private int[] _snowPixels, _snowDotPixels, _snowStarPixels;
        private double _nextSnowFrame;
        private const int SnowTile = 48;

        private static int[] SnowTexture(DrawingImage art)
        {
            var visual=new DrawingVisual();
            using (var dc=visual.RenderOpen()) dc.DrawImage(art,new Rect(1,1,SnowTile-2,SnowTile-2));
            var bmp=new RenderTargetBitmap(SnowTile,SnowTile,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);
            var pixels=new int[SnowTile*SnowTile];
            bmp.CopyPixels(pixels,SnowTile*4,0);
            return pixels;
        }

        private void PrepareSnow(int width,int height)
        {
            if (_snowSurface!=null && _snowSurface.PixelWidth==width && _snowSurface.PixelHeight==height) return;
            if (_snowDotPixels==null)
            {
                _snowDotPixels=SnowTexture(SnowDot);
                _snowStarPixels=SnowTexture(SnowCrystal);
            }
            _snowSurface=new WriteableBitmap(width,height,144,144,PixelFormats.Pbgra32,null);
            _snowPixels=new int[width*height];
            _snowImage.Source=_snowSurface;
        }

        private static uint FadePixel(uint pixel,uint opacity)
        {
            // Premultiplied channels in pairs, with a 0..256 opacity.
            const uint mask=0x00ff00ff;
            return ((((pixel & mask)*opacity)>>8)&mask) | ((((pixel>>8)&mask)*opacity)&0xff00ff00);
        }

        private void PaintFlake(int[] tile,int w,int h,double x,double y,double size,double angle,double opacity)
        {
            int radius=(int)Math.Ceiling(size*.72);
            int cx=(int)Math.Round(x), cy=(int)Math.Round(y);
            double dx=Math.Cos(angle)*SnowTile/size, dy=Math.Sin(angle)*SnowTile/size;
            uint alpha=(uint)(opacity*256);
            for(int row=Math.Max(0,cy-radius);row<Math.Min(h,cy+radius);row++)
            {
                for(int col=Math.Max(0,cx-radius);col<Math.Min(w,cx+radius);col++)
                {
                    int u=(int)(SnowTile/2+dx*(col-cx)+dy*(row-cy));
                    int v=(int)(SnowTile/2+dx*(row-cy)-dy*(col-cx));
                    if ((uint)u>=SnowTile || (uint)v>=SnowTile) continue;
                    uint src=(uint)tile[v*SnowTile+u];
                    if (src==0) continue;
                    int idx=row*w+col;
                    src=FadePixel(src,alpha);
                    _snowPixels[idx]=(int)(src+FadePixel((uint)_snowPixels[idx],256-(src>>24)));
                }
            }
        }
        private readonly Canvas[] _santaHats = new Canvas[3];
        private readonly TranslateTransform[] _hatPoseOffset = { new TranslateTransform(), new TranslateTransform(), new TranslateTransform() };
        private readonly double[] _hatSmoothX = new double[3];
        private readonly double[] _hatSmoothY = new double[3];
        private static Vector FrameHeadOffset(int i, string sprite, int frameIndex)
        {
            if (frameIndex != 1) return default(Vector);
            if (i == 1 && sprite == "working") return new Vector(-7.0, -1.0);
            if (i == 1 && sprite == "fond") return new Vector(-5.5, -2.0);
            return default(Vector);
        }
        private readonly ScaleTransform[] _hatPopScale = { new ScaleTransform(1,1,28,36), new ScaleTransform(1,1,28,36), new ScaleTransform(1,1,28,36) };
        private readonly RotateTransform[] _hatWiggle = { new RotateTransform(0,28,36), new RotateTransform(0,28,36), new RotateTransform(0,28,36) };
        private static readonly double[] HatBaseAngles = { -9.0, 7.0, 15.0 };
        private static readonly double[] HatBaseScales = { 0.96, 0.96, 0.88 };
        private static readonly string[] XmasLines = {
            "下雪啦！戴上圣诞帽暖暖耳朵喵❄",
            "星光混着雪花落下来了，圣诞快乐✦",
            "下雪天配一杯热乎乎的全糖烤珍珠奶茶刚刚好❄",
            "铃儿响叮当～今晚的圣诞小鱼干归本喵了喵🎄",
            "偷偷在圣诞袜里藏了一颗许愿星给你✦"
        };
        private static readonly DrawingImage SnowCrystal = DrawBadge(
            "M10,1 L11.8,6.8 L17.8,5.5 L13.4,10 L17.8,14.5 L11.8,13.2 L10,19 L8.2,13.2 L2.2,14.5 L6.6,10 L2.2,5.5 L8.2,6.8 Z", "#FFFFFF", "#7DB6F2");
        private static readonly DrawingImage SnowDot = DrawBadge(
            "M10,4 A6,6 0 1 1 9.99,4 Z", "#F8FCFF", "#8CC6FF");

        private Canvas BuildSantaHat(int i, Image actor)
        {
            double left = i == 0 ? 63 : i == 1 ? 64 : 70;
            double top = i == 0 ? 2 : i == 1 ? 2 : -2;
            var outline = BrushOf("#1A1533");
            var wrap = new Canvas
            {
                Width = actor.Width, Height = actor.Height,
                HorizontalAlignment = actor.HorizontalAlignment,
                VerticalAlignment = actor.VerticalAlignment,
                RenderTransform = actor.RenderTransform,
                IsHitTestVisible = false,
                Visibility = _xmasHats ? Visibility.Visible : Visibility.Collapsed
            };
            var hat = new Canvas { Width = 56, Height = 46, IsHitTestVisible = false };
            // Plush red velvet Santa hat cone (2-head LINE-sticker bold outline style)
            var redBrush = new LinearGradientBrush(Hex("#F2485B"), Hex("#B81D34"), 65.0);
            redBrush.Freeze();
            hat.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 9,33 C 12,11 26,3 41,11 C 46,14 48,19 46,24 C 41,19 37,19 36,24 C 37,28 38,31 44,33 Z"),
                Fill = redBrush, Stroke = outline, StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round
            });
            // Soft specular highlight on the red cap
            hat.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 17,22 C 20,12 29,9 36,13"),
                Stroke = BrushOf("#55FFD8DF"), StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
            });
            // Fluffy scalloped white fur brim
            hat.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,35 C 6,29 14,28 19,30 C 24,28 31,28 36,30 C 42,28 48,30 48,35 C 48,40 42,41 36,40 C 30,41 22,41 16,40 C 10,41 6,39 6,35 Z"),
                Fill = BrushOf("#FFFDFB"), Stroke = outline, StrokeThickness = 2.4, StrokeLineJoin = PenLineJoin.Round
            });
            // Dangling fluffy pom-pom
            var pom = new System.Windows.Shapes.Ellipse
            {
                Width = 13, Height = 13,
                Fill = BrushOf("#FFFDFB"), Stroke = outline, StrokeThickness = 2.3
            };
            Canvas.SetLeft(pom, 42);
            Canvas.SetTop(pom, 18);
            hat.Children.Add(pom);
            // Tiny golden 4-point star charm on the brim
            hat.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 15,31 Q 16,34 19,35 Q 16,36 15,39 Q 14,36 11,35 Q 14,34 15,31 Z"),
                Fill = BrushOf("#FFE885"), Stroke = BrushOf("#8C5818"), StrokeThickness = 1.0
            });

            var tg = new TransformGroup();
            _hatPopScale[i].ScaleX = _hatPopScale[i].ScaleY = HatBaseScales[i];
            _hatWiggle[i].Angle = HatBaseAngles[i];
            tg.Children.Add(_hatPopScale[i]);
            tg.Children.Add(_hatWiggle[i]);
            tg.Children.Add(_hatPoseOffset[i]);
            hat.RenderTransform = tg;
            Canvas.SetLeft(hat, left);
            Canvas.SetTop(hat, top);
            wrap.Children.Add(hat);
            return wrap;
        }

        private void InitChristmas()
        {
            for (int i = 0; i < 3; i++)
            {
                Image actor = i == 0 ? _hakimiImage : i == 1 ? _dragon : _qwenImage;
                Grid host = i == 0 ? _petHost : i == 1 ? _dragonHost : _qwenHost;
                _santaHats[i] = BuildSantaHat(i, actor);
                Panel.SetZIndex(_santaHats[i], 50);
                host.Children.Add(_santaHats[i]);
            }
            if (_actorsGrid != null)
            {
                _snowLayer = new Canvas { IsHitTestVisible = false, ClipToBounds = false };
                Grid.SetColumnSpan(_snowLayer, 6);
                Panel.SetZIndex(_snowLayer, 90);
                for (int k = 0; k < _flakes.Length; k++)
                {
                    _flakes[k] = new SnowFlake
                    {
                        Seed = (k * 0.61803398875) % 1.0,
                        Speed = 24.0 + (k % 5) * 6.5,
                        Size = k % 3 == 0 ? (6.5 + (k % 3) * 1.8) : (9.5 + (k % 4) * 2.0),
                        Sway = 10.0 + (k % 4) * 5.0,
                        Spin = (k % 2 == 0 ? 1 : -1) * (22.0 + (k % 5) * 9.0)
                    };
                }
                _snowLayer.Children.Add(_snowImage);
                _actorsGrid.Children.Add(_snowLayer);
            }
        }

        private void ToggleSantaHats(bool on)
        {
            _xmasHats = on;
            _hatPopAt = _animClock.Elapsed.TotalSeconds;
            for (int i = 0; i < 3; i++)
            {
                if (_santaHats[i] != null)
                    _santaHats[i].Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void TriggerSnow(double now, double duration, bool announce)
        {
            _nextSnowFrame = _snowStart = now;
            _snowEnd = now + duration;
            _teaSnowTriggered = false;
            int h = ((int)(now * 53)) & 15;
            _nextSnowAt = _snowEnd + 165.0 + h * 10.0;
            if (announce && _acts[0].Pose != "hiss" && _acts[2].Pose != "huff")
            {
                SayExtra(XmasLines[Math.Abs((int)(now * 7)) % XmasLines.Length], "all/xmas", 5.5);
            }
        }

        private DateTime _extraUntil;
        private int _extraSpeaker = -1;
        private void SayExtra(string text, string tag, double seconds)
        {
            _extraSpeaker = tag[0]>='0' && tag[0]<='2' ? tag[0]-'0' : -1;
            PositionBubble();
            _speechText.Text = text;
            _spokenMood = tag;
            _extraUntil = _bubbleAutoHideAt = DateTime.UtcNow.AddSeconds(seconds);
            UpdateBubbleVisibility();
        }

        private void ToggleRhythmMode(bool on)
        {
            _rhythmMode = on;
            if (on) SayExtra("🎵 118 BPM 节拍模式启动，全员跟着点头摇摆！", "all/rhythm", 4.2);
            else SayExtra("🎵 节拍模式已关闭，大家喘口气休息一下～", "all/rhythm", 3.0);
        }

        private void UpdateCountdown(DateTime utc)
        {
            if (_pomoStatus == null) return;
            int seconds = (int)Math.Ceiling(Math.Max(0, (_pomoEnd-utc).TotalSeconds));
            if (seconds == _shownSeconds) return;
            _shownSeconds = seconds;
            _pomoStatus.Header = seconds==0 ? "⏱ 时间到" :
                string.Format("⏱ 剩余 {0:00}:{1:00}（{2}）", seconds/60, seconds%60, _pomoLabel);
            _pomoCancel.IsEnabled = seconds>0;
        }

        private void DismissReminder()
        {
            _pomoAlert.Visibility = Visibility.Collapsed;
            UpdateBubbleVisibility();
        }

        private void StartPomodoro(int seconds, string label)
        {
            DismissReminder();
            _shownSeconds = -1;
            _pomoEnd = DateTime.UtcNow.AddSeconds(seconds);
            _pomoLabel = label;
            SayExtra("🍅 已开启「" + label + "」，到点我们会跳起来提醒你休息哦！", "all/pomo", 4.5);
        }

        private void CancelPomodoro()
        {
            _pomoEnd = DateTime.MinValue;
            _pomoLabel = "";
            SayExtra("🍅 已取消当前番茄钟计时～", "all/pomo", 3.0);
        }

        private bool SkitEligible(int i, bool manual)
        {
            var a=_acts[i];
            return _slots[i].Visibility==Visibility.Visible && !IsSeatAway(i) &&
                (manual || (a.Mood=="happy" && a.Pose=="" && a.LookTarget<0 && (i!=0 || !_airborne)));
        }

        private int _skitCast;
        private bool InSkit(int i) { return (_skitCast & (1<<i)) != 0; }

        private void SetLookAt(int observer, int target, double now, double duration)
        {
            if (observer == target || _slots[observer].Visibility != Visibility.Visible || _slots[target].Visibility != Visibility.Visible) return;
            var a = _acts[observer];
            int dir = RelativeDirection(observer, target);
            a.Direction = dir;
            a.LookTarget = target;
            a.NoticeAt = a.Look = now;
            a.LookEnd = now + duration;
            a.NextRest = Math.Max(a.NextRest, a.LookEnd + 4.0);
        }

        private void TriggerSkit(double now, bool manual)
        {
            bool v0=SkitEligible(0,manual), v1=SkitEligible(1,manual), v2=SkitEligible(2,manual);
            int visCount = (v0 ? 1 : 0) + (v1 ? 1 : 0) + (v2 ? 1 : 0);
            if (visCount < 2)
            {
                if (manual) SayExtra("🎭 需要两位以上小伙伴同屏才能演跨格小剧场哦～", "all/skit", 3.8);
                else _nextSkitAt = now + 45;
                return;
            }
            int chosen = -1;
            for (int step = 1; step <= 3; step++)
            {
                int cand = (_skitKind + step) % 3;
                if ((cand == 0 || cand == 1) && v0 && v1) { chosen = cand; break; }
                if (cand == 2 && v2 && (v0 || v1)) { chosen = cand; break; }
            }
            if (chosen < 0) return;
            _skitKind = chosen;
            _skitAt = now;
            _skitCast = chosen==2 ? 4 | (v0?1:0) | (v1?2:0) : 3;
            if (chosen==0 || _jarPeeking) PositionJar(chosen==0);
            _nextSkitAt = now + 260.0 + (((int)(now * 31)) & 15) * 10.0;
            if (chosen == 0)
            {
                SetLookAt(0, 1, now, 3.0);
                SetLookAt(1, 0, now + 0.35, 2.6);
                SayExtra("👀 哈基米偷偷瞄了一眼 Astra 的星晶瓶，被当场抓包喵✦", "all/skit0", 4.8);
            }
            else if (chosen == 1)
            {
                SetLookAt(0, 1, now, 3.0);
                SetLookAt(1, 0, now, 3.0);
                SayExtra("🐟 哈基米分了半块小鱼干，Astra 回赠了一颗许愿星✧", "all/skit1", 4.8);
            }
            else
            {
                _propTeaAt = now;
                int target = v1 ? 1 : 0;
                SetLookAt(2, target, now, 3.0);
                if (v1) SetLookAt(1, 2, now + 0.2, 2.8);
                if (v0) SetLookAt(0, 2, now + 0.3, 2.7);
                SayExtra("🧋 千问大小姐请大家喝烤珍珠奶茶，全员开心续杯啦！", "all/skit2", 4.8);
            }
        }

        private void TickExtras(double t)
        {
            DateTime utc=DateTime.UtcNow;
            if (_extraUntil!=DateTime.MinValue && utc>=_extraUntil)
            {
                _extraUntil=DateTime.MinValue;
                SyncLine();
            }
            if (_pomoAlert.Visibility==Visibility.Visible && utc>=_alertUntil) DismissReminder();
            if (_jarPeeking && t>=_skitAt+3.2) PositionJar(false);

            // 1. Qwen Christmas milk-tea snowflake easter egg
            if (!_teaSnowTriggered && t >= _snowStart + 7.5 && t < _snowEnd - 3.0
                && _slots[2].Visibility == Visibility.Visible && _acts[2].Mood != "empty")
            {
                _teaSnowTriggered = true;
                _teaSnowAt = t;
                _propTeaAt = t;
                if (_acts[0].Pose != "hiss" && _acts[2].Pose != "huff")
                    SayExtra(TeaSnowLines[Math.Abs((int)(t * 13)) % TeaSnowLines.Length], "2/teasnow", 5.2);
            }
            // 2. Scruff-lift drag complaint
            if (_dragging && _dragStartAt > 0 && !_scruffAnnounced && t - _dragStartAt >= 1.0
                && _slots[0].Visibility == Visibility.Visible)
            {
                _scruffAnnounced = true;
                SayExtra("呜哇别拎后颈皮喵，要搬去哪儿呀！", "0/scruff", 4.0);
            }
            // 3. Periodic cross-pet mini-skit
            if (_nextSkitAt < 0) _nextSkitAt = t + 270.0;
            if (_mode=="live" && t>=_nextSkitAt && !_dragging && t>_skitAt+10)
                TriggerSkit(t,false);
            // 4. Cozy Pomodoro / Eye-care completion
            UpdateCountdown(utc);
            if (_pomoEnd != DateTime.MinValue && utc >= _pomoEnd)
            {
                string doneLabel = _pomoLabel;
                _pomoEnd = DateTime.MinValue;
                _pomoLabel = "";
                _harmonyAt = t;
                for (int k = 0; k < 3; k++)
                {
                    // Busy, exhausted and resting pets join through the group hop without losing their pose.
                    if (_slots[k].Visibility == Visibility.Visible && Free(_acts[k].Mood))
                    {
                        _acts[k].Play("cheer", t, 2.6, false);
                        ApplyPose(k, t);
                    }
                }
                _pomoTitle.Text="✦  "+doneLabel+"结束啦  ✦";
                _alertUntil=utc.AddSeconds(12);
                _pomoAlert.Visibility=Visibility.Visible;
                UpdateBubbleVisibility();
            }
            // 5. Hourly chime & late-night sleep nudge
            CheckChime(DateTime.Now, t);
            // 6. Hakimi x Astra duo interactions & idle nap
            TickDuo(t);
            // 7. Solo character micro-actions
            TickSolo(t);
        }

        private DateTime _lastChimeCheck = DateTime.Now;
        private void CheckChime(DateTime nowLocal, double t)
        {
            double elapsed=(nowLocal-_lastChimeCheck).TotalSeconds;
            _lastChimeCheck=nowLocal;
            if (nowLocal.Hour != _lastChimeHour)
            {
                _lastChimeHour = nowLocal.Hour;
                if (elapsed<=0 || elapsed>60 || nowLocal.Minute!=0) return;
                int hr = nowLocal.Hour;
                if (hr >= 1 && hr <= 4)
                {
                    SayExtra("🌙 已经 " + hr.ToString("00") + ":00 啦，熬夜伤身，快保存好进度去睡觉喵… zZ", "all/sleepNudge", 7.5);
                }
                else if (hr >= 8 && hr <= 23)
                {
                    _harmonyAt = t;
                    SayExtra("🔔 整点报时：" + hr.ToString("00") + ":00 啦！记得喝口水伸个懒腰✦", "all/chime", 6.0);
                }
            }
        }

        private void TickChristmas(double t)
        {
            // 1. Update Santa hats (head tracking + gentle wiggle + pop-in bounce + anti-gravity slip easter egg)
            bool upsideDown = _xmasHats && _airborne && _turnPhase >= 0.96 && _slots[0].Visibility == Visibility.Visible;
            if (upsideDown)
            {
                if (!_wasUpsideDown)
                {
                    _wasUpsideDown = true;
                    _nextHatDropAt = t + 0.55;
                }
                if (_nextHatDropAt > 0 && t >= _nextHatDropAt && t > _hatDropAt + 2.6)
                {
                    _hatDropAt = t;
                    _hatDropAnnounced = false;
                    _nextHatDropAt = t + 38.0 + (((int)(t * 19)) & 7) * 2.0;
                }
            }
            else if (_wasUpsideDown)
            {
                _wasUpsideDown = false;
                _hatDropAt = -100;
                _nextHatDropAt = -1;
                _hatDropX = _hatDropY = 0;
                _hatDropAnnounced = false;
            }
            if (_xmasHats)
            {
                double pop = t - _hatPopAt >= 0 && t - _hatPopAt < .42 ? Bell((t - _hatPopAt) / .42) : 0;
                for (int i = 0; i < 3; i++)
                {
                    if (_santaHats[i] == null || _slots[i].Visibility != Visibility.Visible) continue;
                    string sprite = string.IsNullOrEmpty(_acts[i].Sprite) ? "happy" : _acts[i].Sprite;
                    Point baseEyes = _acts[i].Transition.Eyes("happy");
                    Point curEyes = _acts[i].Transition.Eyes(sprite);
                    double tx = curEyes.X - baseEyes.X;
                    double ty = curEyes.Y - baseEyes.Y;
                    double extraX = 0, extraY = 0, extraAng = 0, catchPop = 0;
                    if (i == 0 && upsideDown && t >= _hatDropAt && t < _hatDropAt + 2.35)
                    {
                        double da = t - _hatDropAt;
                        if (da < 0.65)
                        {
                            // Beat 1: hat slips off upside-down head toward the floor (-Y in rotated local space)
                            double p = da / 0.65;
                            double fall = p * p;
                            extraY = -34.0 * fall;
                            extraX = -6.0 * Math.Sin(p * Math.PI * 0.75);
                            extraAng = 32.0 * fall + 6.0 * Math.Sin(da * 14.0);
                        }
                        else if (da < 1.15)
                        {
                            // Beat 2: panicked hover as she notices and tunes her gravity field
                            double p = (da - 0.65) / 0.50;
                            extraY = -34.0 + 2.8 * Math.Sin(p * Math.PI * 5.0);
                            extraX = -4.5 + 2.2 * Math.Sin(p * Math.PI * 6.0);
                            extraAng = 30.0 + 9.0 * Math.Sin(p * Math.PI * 4.0);
                            if (!_hatDropAnnounced && da >= 0.72)
                            {
                                _hatDropAnnounced = true;
                                SayExtra(HatDropLines[Math.Abs((int)(t * 11)) % HatDropLines.Length], "0/hatdrop", 4.8);
                            }
                        }
                        else if (da < 1.95)
                        {
                            // Beat 3: cyan gravity tractor pull lifts hat smoothly back onto her crown
                            double p = Ease((da - 1.15) / 0.80);
                            extraY = -34.0 * (1.0 - p) + 3.5 * Math.Sin(p * Math.PI);
                            extraX = -4.5 * (1.0 - p);
                            extraAng = 30.0 * (1.0 - p) * Math.Cos(p * Math.PI * 0.5);
                        }
                        else
                        {
                            // Beat 4: snappy bounce as it lands back securely on her head
                            double p = (da - 1.95) / 0.40;
                            catchPop = Bell(p);
                            extraY = 2.5 * catchPop;
                        }
                        _hatDropX = extraX;
                        _hatDropY = extraY;
                    }
                    else if (i == 0)
                    {
                        _hatDropX = _hatDropY = 0;
                    }
                    double rate = extraY != 0 ? 0.45 : 0.22;
                    _hatSmoothX[i] += (tx + extraX - _hatSmoothX[i]) * rate;
                    _hatSmoothY[i] += (ty + extraY - _hatSmoothY[i]) * rate;
                    Vector fOff = FrameHeadOffset(i, sprite, _acts[i].FrameIndex);
                    _hatPoseOffset[i].X = _hatSmoothX[i] + fOff.X;
                    _hatPoseOffset[i].Y = _hatSmoothY[i] + fOff.Y;
                    double pAmt = Math.Max(pop, catchPop);
                    _hatPopScale[i].ScaleX = HatBaseScales[i] * (1.0 + 0.18 * pAmt);
                    _hatPopScale[i].ScaleY = HatBaseScales[i] * (1.0 + 0.12 * pAmt);
                    _hatWiggle[i].Angle = HatBaseAngles[i] + extraAng + 2.2 * Math.Sin(t * 2.3 + i * 1.9);
                }
            }

            // 2. Random seasonal snowfall scheduler
            if (_xmasSnowAuto)
            {
                if (_nextSnowAt < 0) _nextSnowAt = t + 5.0;
                if (t >= _nextSnowAt && t > _snowEnd)
                {
                    double dur = 24.0 + (((int)(t * 17)) & 7) * 1.4;
                    TriggerSnow(t, dur, _mode == "live" && !_showcase);
                }
            }

            // 3. Render pooled vector snowflakes across the pet stage
            if (_snowLayer == null) return;
            bool active = t >= _snowStart && t <= _snowEnd;
            if (!active)
            {
                if (_snowLayer.Visibility == Visibility.Visible)
                {
                    _snowLayer.Visibility = Visibility.Collapsed;
                }
                return;
            }
            if (_snowLayer.Visibility != Visibility.Visible) _snowLayer.Visibility = Visibility.Visible;
            if (t < _nextSnowFrame) return;
            _nextSnowFrame=(Math.Floor(t*30)+1)/30;
            double fadeIn = Math.Min(1.0, (t - _snowStart) / 2.5);
            double fadeOut = Math.Min(1.0, (_snowEnd - t) / 3.5);
            double env = Math.Max(0.0, Math.Min(fadeIn, fadeOut));
            double w = Math.Max(220, Math.Ceiling(_actorsGrid.ActualWidth));
            double h = Math.Max(205, Math.Ceiling(_actorsGrid.ActualHeight));
            int width=(int)Math.Ceiling(w*1.5), height=(int)Math.Ceiling(h*1.5);
            PrepareSnow(width,height);
            Array.Clear(_snowPixels,0,_snowPixels.Length);
            double span = h + 46.0;
            for (int k = 0; k < _flakes.Length; k++)
            {
                SnowFlake f = _flakes[k];
                double phase = ((t - _snowStart) * f.Speed + f.Seed * span) % span;
                double y = phase - 26.0;
                double x = (f.Seed * w + f.Sway * Math.Sin(t * 1.35 + k * 1.7)) % (w + 16.0);
                if (x < -8.0) x += w + 16.0;
                double edge = Math.Min(1.0, Math.Min((phase) / 24.0, (span - phase) / 34.0));
                double op = Math.Max(0.0, Math.Min(0.92, env * edge * (0.62 + 0.30 * Math.Sin(t * 2.1 + k))));
                PaintFlake(k%3==0 ? _snowDotPixels : _snowStarPixels, width,height,
                    x*1.5,y*1.5,f.Size*1.5,(t*f.Spin+k*23)*Math.PI/180,op);
            }
            if (!_snowSurface.TryLock(new Duration(TimeSpan.Zero))) return;
            try
            {
                System.Runtime.InteropServices.Marshal.Copy(_snowPixels,0,_snowSurface.BackBuffer,_snowPixels.Length);
                _snowSurface.AddDirtyRect(new Int32Rect(0,0,width,height));
            }
            finally { _snowSurface.Unlock(); }
        }

        private void InitAccents()
        {
            for (int i=0;i<3;i++)
            {
                _acts[i].Transition=new PoseTransition(i,i==0?_hakimiImage:i==1?_dragon:_qwenImage);
                var items=_acts[i].Accents;
                Canvas layer=i==0?_fxCanvas:i==1?_dragonFx:_qwenFx;
                for(int k=0;k<items.Length;k++) items[k]=new Accent(layer);
            }
            InitChristmas();
        }
        // All effects use the same bounded writer. Optional layers yield to earlier ones.
        private static void Stamp(Accent[] pool, ref int n, DrawingImage art,double x,double y,double size,double opacity,double degrees)
        {
            if (n >= pool.Length) return;
            Accent item = pool[n++];
            double scale=size/20;
            var m=new Matrix(scale,0,0,scale,-size/2,-size/2);
            if(degrees!=0) m.Rotate(degrees);
            m.Translate(x,y);
            item.Motion.Matrix=m;
            if(item.Tile.Source!=art) item.Tile.Source=art;
            item.Tile.Opacity=Math.Min(1,Math.Max(0,opacity));
        }
        private void DrawAccents(int i,double t)
        {
            var a=_acts[i];
            Accent[] pool=a.Accents;
            int n=0;
            double age=t-a.Since, time=t+i*1.1;
            double elapsed=t-a.Start;
            bool flying=i==0 && _airborne;
            bool busy=a.Mood=="working";
            var sigil=i==0?Zap:i==1?Ice:Plum;
            var offset=i==0?_petFloatTransform:i==1?_drift:_qwenDrift;
            double wish=t-_wishAt;
            if (i==1 && wish>=0 && wish<1.65)
            {
                Vector eyes=a.Transition.Eyes(a.Sprite)-a.Transition.Eyes("happy");
                Point end=_wishGuest<0 ? _dragon.RenderTransform.Transform(new Point(129,37)+eyes) : _wishEnd;
                for (int k=0;k<3;k++)
                {
                    double p=(wish-k*.08)/1.12;
                    if (p<0 || p>=1) continue;
                    double arc=Math.Sin(p*Math.PI);
                    double x=104+(end.X-104)*Ease(p)+(_wishGuest<0?53*arc:0);
                    double y=113+(end.Y-113)*p-68*arc;
                    Stamp(pool,ref n,k==0?Star:Ice,x,y,k==0?18+6*arc:10-k*2,1-k*.24,p*290);
                }
                if (wish>=1.12)
                {
                    double p=(wish-1.12)/.53;
                    Stamp(pool,ref n,Ring,end.X,end.Y,12+45*p,1-p,0);
                    Stamp(pool,ref n,Heart,end.X,end.Y-17*p,16,Bell(p),8);
                }
            }
            if(flying && _turnPhase<1)
            {
                // The turn sheds a short arc of sparks, not a full-screen trail.
                for(int k=0;k<5;k++) {
                    double r=Math.PI*(_turnPhase-.065*k);
                    if(r<0) continue;
                    Stamp(pool, ref n,k%2==0?Ice:Star,93+80*Math.Sin(r),91-80*Math.Cos(r),
                        13-k*1.8,Math.Sin(_turnPhase*Math.PI),k*13);
                }
            }
            else if(flying && _xmasHats && t>=_hatDropAt && t<_hatDropAt+2.35)
            {
                double da = t - _hatDropAt;
                double hx = 92 + offset.X - _hatDropX;
                double hy = 152 + offset.Y - _hatDropY;
                if (da >= 0.45 && da < 1.05)
                {
                    double np = (da - 0.45) / 0.60;
                    Stamp(pool, ref n, Notice, 146 + offset.X, 128 + offset.Y - 6 * np, 18, Bell(np), -12);
                }
                if (da >= 0.72 && da < 1.98)
                {
                    double gp = (da - 0.72) / 1.26;
                    double ringP = (da * 2.2) % 1.0;
                    Stamp(pool, ref n, Ring, hx, hy, 26 + 22 * ringP, (1.0 - ringP) * 0.88 * Math.Min(1.0, gp * 4.0), da * 45);
                    for (int k = 0; k < 3; k++)
                    {
                        double ang = da * 7.5 + k * (2.0 * Math.PI / 3.0);
                        double rad = 24.0 * (1.0 - 0.45 * gp) + 4.0 * Math.Sin(da * 10 + k);
                        Stamp(pool, ref n, k == 0 ? Zap : Ice, hx + rad * Math.Cos(ang), hy + rad * Math.Sin(ang), 11, 0.88, ang * 57.3);
                    }
                }
                if (da >= 1.92)
                {
                    double cp = (da - 1.92) / 0.43;
                    Stamp(pool, ref n, Star, 74 + offset.X - 10 * cp, 152 + offset.Y - 8 * cp, 13, 1.0 - cp * cp, 90 * cp);
                    Stamp(pool, ref n, Star, 112 + offset.X + 10 * cp, 154 + offset.Y - 6 * cp, 12, 1.0 - cp * cp, -90 * cp);
                }
            }
            else if(a.Pose=="cheer" && elapsed>=0)
            {
                for(int k=0;k<6;k++)
                {
                    double p=(elapsed-k*.052)/1.52;
                    if(p<0 || p>=1) continue;
                    int side=k%2==0?-1:1;
                    Stamp(pool, ref n,k%3==0?Star:sigil,93+side*(59+17*p+2.4*k),
                        83-4*p*(1-p)*(78-k*5)+12*p,15-k,1-p*p,side*160*p);
                }
            }
            else if(a.Pose=="hiss")
            {
                double huff=Bell((elapsed%1.05)/.42);
                double pulseAge=t-_hissPulse;
                double burst=pulseAge>=0 && pulseAge<.62 ? pulseAge/.62 : -1;
                // Pulsing anime anger mark near her right ear
                Stamp(pool, ref n,AngerVein,148+offset.X,36+offset.Y-3*huff,19+6*huff,.92,10*Math.Sin(elapsed*9));
                // Bristle-burst sparks on entry and every extra jealous tap
                if(burst>=0)
                {
                    for(int k=0;k<4;k++)
                    {
                        double ang=(-135+k*40)*Math.PI/180;
                        double rad=56+34*Ease(burst);
                        Stamp(pool, ref n,k%2==0?Notice:Zap,93+rad*Math.Cos(ang)+offset.X,84+rad*Math.Sin(ang)+offset.Y,
                            16-3*burst,1-burst*burst,ang*180/Math.PI+90);
                    }
                }
                // Rhythmic jealous steam puffs rising around her
                for(int k=0;k<2;k++)
                {
                    double p=((elapsed+k*.52)%1.05)/1.05;
                    double sx=k==0?24:162;
                    Stamp(pool, ref n,Puff,sx+offset.X+(k==0?-10:10)*p,62+offset.Y-36*p,12+5*p,Bell(p),k==0?-18:18);
                }
            }
            else if(a.Pose=="shy")
            {
                double pulseAge=t-_shyPulse;
                double ring=pulseAge>=0 && pulseAge<.72 ? pulseAge/.72 : -1;
                if(ring>=0)
                {
                    for(int k=0;k<4;k++)
                    {
                        double ang=(-150+k*40)*Math.PI/180;
                        double rad=42+32*Ease(ring);
                        Stamp(pool, ref n,k%2==0?Ice:Star,93+rad*Math.Cos(ang)+offset.X,56+rad*Math.Sin(ang)+offset.Y,
                            15-3*ring,1-ring*ring,ang*180/Math.PI);
                    }
                }
                for(int k=0;k<2;k++)
                {
                    double p=((elapsed+k*.55)%1.25)/1.25;
                    double hx=k==0?34:152;
                    Stamp(pool, ref n,k==0?Heart:Star,hx+offset.X+6*Math.Sin(p*4),52+offset.Y-34*p,13+3*Bell(p),Bell(p),k==0?-15:15);
                }
            }
            else if(a.Pose=="huff")
            {
                double pulseAge=t-_huffPulse;
                double gust=pulseAge>=0 && pulseAge<.75 ? pulseAge/.75 : -1;
                if(gust>=0)
                {
                    for(int k=0;k<3;k++)
                    {
                        Stamp(pool, ref n,k==0?Plum:Petal,48-34*Ease(gust)-k*8+offset.X,78-24*gust+k*12+offset.Y,
                            14-2*gust,1-gust*gust,-140*gust+k*35);
                    }
                }
                for(int k=0;k<2;k++)
                {
                    double p=((elapsed+k*.48)%1.1)/1.1;
                    Stamp(pool, ref n,k==0?Petal:Puff,154+offset.X+14*p,54+offset.Y-32*p,12+4*p,Bell(p),24*p);
                }
            }
            else if(a.Pose=="fond" && !a.Quiet)
            {
                for(int k=0;k<3;k++)
                {
                    double p=(elapsed-.27*k)/1.65;
                    if(p<0||p>=1) continue;
                    double x=k==1?24:154;
                    Stamp(pool, ref n,k==2?Star:Heart,x+8*Math.Sin(p*4+k),58-53*p,16+3*k,Math.Sin(Math.PI*p),k==1?-19:15);
                }
            }
            else if(a.Mood=="aba")
            {
                // A single drop lets go of the lower lip every few seconds.
                double p=(time%4.2)/1.12;
                if(p<1)
                {
                    var image=i==0?_hakimiImage:_dragon;
                    Point mouth=image.RenderTransform.Transform(new Point(i==0?99:97,i==0?101:99));
                    Stamp(pool, ref n,Tear,mouth.X+2,mouth.Y+67*p*p,8+4*p,Math.Sin(Math.PI*p),0);
                }
            }
            else if(i>0 && (a.Mood=="empty" || a.Mood=="lowIdle"))
            {
                double p=(time%2.85)/2.85;
                Stamp(pool, ref n,SleepZ,150+18*p,47-39*p,8+7*p,Bell(p),-15+24*p);
            }
            else if (i==0 && a.Mood=="lowIdle")
            {
                double p=(t%3.7)/.9;
                if(p<1) Stamp(pool, ref n,Tear,67-6*p,102+offset.Y+48*p*p,10,Math.Sin(Math.PI*p),9);
            }
            else if(busy && i==1)
            {
                // Inclined near-side orbit; keep the back of the orbit behind her wings.
                for(int k=0;k<6;k++)
                {
                    double u=age*2.22-.112*k;
                    double depth=Math.Sin(u);
                    if(depth<0) continue;
                    double x=85*Math.Cos(u);
                    Stamp(pool, ref n,k==0?Star:Ice,93+x+offset.X,124+offset.Y+depth*46-.23*x,
                        k==0?19:10-k,Math.Min(1,depth*4)*(1-.11*k),u*58);
                }
                double flash=Bell((age%1.45)/.7);
                Stamp(pool, ref n,Ice,80+offset.X,131+offset.Y,11+11*flash,flash,age*80);
            }
            else if (busy && i==2)
            {
                // The nib follows two rows on the scroll, then scatters plum petals.
                double p=(age%2.8)/2.8;
                double sweep=Math.Min(1,(p%0.5)*2.4);
                Point nib=_qwenImage.RenderTransform.Transform(new Point(64+46*sweep,(p<.5?123:128)+1.2*Math.Sin(sweep*11)));
                Stamp(pool, ref n,Star,nib.X+1,nib.Y,12,1-sweep*.5,-19);
                for(int k=0;k<3;k++)
                {
                    double f=(p+k/3.0)%1;
                    Stamp(pool, ref n,k==0?Plum:Petal,153+18*Math.Sin(f*3+k),137-110*f,
                        k==0?16:12,Bell(f),k*55+245*f);
                }
                // Cozy 4080 warm-tea steam while local Qwen is working
                double st=(age%1.9)/1.9;
                if(n<pool.Length) Stamp(pool, ref n,Puff,142+8*Math.Sin(st*4)+offset.X,106-38*st+offset.Y,10+5*st,Bell(st)*.72,14*st);
            }
            else if(busy && i==0)
            {
                double p=(age%1.7)/1.7;
                Point tip=_hakimiImage.RenderTransform.Transform(new Point(85+9*p,115));
                Stamp(pool, ref n,Ice,tip.X+2,tip.Y,10+6*Bell(p),Bell(p),160*p);
            }
            else if(a.Mood=="hungry" && a.Pose=="" && a.Facing==0)
            {
                double p=(time%6.1)/1.9;
                if(p<1)
                {
                    // A little amber double-take, separate from the 5h low-idle illustration.
                    double x=i==0?16:166;
                    Stamp(pool, ref n,Pearl,x,54-21*p,9,Bell(p),0);
                    Stamp(pool, ref n,Star,x+(i==0?13:-13),41-21*p,15,Bell(p),35*p);
                }
            }
            else if(a.Mood=="happy" && a.Pose=="" && a.Facing==0)
            {
                double p=(time%7.8)/1.5;
                if(p<1)
                {
                    double x=i==0?144:i==1?93:135;
                    double y=i==0?51:i==1?111:124;
                    Stamp(pool, ref n,i==2?Ring:i==0?Star:Ice,x+offset.X,y+offset.Y-(i==2?28*p:0),9+8*Bell(p),Bell(p),110*p);
                }
            }
            double touch=t-a.Touch;
            if(touch<1.2 && a.Pose!="fond")
            {
                for(int k=0;k<3;k++)
                {
                    double p=(touch-k*.07)/.86;
                    if(p<0 || p>=1) continue;
                    double side=k==1?1:-1;
                    Stamp(pool, ref n,k==1?Heart:sigil,93+side*(48+24*p+5*k),
                        53+(flying?61:0)-p*42+6*k,14+4*k,1-p,side*55*p);
                }
            }
            if(a.Facing!=0 && n<pool.Length)
            {
                double ageLook=t-a.NoticeAt;
                double pop=Bell(ageLook/.48);
                double strength=Ease(ageLook/.18)*Ease((1.32-ageLook)/.5);
                double height=flying?48+89*_turnPhase:48;
                if(strength>0) Stamp(pool, ref n,Notice,93+a.Facing*(87+3*pop),height+offset.Y,
                    20+6*pop,strength,a.Facing>0?-12:192);
            }
            double hFx=t-_harmonyAt;
            if(hFx>=0 && hFx<1.65 && n+1<pool.Length)
            {
                double hp=hFx/1.65;
                Stamp(pool, ref n,Heart,44+offset.X,56+offset.Y-48*hp,17,Math.Sin(Math.PI*hp),-14);
                Stamp(pool, ref n,Star,142+offset.X,52+offset.Y-52*hp,16,Math.Sin(Math.PI*hp),45*hp);
            }
            double dFx=t-_dizzyAt;
            if(dFx>=0 && dFx<2.6)
            {
                double df=1-Ease((dFx-1.8)/.8);
                for(int k=0;k<3 && n<pool.Length;k++)
                {
                    double ang=dFx*5.4+k*2.094;
                    Stamp(pool, ref n,Star,93+46*Math.Cos(ang)+offset.X,30+11*Math.Sin(ang)+offset.Y,13,df,ang*57);
                }
            }
            if(i==1 && t-_propStarAt>=0 && t-_propStarAt<.95 && n+1<pool.Length)
            {
                double sp=(t-_propStarAt)/.95;
                Stamp(pool, ref n,Ice,168-74*Ease(sp)+offset.X,128-64*sp-26*Math.Sin(sp*Math.PI)+offset.Y,15,Bell(sp),sp*160);
                Stamp(pool, ref n,Star,158-58*Ease(sp)+offset.X,138-52*sp-18*Math.Sin(sp*Math.PI)+offset.Y,12,Bell(sp),-sp*120);
            }
            if(i==2 && t-_propTeaAt>=0 && t-_propTeaAt<.9 && n+1<pool.Length)
            {
                double tp=(t-_propTeaAt)/.9;
                Stamp(pool, ref n,Pearl,144+offset.X,118-56*tp+offset.Y,11,Bell(tp),0);
                Stamp(pool, ref n,Star,128+offset.X,78-36*tp+offset.Y,14,Bell(tp),tp*90);
            }
            if(i==0 && t<_chaseUntil && n<pool.Length)
            {
                double gl=Bell((t%0.65)/0.65);
                Stamp(pool, ref n,Star,93+_chaseTargetX*64+offset.X,36+offset.Y,13+4*gl,gl,t*140);
            }
            if(a.Mood=="happy" && a.Pose=="" && a.Facing==0 && n<pool.Length)
            {
                int hr=DateTime.Now.Hour;
                if(hr<5 || (hr==0 && DateTime.Now.Minute>=30))
                {
                    double zp=(time%6.2)/2.6;
                    if(zp<1) Stamp(pool, ref n,SleepZ,146+14*zp+offset.X,44-32*zp+offset.Y,9+5*zp,Bell(zp)*.75,-12+18*zp);
                }
            }
            double wFx=t-_wakeAt[i];
            if(wFx>=0 && wFx<.75 && n<pool.Length)
            {
                double wp=wFx/.75;
                Stamp(pool, ref n,Notice,146+offset.X,42+offset.Y-14*wp,21,1-wp*wp,-14);
            }
            if(i==1 && _xmasHats && n+1<pool.Length)
            {
                var head = _dragon.RenderTransform;
                Vector eyes = (a.Transition.Eyes(a.Sprite) - a.Transition.Eyes("happy")) + FrameHeadOffset(i, a.Sprite, a.FrameIndex);
                Point left = head.Transform(new Point(54,42) + eyes);
                Point right = head.Transform(new Point(128,40) + eyes);
                double g1 = .5 + .5 * Math.Sin(t * 4.4), g2 = 1 - g1;
                Stamp(pool, ref n, Star, left.X+1, left.Y, 8.5+2.5*g1, .35+.65*g1, t*35);
                Stamp(pool, ref n, Ice, right.X+1, right.Y, 8.5+2.5*g2, .35+.65*g2, -t*35);
            }
            if(i==2 && t-_teaSnowAt>=0 && t-_teaSnowAt<1.35 && n+1<pool.Length)
            {
                double ts = (t - _teaSnowAt) / 1.35;
                if (ts < 0.45)
                {
                    double fp = ts / 0.45;
                    Stamp(pool, ref n, SnowCrystal, 144 + 6 * Math.Sin(fp * 5) + offset.X, 66 + 48 * fp + offset.Y, 12, 1 - 0.3 * fp, fp * 140);
                }
                else
                {
                    double bp = (ts - 0.45) / 0.55;
                    Stamp(pool, ref n, Ice, 138 - 14 * bp + offset.X, 114 - 34 * bp + offset.Y, 12, Bell(bp), bp * 120);
                    Stamp(pool, ref n, SnowCrystal, 150 + 12 * bp + offset.X, 112 - 28 * bp + offset.Y, 10, Bell(bp), -bp * 110);
                }
            }
            if(_rhythmMode && n<pool.Length)
            {
                double np = (t * 0.95 + i * 0.37) % 1.0;
                double nx = (i == 0 ? 148 : i == 1 ? 38 : 146) + 8 * Math.Sin(np * 6.283);
                Stamp(pool, ref n, Note, nx + offset.X, 66 - 46 * np + offset.Y, 14 + 3 * Bell(np), Math.Sin(Math.PI * np) * 0.92, -12 + 24 * Math.Sin(np * 6.283));
            }
            double skFx = t - _skitAt;
            if(InSkit(i) && skFx>=0 && skFx<3.0 && n<pool.Length)
            {
                double sp = (skFx % 1.5) / 1.5;
                if (_skitKind == 0 && i == 1)
                    Stamp(pool, ref n, Star, 42 + offset.X, 54 - 24 * sp + offset.Y, 15, Math.Sin(Math.PI * sp), sp * 90);
                else if (_skitKind == 1 && (i == 0 || i == 1))
                {
                    double ax = i == 0 ? (116 + 56 * sp) : (68 - 56 * sp);
                    double ay = 78 - 32 * Math.Sin(Math.PI * sp);
                    Stamp(pool, ref n, i == 0 ? Heart : Star, ax + offset.X, ay + offset.Y, 14, Math.Sin(Math.PI * sp), (i == 0 ? 1 : -1) * 40 * sp);
                }
                else if (_skitKind == 2)
                {
                    double ax = i == 2 ? (86 - 58 * sp) : (122 - 24 * sp);
                    double ay = 82 - 34 * Math.Sin(Math.PI * sp);
                    Stamp(pool, ref n, i == 2 ? Pearl : Heart, ax + offset.X, ay + offset.Y, 13, Math.Sin(Math.PI * sp), 0);
                }
            }
            for(;n<pool.Length;n++) if(pool[n].Tile.Opacity!=0) pool[n].Tile.Opacity=0;
        }
    }
}
