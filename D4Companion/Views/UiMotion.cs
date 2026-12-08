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
        internal static CustomDialog CreateDialog(string title, bool closeOnEscape = false)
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

            var offset = new TranslateTransform();
            panel.RenderTransform = offset;
            panel.BeginAnimation(UIElement.OpacityProperty, Entry(0, 1, 280));
            offset.BeginAnimation(TranslateTransform.YProperty, Entry(8, 0, 280));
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
            element.BeginAnimation(UIElement.OpacityProperty,
                SystemParameters.ClientAreaAnimation ? Entry(0.76, 1, 160) : null);
        }

        internal static DoubleAnimationUsingKeyFrames Entry(double from, double to, int milliseconds) => new()
        {
            FillBehavior = FillBehavior.Stop,
            KeyFrames =
            {
                new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)),
                new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)),
                    new KeySpline(EntryControlPoint1, EntryControlPoint2))
            }
        };
    }
}
