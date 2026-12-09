using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class ItemComparisonWindow
    {
        private sealed record AffixDisplayRow(string DisplayText, string TagLabel);

        private readonly ItemComparisonService _service;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly bool _isChinese;

        public ItemComparisonWindow(
            ItemComparisonService service,
            IAffixManager affixManager,
            ISettingsManager settingsManager)
        {
            InitializeComponent();
            WindowIconHelper.Attach(this);
            _service = service;
            _affixManager = affixManager;
            _settingsManager = settingsManager;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh" ||
                         _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            _service.ComparisonUpdated += OnComparisonUpdated;
            Closed += (_, _) =>
            {
                _service.ComparisonUpdated -= OnComparisonUpdated;
                _service.SetCaptureMode(CompareCaptureMode.Idle);
            };

            RenderAll();
        }

        private void OnComparisonUpdated(object? sender, EventArgs e)
        {
            Dispatcher.InvokeAsync(RenderAll);
        }

        private void RenderAll()
        {
            var preset = _affixManager.AffixPresets.FirstOrDefault(p =>
                string.Equals(p.Name, _settingsManager.Settings.SelectedAffixPreset, StringComparison.OrdinalIgnoreCase));

            var verdict = _service.Compare(preset, _isChinese);
            VerdictHeadlineText.Text = verdict.Headline;
            VerdictDetailText.Text = verdict.DetailReason;
            VerdictEnchantText.Text = verdict.EnchantTip;
            VerdictEnchantText.Visibility = string.IsNullOrWhiteSpace(verdict.EnchantTip) ? Visibility.Collapsed : Visibility.Visible;

            bool capturing = _service.CaptureMode != CompareCaptureMode.Idle;
            ToggleAutoCaptureButton.Content = capturing
                ? (_isChinese ? "停止对比采集" : "Stop Capture")
                : (_isChinese ? "开始悬停对比采集 (A→B)" : "Start Capture (A->B)");
            CaptureStatusText.Text = _service.CaptureMode switch
            {
                CompareCaptureMode.AutoAlternate => _isChinese ? "采集中：在游戏中依次把鼠标移到装备 A 和装备 B 上即可自动锁定对比。" : "Capturing: hover Item A then Item B in-game.",
                CompareCaptureMode.CaptureA => _isChinese ? "采集中：请在游戏中把鼠标悬停在【装备 A】上。" : "Capturing: hover Item A in-game.",
                CompareCaptureMode.CaptureB => _isChinese ? "采集中：请在游戏中把鼠标悬停在【装备 B】上。" : "Capturing: hover Item B in-game.",
                _ => _isChinese ? "待机：点击「开始悬停对比采集」，依次滑过两件装备即可对比（零内存读取）。" : "Idle: click Start Capture to compare two hovered items."
            };

            RenderSlot(_service.SlotA, "A", verdict.ScoreA, SlotAHeaderText, SlotAList);
            RenderSlot(_service.SlotB, "B", verdict.ScoreB, SlotBHeaderText, SlotBList);
        }

        private void RenderSlot(ComparedItemSlot? slot, string label, double score, System.Windows.Controls.TextBlock header, System.Windows.Controls.ListBox list)
        {
            if (slot == null)
            {
                header.Text = _isChinese ? $"装备 {label}（等待采集）" : $"Item {label} (Empty)";
                list.ItemsSource = null;
                return;
            }

            header.Text = _isChinese
                ? $"装备 {label} · {slot.ItemType} · 装等 {slot.ItemPower} · {score:F1} 分"
                : $"Item {label} · {slot.ItemType} · IP {slot.ItemPower} · {score:F1}";

            list.ItemsSource = slot.Affixes.Select(a =>
            {
                string tag = a.IsGreater
                    ? (a.IsTargetMatch ? "★太古命中" : "★太古")
                    : a.IsTempered ? "回火"
                    : a.IsTargetMatch ? "✔ 命中 BD"
                    : "可洗掉";
                return new AffixDisplayRow(a.DisplayText, tag);
            }).ToList();
        }

        private void ToggleAutoCaptureClick(object sender, RoutedEventArgs e)
        {
            _service.SetCaptureMode(_service.CaptureMode == CompareCaptureMode.Idle
                ? CompareCaptureMode.AutoAlternate
                : CompareCaptureMode.Idle);
        }

        private void CaptureAClick(object sender, RoutedEventArgs e) => _service.SetCaptureMode(CompareCaptureMode.CaptureA);
        private void CaptureBClick(object sender, RoutedEventArgs e) => _service.SetCaptureMode(CompareCaptureMode.CaptureB);
        private void SwapClick(object sender, RoutedEventArgs e) => _service.SwapSlots();
        private void ClearClick(object sender, RoutedEventArgs e) => _service.Clear();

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
