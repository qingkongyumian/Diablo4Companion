using D4Companion.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class BossPartyTrackerWindow
    {
        private sealed record MemberRow(int Index, string DisplayName, string CounterLabel);

        private static readonly string[] BossOptions =
        [
            "督瑞尔", "安达莉尔", "格里戈利", "瓦尔申", "冰中野兽", "齐尔领主", "乌里瓦尔", "憎恨使者"
        ];

        private readonly BossPartyTrackerService _service;
        private bool _suppress;

        public BossPartyTrackerWindow(BossPartyTrackerService service)
        {
            InitializeComponent();
            _service = service;
            BossCombo.ItemsSource = BossOptions;
            _service.StateChanged += OnStateChanged;
            Closed += (_, _) => _service.StateChanged -= OnStateChanged;

            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 24;
            Top = area.Top + 140;

            Render();
        }

        private void OnStateChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(Render);

        private void Render()
        {
            var s = _service.GetSnapshot();
            _suppress = true;
            try
            {
                BossCombo.SelectedItem = BossOptions.FirstOrDefault(b => b == s.BossName) ?? BossOptions[0];
            }
            finally { _suppress = false; }

            SessionSummaryText.Text = $"已刷 {s.TotalRuns} 轮 · 紫装 {s.MythicDrops}";
            string nextName = s.Members.Count > 0 ? s.Members[Math.Clamp(s.CurrentTurnIndex, 0, s.Members.Count - 1)].Name : "我";
            NextTurnText.Text = $"下一轮：{nextName} 放票";

            MembersList.ItemsSource = s.Members.Select((m, idx) => new MemberRow(
                idx,
                idx == s.CurrentTurnIndex ? $"▶ {m.Name}" : m.Name,
                $"已出 {m.SummonsPaid} / 剩 {m.RemainingSets}")).ToList();
        }

        private void BossChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_suppress || BossCombo.SelectedItem is not string boss) return;
            _service.SetBossName(boss);
        }

        private void NextRunClick(object sender, RoutedEventArgs e) => _service.RecordRunForCurrentTurn();

        private void MemberRunClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: MemberRow row })
                _service.RecordRunForMember(row.Index);
        }

        private void MythicPlusClick(object sender, RoutedEventArgs e) => _service.IncrementMythicDrop(1);
        private void UndoClick(object sender, RoutedEventArgs e) => _service.UndoLastRun();
        private void ResetClick(object sender, RoutedEventArgs e) => _service.ResetSession();

        private void CopyReportClick(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(_service.FormatGroupReport(isChinese: true));
                StatusText.Text = "已复制车队战报到剪贴板，可直接发微信/QQ群！";
            }
            catch { }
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
