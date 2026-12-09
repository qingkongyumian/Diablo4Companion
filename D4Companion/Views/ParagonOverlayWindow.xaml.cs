using D4Companion.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class ParagonOverlayWindow
    {
        private sealed record ClassChoice(string ClassId, string Label);
        private sealed record BoardRow(
            string BoardId,
            string BoardName,
            string GlyphSummary,
            string LegendaryNodeSummary,
            string RouteTip,
            bool IsBoardDone,
            bool IsGlyph46);

        private readonly ParagonGuideService _service;
        private bool _suppress;

        public ParagonOverlayWindow(ParagonGuideService service)
        {
            InitializeComponent();
            _service = service;

            var classes = _service.GetAllClasses().Select(c => new ClassChoice(c.ClassId, c.LabelZh)).ToList();
            ClassCombo.ItemsSource = classes;

            var state = _service.GetStateCopy();
            _suppress = true;
            try
            {
                ClassCombo.SelectedItem = classes.FirstOrDefault(c =>
                    string.Equals(c.ClassId, state.SelectedClassId, StringComparison.OrdinalIgnoreCase)) ?? classes[0];
            }
            finally { _suppress = false; }

            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 22;
            Top = area.Top + 60;

            RenderBoards();
        }

        private void RenderBoards()
        {
            var state = _service.GetStateCopy();
            string classId = (ClassCombo.SelectedItem as ClassChoice)?.ClassId ?? state.SelectedClassId;
            var boards = _service.GetBoardsForClass(classId);

            BoardsList.ItemsSource = boards.Select(b => new BoardRow(
                b.BoardId,
                b.BoardNameZh,
                $"雕文插槽：{b.GlyphNameZh}（目标 15 → {b.TargetGlyphRank} 级）",
                $"传奇节点：{b.LegendaryNodeZh}",
                b.RouteTipZh,
                state.CompletedBoardIds.Contains(b.BoardId),
                state.Glyph46BoardIds.Contains(b.BoardId))).ToList();
        }

        private void ClassChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppress || ClassCombo.SelectedItem is not ClassChoice c) return;
            _service.SetClass(c.ClassId);
            RenderBoards();
        }

        private void BoardDoneClick(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox { DataContext: BoardRow row } cb)
            {
                _service.SetBoardCompleted(row.BoardId, cb.IsChecked == true);
                RenderBoards();
            }
        }

        private void Glyph46Click(object sender, RoutedEventArgs e)
        {
            if (sender is CheckBox { DataContext: BoardRow row } cb)
            {
                _service.SetGlyph46(row.BoardId, cb.IsChecked == true);
                RenderBoards();
            }
        }

        private void OpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (RootCard != null) RootCard.Opacity = e.NewValue;
        }

        private void DragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch (InvalidOperationException) { }
            }
        }

        private void CloseClick(object sender, RoutedEventArgs e) => Hide();

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
            }
        }
    }
}
