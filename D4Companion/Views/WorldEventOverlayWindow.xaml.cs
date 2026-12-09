using D4Companion.Helpers;
using D4Companion.Localization;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace D4Companion.Views
{
    public partial class WorldEventOverlayWindow : Window
    {
        private static readonly double[] OpacitySteps = { 1.0, 0.85, 0.70 };
        private int _opacityIndex;

        public WorldEventOverlayWindow()
        {
            InitializeComponent();
            var area = SystemParameters.WorkArea;
            Left = Math.Max(area.Left + 16, area.Right - Width - 20);
            Top = Math.Max(area.Top + 16, area.Top + 18);
        }

        internal void UpdateEvents(WorldEventsState state, bool isChinese)
        {
            HelltideTime.Text = state.Helltide.FormatCountdown();
            HelltideDot.Fill = (Brush)FindResource(state.Helltide.IsActive ? "UiCrimsonAccent" : "UiStatusWarning");

            BossLabel.Text = $"{TranslationSource.Instance["rsWorldEventWorldBoss"]} · {state.WorldBoss.GetDetail(isChinese)}";
            BossTime.Text = state.WorldBoss.FormatCountdown();
            BossDot.Fill = (Brush)FindResource(state.WorldBoss.IsSoon ? "UiStatusWarning" : "UiBronze");

            LegionTime.Text = state.Legion.FormatCountdown();
            LegionDot.Fill = (Brush)FindResource(state.Legion.IsSoon ? "UiStatusWarning" : "UiStatusInfo");
        }

        private void WindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        }

        private void CycleOpacityClick(object sender, RoutedEventArgs e)
        {
            _opacityIndex = (_opacityIndex + 1) % OpacitySteps.Length;
            Opacity = OpacitySteps[_opacityIndex];
        }

        private void CloseClick(object sender, RoutedEventArgs e) => Close();

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
    }
}
