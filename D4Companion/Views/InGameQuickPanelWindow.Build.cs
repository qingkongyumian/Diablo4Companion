using D4Companion.Entities;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace D4Companion.Views;

public partial class InGameQuickPanelWindow
{
    private readonly BuildPageScanner _scanner = new();
    private CancellationTokenSource? _scan;
    private WarPlanPath? _path;
    private int? _destination;
    private int? _suggestion;
    private List<int> _history = [];

    private void CancelActiveScan() => _scan?.Cancel();

    private async void ScanPages(object sender, RoutedEventArgs e)
    {
        if (_scan != null) { _scan.Cancel(); return; }
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        _scan = cancel;
        ScanButton.Content = "停止扫描";
        ReviewBox.IsReadOnly = true;
        AcceptPage.IsEnabled = false;
        ReviewPage.IsEnabled = false;
        int count = 0;
        try
        {
            if (!string.IsNullOrWhiteSpace(ReviewBox.Text))
            {
                PageStatus.Text = "请先确认或清空当前草稿。";
                return;
            }
            PageStatus.Text = "回到游戏依次展示各页，悬停查看详情。60 秒后自动结束。";
            while (!cancel.IsCancellationRequested)
            {
                await Task.Delay(1000, cancel.Token);
                string raw = await Task.Run(_scanner.ReadForeground, cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                int page = _scanner.Collect(raw);
                if (page < 0) continue;
                ReviewPage.SelectedIndex = page;
                ReviewBox.Text = _scanner.Draft(page);
                count = Enumerable.Range(0, 4).Count(i => _scanner.Draft(i).Length > 0);
                PageStatus.Text = $"已识别 {count}/4 页 · 最近为{BuildPageScanner.Pages[page]}。请停止后复核。";
            }
        }
        catch (OperationCanceledException)
        {
            PageStatus.Text = count == 0 ? "未读到页面标题。请确认游戏在前台且显示简中页面。" : $"已采集 {count}/4 页。切换下方页面，删除无关行后逐页确认。";
        }
        catch (Exception ex) { PageStatus.Text = $"扫描中止 · {ex.Message}"; }
        finally
        {
            _scan = null;
            ScanButton.Content = "扫描四页 · 60 秒";
            ReviewBox.IsReadOnly = false;
            AcceptPage.IsEnabled = true;
            ReviewPage.IsEnabled = true;
        }
    }

    private void ReviewChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReviewPage.SelectedIndex < 0) return;
        if (_scan == null && e.RemovedItems.Count > 0 && e.RemovedItems[0] is string old)
            _scanner.Edit(Array.IndexOf(BuildPageScanner.Pages, old), ReviewBox.Text);
        ReviewBox.Text = _scanner.Draft(ReviewPage.SelectedIndex);
    }

    private void ConfirmPage(object sender, RoutedEventArgs e)
    {
        int page = ReviewPage.SelectedIndex;
        if (_scan != null || page < 0 || string.IsNullOrWhiteSpace(ReviewBox.Text)) return;
        try
        {
            var current = _snapshotService.GetSnapshotCopy().ManualSections;
            _snapshotService.SetManualSections(BuildPageScanner.Append(current, page, ReviewBox.Text));
            _scanner.Discard(page);
            ReviewBox.Clear();
            PageStatus.Text = $"已追加到{BuildPageScanner.Pages[page]}。其余草稿不会发给 AI。";
        }
        catch (InvalidOperationException ex) { PageStatus.Text = ex.Message; }
    }

    private void TreeChanged(object sender, SelectionChangedEventArgs e) => LoadPath();

    private void LoadPath()
    {
        if (QuickTree.SelectedItem is not WarPlanGuide tree) return;
        var preset = QuickPresetCombo.SelectedItem as AffixPreset;
        _destination = null;
        _path = new WarPlanPath(tree.Key, preset?.TargetSections?.WarPlans);
        _history = _snapshotService.GetSnapshotCopy().WarPlanProgress.GetValueOrDefault(tree.Key) ?? [];
        DrawPath();
    }

    private void RecordPoint(int? node)
    {
        if (_path == null || QuickTree.SelectedItem is not WarPlanGuide tree) return;
        if (node is int id)
        {
            if (!_path.IsValid(_history) || !_path.CanAdd(_path.Nodes.First(n => n.Id == id), _history)) return;
            _history.Add(id);
        }
        else if (_history.Count > 0) _history.RemoveAt(_history.Count - 1);
        _snapshotService.SavePlanProgress(tree.Key, _history);
        DrawPath();
    }

    private void UndoPoint(object sender, RoutedEventArgs e) => RecordPoint(null);
    private void NextPoint(object sender, RoutedEventArgs e)
    {
        if (_suggestion.HasValue) RecordPoint(_suggestion.Value);
    }

    private void RestoreTarget(object sender, RoutedEventArgs e) => LoadPath();

    private void DrawPath()
    {
        if (_path == null) return;
        PlanMap.Children.Clear();
        var nodes = _path.Nodes;
        bool valid = _path.IsValid(_history);
        int? next = valid ? _path.Next(_history) : null;
        UndoPlan.IsEnabled = _history.Count > 0;

        string treeKey = (QuickTree.SelectedItem as WarPlanGuide)?.Key ?? string.Empty;
        string hint = !valid ? "记录与版本冲突，请撤回" :
            (_path.Target.Count == 0 ? "无目标 · 按游戏现状点图记录" :
             next.HasValue ? $"建议下一点 → {WarPlanPath.GetNodeDisplayName(treeKey, next.Value)}" :
             _path.Target.All(p => _history.Count(v => v == p.Key) >= p.Value) ? "目标已完成" : "路线冲突或预算已满");
        if (valid && !string.IsNullOrEmpty(_path.Error))
            hint = $"{hint} · {_path.Error}";
        IReadOnlyList<int> route = [];
        if (_destination is int destination)
        {
            route = _path.RouteTo(destination, _history);
            next = route.Count == 0 ? null : route[0];
            hint = route.Count > 0 ? $"路径 {string.Join(" → ", route.Select(id => WarPlanPath.GetNodeDisplayName(treeKey, id)))}" :
                _history.Contains(destination) ? "目标已记录" : "互斥或预算不足";
        }
        _suggestion = next;
        ConfirmPlan.IsEnabled = next.HasValue;
        PlanStatus.Text = $"已记 {_history.Count}/{_path.Budget} · {hint}";
        int? focusNodeId = _destination ?? next;
        var focusNode = focusNodeId.HasValue ? nodes.FirstOrDefault(n => n.Id == focusNodeId.Value) : null;
        PlanNodeDetail.Text = focusNode != null && !string.IsNullOrWhiteSpace(focusNode.Name)
            ? $"{focusNode.Name} ({focusNode.Id})：{(string.IsNullOrWhiteSpace(focusNode.Desc) ? "暂无详细说明" : focusNode.Desc)}"
            : "点击节点查看名称、效果与可达路线。";
        static double X(PlanNode n) => 360 + n.X * 0.101;
        static double Y(PlanNode n) => 42 + (n.Y + 1240) * 0.185;
        Brush ColorOf(string key) => (Brush)FindResource(key);
        foreach (var n in nodes)
        foreach (int id in n.Links.Where(id => id > n.Id))
        {
            var end = nodes.First(v => v.Id == id);
            bool lit = (n.Max == 0 || _history.Contains(n.Id)) && (end.Max == 0 || _history.Contains(id));
            PlanMap.Children.Add(new Line { X1 = X(n), Y1 = Y(n), X2 = X(end), Y2 = Y(end),
                Stroke = ColorOf(lit ? "UiBronze" : "UiInputEdge"), StrokeThickness = 4 });
        }
        foreach (var node in nodes)
        {
            int rank = _history.Count(id => id == node.Id);
            int goal = _destination == null ? _path.Target.GetValueOrDefault(node.Id) : route.Contains(node.Id) ? rank + 1 : 0;
            string label = node.Max == 0 ? (node.Id == 565 ? "起点" : "◇") : node.Id.ToString();
            string text = node.Max > 1 ? $"{label}\n{rank}/{(goal > 0 ? goal : node.Max)}" :
                label + (rank > 0 ? "\n✓" : next == node.Id ? "\n↑" : goal > 0 ? "\n·" : "");
            var button = new Button
            {
                Width = 74, Height = 74, Padding = new Thickness(0), FontSize = 27,
                Content = new TextBlock { Text = text, TextAlignment = TextAlignment.Center, FontSize = node.Max > 1 ? 21 : 26, LineHeight = 30 },
                Style = (Style)FindResource("UiButton"),
                Background = ColorOf(next == node.Id ? "UiPrimaryFace" : rank > 0 ? "UiSelected" : "UiInset"),
                Foreground = ColorOf(rank > 0 ? "UiStatusSuccess" : goal > 0 ? "UiFocus" : "UiInk"),
                ToolTip = (string.IsNullOrWhiteSpace(node.Name) ? label : $"{node.Name} ({label})")
                    + $" · 已记 {rank} · 目标 {goal} · 上限 {node.Max}"
                    + (node.Group < 0 ? "" : $" · 互斥组 {node.Group}")
                    + (string.IsNullOrWhiteSpace(node.Desc) ? "" : $"\n{node.Desc}"),
                BorderBrush = ColorOf(next == node.Id || goal > 0 ? "UiBronze" : _path.CanAdd(node, _history) ? "UiInputEdge" : "UiBorder"),
                BorderThickness = new Thickness(3), Focusable = node.Max > 0
            };
            button.Click += (_, _) =>
            {
                if (node.Max == 0) return;
                _destination = node.Id;
                DrawPath();
            };
            Canvas.SetLeft(button, X(node) - 37);
            Canvas.SetTop(button, Y(node) - 37);
            PlanMap.Children.Add(button);
        }
    }
}
