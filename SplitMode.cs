using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // Free-split satellite windows for Astra (index 1) and Qwen (index 2).
        // When _settings.SplitMode is enabled in Duo/Trio mode, each companion gets her own
        // transparent click-through window that can be dragged independently across any monitor.
        private readonly SplitPodWindow[] _pods = new SplitPodWindow[3];
        private bool _splitApplied;

        private bool IsSplitActive
        {
            get { return _settings != null && _settings.SplitMode && DisplayPair; }
        }

        private sealed class SplitPodWindow : Window
        {
            public readonly int PetIndex;
            public readonly ScaleTransform PodScale;
            public readonly Grid StageGrid;
            public readonly Grid BubbleHost;
            public readonly Border SpeechBubble;
            public readonly Polygon SpeechTail;
            public readonly TextBlock SpeechText;
            public readonly SoloStageOverlay SoloBack;
            public readonly SoloStageOverlay SoloFront;

            public SplitPodWindow(PetWindow owner, int petIndex)
            {
                PetIndex = petIndex;
                Title = petIndex == 1 ? "Astra · 独立窗口" : "千问大小姐 · 独立窗口";
                WindowStyle = WindowStyle.None;
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                ResizeMode = ResizeMode.NoResize;
                ShowInTaskbar = false;
                SizeToContent = SizeToContent.WidthAndHeight;
                Topmost = owner._settings.AlwaysOnTop;

                StackPanel root = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Background = null,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(18, 12, 18, 16)
                };
                PodScale = new ScaleTransform(owner._settings.Scale, owner._settings.Scale);
                root.LayoutTransform = PodScale;

                // Dedicated mini speech bubble right above this companion
                BubbleHost = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Height = 55,
                    Visibility = Visibility.Hidden
                };
                StackPanel bStack = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 2),
                    Cursor = Cursors.Hand
                };
                SpeechBubble = new Border
                {
                    MaxWidth = 276,
                    CornerRadius = new CornerRadius(14),
                    Background = BrushOf(petIndex == 1 ? "#F0142B35" : "#F013243B"),
                    BorderBrush = BrushOf(petIndex == 1 ? "#8C70D8CB" : "#8C7AC4FF"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 6, 12, 6),
                    Effect = new DropShadowEffect
                    {
                        Color = Colors.Black,
                        BlurRadius = 14,
                        ShadowDepth = 3,
                        Opacity = 0.55
                    }
                };
                SpeechText = new TextBlock
                {
                    Text = "",
                    Foreground = BrushOf("#F4F2FF"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center
                };
                SpeechBubble.Child = SpeechText;
                bStack.Children.Add(SpeechBubble);

                SpeechTail = new Polygon
                {
                    Points = new PointCollection { new Point(0, 0), new Point(12, 0), new Point(6, 7) },
                    Fill = SpeechBubble.Background,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                };
                bStack.Children.Add(SpeechTail);
                owner.AttachDragAndClick(bStack, "bubble");
                BubbleHost.Children.Add(bStack);
                root.Children.Add(BubbleHost);

                // Stage grid holding [slot, prop] + per-pod back/front solo overlays
                StageGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
                StageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                SoloBack = new SoloStageOverlay(owner, true, petIndex);
                Grid.SetColumn(SoloBack, 0);
                Grid.SetColumnSpan(SoloBack, 2);
                Panel.SetZIndex(SoloBack, -1);
                StageGrid.Children.Add(SoloBack);

                SoloFront = new SoloStageOverlay(owner, false, petIndex);
                Grid.SetColumn(SoloFront, 0);
                Grid.SetColumnSpan(SoloFront, 2);
                Panel.SetZIndex(SoloFront, 49);
                StageGrid.Children.Add(SoloFront);

                root.Children.Add(StageGrid);
                root.ContextMenu = owner.BuildContextMenu();
                Content = root;
            }
        }

        private static void DetachFromParent(UIElement el)
        {
            if (el == null) return;
            Panel parent = VisualTreeHelper.GetParent(el) as Panel;
            if (parent == null)
            {
                FrameworkElement fe = el as FrameworkElement;
                if (fe != null) parent = fe.Parent as Panel;
            }
            if (parent != null) parent.Children.Remove(el);
        }

        private SplitPodWindow EnsurePod(int idx)
        {
            if (_pods[idx] != null) return _pods[idx];
            var pod = new SplitPodWindow(this, idx);
            _pods[idx] = pod;
            return pod;
        }

        private void ToggleSplitMode(bool enable)
        {
            if (_settings.SplitMode == enable) return;
            if (enable)
            {
                // Cleanly end any active duo skit / nap before detaching into independent windows
                if (_duoNapActive) EndDuoNap(_animClock.Elapsed.TotalSeconds, false);
                if (_duoKind != 0)
                {
                    _duoKind = 0;
                    if (_duoOverlay != null) _duoOverlay.InvalidateVisual();
                }
                // Capture exact current screen position of Astra & Qwen on first split so they unlock right in place!
                CaptureInitialPodPos(1, ref _settings.AstraLeft, ref _settings.AstraTop);
                CaptureInitialPodPos(2, ref _settings.QwenLeft, ref _settings.QwenTop);
            }
            _settings.SplitMode = enable;
            ArrangePets();
            RefreshUiFromState();
            SaveSettings();
            SayExtra(enable
                ? "🧩 已进入自由拆分模式！现在可以把哈基米、Astra、千问分别拖到屏幕任意角落啦喵✦"
                : "🧲 大家重新合体同框啦，又能一起演双人互动和午休咯～", "all/split", 4.5);
        }

        private void CaptureInitialPodPos(int idx, ref double savedLeft, ref double savedTop)
        {
            if (!double.IsNaN(savedLeft) && !double.IsNaN(savedTop)) return;
            if (_slots[idx] == null || _slots[idx].Visibility != Visibility.Visible || !_slots[idx].IsVisible) return;
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                double dpiX = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
                double dpiY = (src != null && src.CompositionTarget != null) ? src.CompositionTarget.TransformToDevice.M22 : 1.0;
                Point pt = _slots[idx].PointToScreen(new Point(0, 0));
                double sc = _settings.Scale;
                savedLeft = (pt.X / dpiX) - 18.0 * sc;
                savedTop = (pt.Y / dpiY) - 67.0 * sc;
            }
            catch { }
        }

        private void ApplySplitLayout()
        {
            bool wantSplit = IsSplitActive;
            if (wantSplit)
            {
                if (!_splitApplied)
                {
                    _splitApplied = true;
                    // Detach Astra (_slots[1] + _star) into Pod 1
                    var pod1 = EnsurePod(1);
                    DetachFromParent(_slots[1]);
                    DetachFromParent(_star);
                    Grid.SetColumn(_slots[1], 0);
                    Grid.SetColumnSpan(_slots[1], 1);
                    Grid.SetColumn(_star, 1);
                    Grid.SetColumnSpan(_star, 1);
                    pod1.StageGrid.Children.Add(_slots[1]);
                    pod1.StageGrid.Children.Add(_star);

                    // Detach Qwen (_slots[2] + _teaCup) into Pod 2
                    var pod2 = EnsurePod(2);
                    DetachFromParent(_slots[2]);
                    DetachFromParent(_teaCup);
                    Grid.SetColumn(_slots[2], 0);
                    Grid.SetColumnSpan(_slots[2], 1);
                    Grid.SetColumn(_teaCup, 1);
                    Grid.SetColumnSpan(_teaCup, 1);
                    pod2.StageGrid.Children.Add(_slots[2]);
                    pod2.StageGrid.Children.Add(_teaCup);
                }

                // In split mode, Astra's star jar and Qwen's milk tea cup always stay beside their owners!
                _star.Visibility = Visibility.Visible;
                _star.RenderTransform = Transform.Identity;
                _star.Margin = new Thickness(-14, 0, 0, 7);
                _teaCup.Visibility = IsQwenVisible ? Visibility.Visible : Visibility.Collapsed;
                _teaCup.Margin = new Thickness(-14, 0, 0, 7);

                // Keep slots comfortably wide in their own pods
                _slots[0].Width = 176;
                _slots[1].Width = 176;
                _slots[2].Width = 176;

                SyncSplitPodWindows();
            }
            else if (_splitApplied)
            {
                _splitApplied = false;
                // Re-attach Astra & Qwen cleanly back to main _actorsGrid
                DetachFromParent(_slots[1]);
                DetachFromParent(_star);
                DetachFromParent(_slots[2]);
                DetachFromParent(_teaCup);

                Grid.SetColumn(_slots[1], 2);
                Grid.SetColumnSpan(_slots[1], 1);
                Grid.SetColumn(_slots[2], 3);
                Grid.SetColumnSpan(_slots[2], 1);
                Grid.SetColumn(_star, 4);
                Grid.SetColumnSpan(_star, 1);
                Grid.SetColumn(_teaCup, 5);
                Grid.SetColumnSpan(_teaCup, 1);

                _actorsGrid.Children.Add(_slots[1]);
                _actorsGrid.Children.Add(_slots[2]);
                _actorsGrid.Children.Add(_star);
                _actorsGrid.Children.Add(_teaCup);

                for (int i = 1; i <= 2; i++)
                {
                    if (_pods[i] != null && _pods[i].IsVisible) _pods[i].Hide();
                }
            }
        }

        private void SyncSplitPodWindows()
        {
            if (!IsSplitActive || !IsLoaded || !string.IsNullOrEmpty(_dumpPreviewPath)) return;

            double baseY = double.IsNaN(Top) ? 300 : Top + Math.Max(0, ActualHeight - 285 * _settings.Scale);
            double baseX = double.IsNaN(Left) ? 300 : Left;

            // Pod 1: Astra
            var pod1 = EnsurePod(1);
            pod1.Topmost = _settings.AlwaysOnTop;
            pod1.PodScale.ScaleX = _settings.Scale;
            pod1.PodScale.ScaleY = _settings.Scale;
            if (_slots[1].Visibility == Visibility.Visible)
            {
                if (!pod1.IsVisible)
                {
                    if (double.IsNaN(_settings.AstraLeft) || double.IsNaN(_settings.AstraTop))
                    {
                        pod1.Left = baseX + 270 * _settings.Scale;
                        pod1.Top = baseY;
                    }
                    else
                    {
                        pod1.Left = _settings.AstraLeft;
                        pod1.Top = _settings.AstraTop;
                    }
                    pod1.Show();
                    ClampPodToDesktop(pod1);
                }
            }
            else if (pod1.IsVisible)
            {
                pod1.Hide();
            }

            // Pod 2: Qwen
            var pod2 = EnsurePod(2);
            pod2.Topmost = _settings.AlwaysOnTop;
            pod2.PodScale.ScaleX = _settings.Scale;
            pod2.PodScale.ScaleY = _settings.Scale;
            if (IsQwenVisible && _slots[2].Visibility == Visibility.Visible)
            {
                if (!pod2.IsVisible)
                {
                    if (double.IsNaN(_settings.QwenLeft) || double.IsNaN(_settings.QwenTop))
                    {
                        pod2.Left = baseX + 540 * _settings.Scale;
                        pod2.Top = baseY;
                    }
                    else
                    {
                        pod2.Left = _settings.QwenLeft;
                        pod2.Top = _settings.QwenTop;
                    }
                    pod2.Show();
                    ClampPodToDesktop(pod2);
                }
            }
            else if (pod2.IsVisible)
            {
                pod2.Hide();
            }

            SyncSplitBubbles();
        }

        private void ResetSplitPositions()
        {
            if (!IsSplitActive) return;
            Rect work = GetPreferredRightMonitorWorkArea();
            UpdateLayout();
            double sc = _settings.Scale;
            double stepX = 275 * sc;
            double bottomY = work.Bottom - 6;

            // Place Qwen (if visible) -> Astra -> Hakimi neatly from right to left along bottom edge
            bool showQ = IsQwenVisible && _pods[2] != null && _pods[2].IsVisible;
            double cursorRight = work.Right - 14;

            if (showQ)
            {
                _pods[2].UpdateLayout();
                double w2 = Math.Max(220 * sc, _pods[2].ActualWidth);
                double h2 = Math.Max(260 * sc, _pods[2].ActualHeight);
                _pods[2].Left = Math.Max(work.Left + 10, cursorRight - w2);
                _pods[2].Top = Math.Max(work.Top + 10, bottomY - h2);
                cursorRight = _pods[2].Left - 8;
            }
            if (_pods[1] != null && _pods[1].IsVisible)
            {
                _pods[1].UpdateLayout();
                double w1 = Math.Max(220 * sc, _pods[1].ActualWidth);
                double h1 = Math.Max(260 * sc, _pods[1].ActualHeight);
                _pods[1].Left = Math.Max(work.Left + 10, cursorRight - w1);
                _pods[1].Top = Math.Max(work.Top + 10, bottomY - h1);
                cursorRight = _pods[1].Left - 8;
            }
            double w0 = Math.Max(stepX, ActualWidth);
            double h0 = Math.Max(260 * sc, ActualHeight);
            Left = Math.Max(work.Left + 10, cursorRight - w0);
            Top = Math.Max(work.Top + 10, bottomY - h0);
            SaveSettings();
        }

        private void ClampPodToDesktop(Window pod)
        {
            if (pod == null || !pod.IsVisible) return;
            pod.UpdateLayout();
            double w = pod.ActualWidth > 10 ? pod.ActualWidth : 260;
            double h = pod.ActualHeight > 10 ? pod.ActualHeight : 280;
            foreach (Forms.Screen sc in Forms.Screen.AllScreens)
            {
                Rect a = GetMonitorWorkAreaDip(sc);
                if (!a.Contains(new Point(pod.Left + w * 0.5, pod.Top + Math.Min(h * 0.5, 140)))) continue;
                pod.Left = Math.Max(a.Left, Math.Min(pod.Left, a.Right - w));
                pod.Top = Math.Max(a.Top, Math.Min(pod.Top, a.Bottom - h));
                return;
            }
            Rect fallback = GetPreferredRightMonitorWorkArea();
            pod.Left = Math.Max(fallback.Left + 10, Math.Min(pod.Left, fallback.Right - w - 10));
            pod.Top = Math.Max(fallback.Top + 10, Math.Min(pod.Top, fallback.Bottom - h - 10));
        }

        private void SyncSplitBubbles()
        {
            if (!IsSplitActive)
            {
                for (int i = 1; i <= 2; i++)
                {
                    if (_pods[i] != null) _pods[i].BubbleHost.Visibility = Visibility.Hidden;
                }
                return;
            }

            bool showAny = _settings.ShowBubble && _pomoAlert.Visibility != Visibility.Visible
                && (_settings.HudPinned || KeepMoodBubble || DateTime.UtcNow <= _bubbleAutoHideAt);
            int speaker = _extraSpeaker >= 0 ? _extraSpeaker : FocusedIndex;
            if (speaker < 0 || speaker > 2) speaker = 0;

            bool speakerOnPod = (speaker == 1 || speaker == 2) && _pods[speaker] != null && _pods[speaker].IsVisible;
            _bubbleHost.Visibility = (showAny && !speakerOnPod) ? Visibility.Visible : Visibility.Hidden;

            for (int i = 1; i <= 2; i++)
            {
                var pod = _pods[i];
                if (pod == null) continue;
                if (showAny && speakerOnPod && speaker == i)
                {
                    pod.SpeechText.Text = _speechText.Text;
                    pod.BubbleHost.Visibility = Visibility.Visible;
                }
                else
                {
                    pod.BubbleHost.Visibility = Visibility.Hidden;
                }
            }
        }

        private void SyncSplitTopmostAndScale()
        {
            for (int i = 1; i <= 2; i++)
            {
                var pod = _pods[i];
                if (pod == null) continue;
                pod.Topmost = _settings.AlwaysOnTop;
                pod.PodScale.ScaleX = _settings.Scale;
                pod.PodScale.ScaleY = _settings.Scale;
                if (pod.IsVisible) ClampPodToDesktop(pod);
            }
        }

        private void SaveSplitPodPositions()
        {
            if (_pods[1] != null && _pods[1].IsVisible)
            {
                _settings.AstraLeft = _pods[1].Left;
                _settings.AstraTop = _pods[1].Top;
            }
            if (_pods[2] != null && _pods[2].IsVisible)
            {
                _settings.QwenLeft = _pods[2].Left;
                _settings.QwenTop = _pods[2].Top;
            }
        }

        private void InvalidateSplitSoloOverlays()
        {
            for (int i = 1; i <= 2; i++)
            {
                var pod = _pods[i];
                if (pod != null && pod.IsVisible)
                {
                    pod.SoloBack.InvalidateVisual();
                    pod.SoloFront.InvalidateVisual();
                }
            }
        }

        private void CloseSplitPods()
        {
            for (int i = 1; i <= 2; i++)
            {
                if (_pods[i] != null)
                {
                    try { _pods[i].Close(); } catch { }
                    _pods[i] = null;
                }
            }
        }
    }
}
