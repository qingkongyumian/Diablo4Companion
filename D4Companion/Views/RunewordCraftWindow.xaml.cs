using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class RunewordCraftWindow
    {
        private readonly RunewordCraftAnalyzer _analyzer;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly bool _isChinese;
        private bool _suppress;

        public RunewordCraftWindow(
            RunewordCraftAnalyzer analyzer,
            IAffixManager affixManager,
            ISettingsManager settingsManager)
        {
            InitializeComponent();
            WindowIconHelper.Attach(this);
            _analyzer = analyzer;
            _affixManager = affixManager;
            _settingsManager = settingsManager;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh" ||
                         _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

            _suppress = true;
            try
            {
                FilterCombo.ItemsSource = new[]
                {
                    "全部符文",
                    "仅看核心留用与缺口",
                    "仅看可 3 合 1 消耗",
                    "仅看全职业热门"
                };
                FilterCombo.SelectedIndex = 0;
            }
            finally { _suppress = false; }

            RefreshList();
        }

        private void RefreshList()
        {
            var preset = _affixManager.AffixPresets.FirstOrDefault(p =>
                string.Equals(p.Name, _settingsManager.Settings.SelectedAffixPreset, StringComparison.OrdinalIgnoreCase));

            var report = _analyzer.Analyze(_affixManager, preset, _isChinese);
            SummaryText.Text = $"当前 BD 追踪 {report.TotalTrackedRunes} 颗符文（已有 {report.OwnedTrackedRunes} · 缺口 {report.MissingTrackedRunes}） · 可安全 3 合 1 余量 {report.SafeCraftableCopies} 颗（立即合 {report.ThreeToOneBatches} 次）";

            int filterIdx = FilterCombo.SelectedIndex;
            string kw = SearchBox.Text?.Trim() ?? string.Empty;

            var items = report.Entries.Where(e =>
            {
                if (filterIdx == 1 && e.Disposition != RuneDisposition.KeepForActiveBuild && e.Disposition != RuneDisposition.MissingTarget)
                    return false;
                if (filterIdx == 2 && e.Disposition != RuneDisposition.SafeForThreeToOneCraft)
                    return false;
                if (filterIdx == 3 && e.Disposition != RuneDisposition.KeepMetaRuneword)
                    return false;
                if (!string.IsNullOrEmpty(kw) &&
                    !e.DisplayName.Contains(kw, StringComparison.OrdinalIgnoreCase) &&
                    !e.RuneId.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            }).ToList();

            RunesList.ItemsSource = items;
        }

        private void PlusClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: RuneCraftEntry entry })
            {
                _analyzer.SetOwnedCount(entry.RuneId, entry.OwnedCount + 1);
                RefreshList();
            }
        }

        private void MinusClick(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: RuneCraftEntry entry })
            {
                _analyzer.SetOwnedCount(entry.RuneId, Math.Max(0, entry.OwnedCount - 1));
                RefreshList();
            }
        }

        private void FilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_suppress) RefreshList();
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            if (!_suppress) RefreshList();
        }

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
