using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace D4Companion.Views
{
    public static class UiMotion
    {
        internal static CustomDialog CreateDialog(string title, bool closeOnEscape = false, Action? onEscapeClose = null)
        {
            var window = Application.Current.MainWindow as MetroWindow;
            var dialog = new CustomDialog(window, new MetroDialogSettings
            {
                AnimateShow = false,
                AnimateHide = SystemParameters.ClientAreaAnimation
            }) { Title = title };
            if (closeOnEscape && window != null)
            {
                dialog.KeyDown += async (_, e) =>
                {
                    if (e.Key != Key.Escape)
                        return;

                    e.Handled = true;
                    if (!e.IsRepeat && dialog.IsHitTestVisible)
                    {
                        dialog.IsHitTestVisible = false;
                        await window.HideMetroDialogAsync(dialog);
                        onEscapeClose?.Invoke();
                    }
                };
            }

            return dialog;
        }

        internal static MetroDialogSettings CreateDestructiveConfirmation(string action, string cancel)
        {
            return new MetroDialogSettings
            {
                AffirmativeButtonText = action,
                NegativeButtonText = cancel,
                DefaultButtonFocus = MessageDialogResult.Negative,
                AnimateShow = false,
                AnimateHide = SystemParameters.ClientAreaAnimation,
                CustomResourceDictionary = new ResourceDictionary
                {
                    ["MahApps.Styles.Button.Dialogs"] = Application.Current.FindResource("UiDangerDialogButton")
                }
            };
        }

        private static readonly Point EntryControlPoint1 = new(0.16, 1);
        private static readonly Point EntryControlPoint2 = new(0.3, 1);
        private static readonly Point StandardControlPoint1 = new(0.25, 0.1);
        private static readonly Point StandardControlPoint2 = new(0.25, 1);

        public static readonly DependencyProperty EnterPanelProperty = DependencyProperty.RegisterAttached(
            "EnterPanel", typeof(bool), typeof(UiMotion), new PropertyMetadata(false, OnEnterPanelChanged));

        public static bool GetEnterPanel(FrameworkElement element) => (bool)element.GetValue(EnterPanelProperty);

        public static void SetEnterPanel(FrameworkElement element, bool value) => element.SetValue(EnterPanelProperty, value);

        public static readonly DependencyProperty AnimateTabProperty = DependencyProperty.RegisterAttached(
            "AnimateTab", typeof(bool), typeof(UiMotion), new PropertyMetadata(false, OnAnimateTabChanged));

        public static bool GetAnimateTab(TabControl tabs) => (bool)tabs.GetValue(AnimateTabProperty);

        public static void SetAnimateTab(TabControl tabs, bool value) => tabs.SetValue(AnimateTabProperty, value);

        private static void OnEnterPanelChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var panel = (FrameworkElement)sender;
            if ((bool)args.NewValue)
                panel.Loaded += EnterPanel;
            else
                panel.Loaded -= EnterPanel;
        }

        private static void EnterPanel(object sender, RoutedEventArgs args)
        {
            if (sender is not FrameworkElement panel)
                return;

            panel.Loaded -= EnterPanel;
            if (!SystemParameters.ClientAreaAnimation)
                return;

            var scale = new ScaleTransform(1, 1);
            var offset = new TranslateTransform();
            var group = new TransformGroup();
            group.Children.Add(scale);
            group.Children.Add(offset);
            panel.RenderTransformOrigin = new Point(0.5, 0.5);
            panel.RenderTransform = group;
            var slide = Entry(12, 0, 240);
            slide.Completed += (_, _) => panel.RenderTransform = null;
            panel.BeginAnimation(UIElement.OpacityProperty, Entry(0, 1, 240));
            offset.BeginAnimation(TranslateTransform.YProperty, slide);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Entry(0.975, 1, 240));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Entry(0.975, 1, 240));
        }

        private static void OnAnimateTabChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            var tabs = (TabControl)sender;
            if ((bool)args.NewValue)
                tabs.SelectionChanged += AnimateTab;
            else
                tabs.SelectionChanged -= AnimateTab;
        }

        private static void AnimateTab(object sender, SelectionChangedEventArgs args)
        {
            if (sender is TabControl { IsLoaded: true } tabs && ReferenceEquals(tabs, args.OriginalSource)
                && tabs.Template?.FindName("PART_SelectedContentHost", tabs) is FrameworkElement content)
            {
                FadeDetail(content);
            }
        }

        internal static void FadeDetail(FrameworkElement element)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                element.BeginAnimation(UIElement.OpacityProperty, null);
                element.RenderTransform = null;
                return;
            }

            var offset = new TranslateTransform();
            element.RenderTransform = offset;
            var slide = Entry(6, 0, 200);
            slide.Completed += (_, _) => element.RenderTransform = null;
            element.BeginAnimation(UIElement.OpacityProperty, Entry(0.62, 1, 200));
            offset.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        internal static DoubleAnimationUsingKeyFrames Entry(double from, double to, int milliseconds) =>
            Spline(from, to, milliseconds, EntryControlPoint1, EntryControlPoint2);

        internal static DoubleAnimationUsingKeyFrames Standard(double from, double to, int milliseconds) =>
            Spline(from, to, milliseconds, StandardControlPoint1, StandardControlPoint2);

        internal static void ScaleProgress(ScaleTransform transform, double to, int milliseconds = 160)
        {
            if (SystemParameters.ClientAreaAnimation)
            {
                transform.BeginAnimation(ScaleTransform.ScaleXProperty, Standard(transform.ScaleX, to, milliseconds));
            }
            else
            {
                transform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                transform.ScaleX = to;
            }
        }

        private static DoubleAnimationUsingKeyFrames Spline(double from, double to, int milliseconds, Point cp1, Point cp2) => new()
        {
            FillBehavior = FillBehavior.Stop,
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)),
                    new KeySpline(cp1, cp2))
            }
        };
    }
}
