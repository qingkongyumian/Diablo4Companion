using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Messages;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.WebBridge.Handlers;

public sealed partial class BuildsHubRpcHandler
{
    private readonly Func<DetectedCommunityBuild, Func<object, bool>, Task>? _refreshPage;
    private readonly Action<string, bool>? _publishRefresh;
    private readonly Dictionary<string, RefreshResult> _refreshStatus = new(StringComparer.OrdinalIgnoreCase);
    private volatile bool _refreshing;
    internal bool IsRefreshing => _refreshing;

    internal sealed record RefreshResult(string Status, DateTimeOffset? CheckedAt, string Message);

    private RefreshResult? GetRefreshStatus(ImportedBuild build) =>
        _refreshStatus.GetValueOrDefault(BuildKey(build.Source, build.Id));

    internal async Task RefreshImportedBuildsAsync(CancellationToken cancellationToken)
    {
        // Check each source plan once, even when several of its stages are tracked.
        var builds = ImportedBuilds().Where(build =>
            _affixManager.AffixPresets.Any(preset => TracksBuild(preset, build))).ToArray();
        foreach (var build in builds)
        {
            if (cancellationToken.IsCancellationRequested) break;
            if (_refreshing) break;
            await RefreshBuildAsync(build);
        }
    }

    private Task<RefreshResult> RefreshRequestedBuildAsync(JsonElement? parameters)
    {
        var source = CommunityBuildUrlParser.ParseSourceName(ReadString(parameters, "source"));
        var build = FindBuild(source, ReadString(parameters, "buildId"))
            ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "本地构筑已移除，请重新选择。");
        return RefreshBuildAsync(build);
    }

    private static DetectedCommunityBuild? RefreshTarget(ImportedBuild build)
    {
        string id = Uri.EscapeDataString(build.Id);
        string? url = build.Source switch
        {
            CommunityBuildSource.D2Core => $"https://www.d2core.com/d4/planner?bd={id}",
            CommunityBuildSource.D4Builds => $"https://d4builds.gg/builds/{id}/",
            CommunityBuildSource.Maxroll => $"https://maxroll.gg/d4/planner/{id}",
            _ => build.Url
        };
        var detected = CommunityBuildUrlParser.TryDetect(url);
        return detected?.Source == build.Source ? detected : null;
    }

    internal async Task PullFromSourceAsync(DetectedCommunityBuild target, Func<Func<object, bool>, Task>? foreground = null)
    {
        var existing = FindBuild(target.Source, target.ImportTarget) ?? FindBuild(target.Source, target.DisplayId);
        if (existing != null && (foreground != null || _refreshPage != null) &&
            _affixManager.AffixPresets.Any(preset => TracksBuild(preset, existing)))
        {
            var result = await RefreshBuildAsync(existing, foreground);
            if (result.Status is not ("current" or "updated"))
                throw new WebRpcException(WebRpcErrorCodes.InternalError, result.Message);
        }
        else if (foreground != null)
            await foreground(_ => true);
        else if (_importPage != null)
            await _importPage(target);
        else
            throw new WebRpcException(WebRpcErrorCodes.InternalError, "当前窗口未启用网站导入。");
    }

    private async Task<RefreshResult> RefreshBuildAsync(ImportedBuild build, Func<Func<object, bool>, Task>? foreground = null)
    {
        if (_refreshing)
            return new("busy", null, "已有构筑正在同步，请稍后重试。");

        string key = BuildKey(build.Source, build.Id);
        RefreshResult SetStatus(string status, string message)
        {
            var result = new RefreshResult(status, DateTimeOffset.UtcNow, message);
            _refreshStatus[key] = result;
            _publishRefresh?.Invoke(build.Source.ToString(), status == "updated");
            return result;
        }

        var target = RefreshTarget(build);
        if (foreground == null && (target == null || _refreshPage == null))
            return SetStatus("unavailable", "此构筑缺少可用的来源链接。");

        _refreshing = true;
        ImportedBuild? incoming = null;
        List<(AffixPreset Preset, Stage Before, Stage After, AffixPreset Baseline, AffixPreset Latest)> changes = [];
        bool hasLocalEdits = false;
        try
        {
            bool Accept(object data)
            {
                if (FindBuild(build.Source, build.Id) == null)
                    throw new InvalidDataException("本地构筑已移除，本次同步已停止。");
                var candidate = DescribeBuild(data);
                if (candidate.Source != build.Source || !string.Equals(candidate.Id, build.Id, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("网站返回了另一套构筑，已保留本地版本。");

                // New or reordered stages can be loaded without affecting local presets.
                // If a tracked stage was deleted or its identity is ambiguous, keep the whole old source.
                foreach (var preset in _affixManager.AffixPresets.Where(preset => TracksBuild(preset, build)))
                {
                    var before = ResolveTrackedStage(build.Stages, preset.SourceStageId, preset.SourceVariantName);
                    var after = before == null ? null : MatchUpdatedStage(build.Stages, candidate.Stages, before);
                    if (before == null || after == null)
                        throw new InvalidDataException($"无法确认「{preset.Name}」对应的新版阶段，已保留本地版本。");
                    if (before.Id != after.Id || before.Name != after.Name || preset.SourceStageId != after.Id)
                        changes.Add((preset, before, after, before.Create(preset.Name), after.Create(preset.Name)));
                }

                bool changed = build.Title != candidate.Title || build.Revision != candidate.Revision ||
                    !build.Stages.Select(stage => (stage.Id, stage.Name)).SequenceEqual(candidate.Stages.Select(stage => (stage.Id, stage.Name)));
                if (changed) incoming = candidate;
                return changed;
            }

            if (foreground != null) await foreground(Accept);
            else await _refreshPage!(target!, Accept);

            if (incoming == null && changes.Count == 0)
                return SetStatus("current", "已是最新构筑。");
            incoming ??= build;

            var replacements = new Dictionary<AffixPreset, AffixPreset>();
            foreach (var (preset, before, after, basePreset, sourcePreset) in changes)
            {
                if (!_affixManager.AffixPresets.Contains(preset)) continue;
                var updated = preset.Clone();
                hasLocalEdits |= MergeSourceRules(updated, basePreset, sourcePreset);
                updated.ParagonBoardsList = sourcePreset.ParagonBoardsList;
                updated.ImportedEquipment = sourcePreset.ImportedEquipment;
                updated.TargetSections = sourcePreset.TargetSections;
                updated.SourceClass = sourcePreset.SourceClass ?? updated.SourceClass;
                if (updated.BuildNotes == basePreset.BuildNotes) updated.BuildNotes = sourcePreset.BuildNotes;
                updated.SourceStageId = after.Id;
                if (before.Name != after.Name)
                    updated.ParagonProgressVariantName ??= before.Name;
                updated.SourceVariantName = after.Name;
                updated.LastSyncedAt = DateTimeOffset.UtcNow;
                replacements.Add(preset, updated);
            }

            var presets = _affixManager.AffixPresets;
            for (int i = 0; i < presets.Count; i++)
                if (replacements.TryGetValue(presets[i], out var updated)) presets[i] = updated;

            if (replacements.Count > 0)
            {
                try { _affixManager.SaveAffixPresets(); }
                catch
                {
                    for (int i = 0; i < presets.Count; i++)
                    {
                        var original = replacements.FirstOrDefault(pair => ReferenceEquals(pair.Value, presets[i])).Key;
                        if (original != null) presets[i] = original;
                    }
                    throw;
                }
            }

            string trackingKey = BuildKey(build.Source, build.Url ?? build.Id);
            if (_settingsManager.Settings.LastStageByBuild.TryGetValue(trackingKey, out var lastId) &&
                build.Stages.FirstOrDefault(stage => stage.Id == lastId) is { } previous &&
                MatchUpdatedStage(build.Stages, incoming.Stages, previous) is { } current && current.Id != lastId)
            {
                _settingsManager.Settings.LastStageByBuild[trackingKey] = current.Id;
                _settingsManager.SaveSettings();
            }

            string activeName = _settingsManager.Settings.SelectedAffixPreset;
            if (replacements.Values.Any(preset => preset.Name == activeName))
                WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(
                    new AffixPresetChangedMessageParams { PresetName = activeName }));

            return SetStatus("updated", hasLocalEdits ? "已更新构筑，已保留有本地改动的过滤分类。" : "已更新构筑。");
        }
        catch (Exception error)
        {
            return SetStatus("failed", error.Message);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static bool TracksBuild(AffixPreset preset, ImportedBuild build) =>
        CommunityBuildUrlParser.ParseSourceName(preset.SourceSite) == build.Source &&
        (string.Equals(preset.SourceBuildId, build.Id, StringComparison.OrdinalIgnoreCase) ||
            (build.Url != null && string.Equals(preset.SourceBuildId, build.Url, StringComparison.OrdinalIgnoreCase)));

    internal static Stage? ResolveTrackedStage(Stage[] stages, string? id, string? name)
    {
        var exact = stages.FirstOrDefault(stage => stage.Id == id);
        if (exact != null) return exact;
        var matches = stages.Where(stage => stage.Name == name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    internal static Stage? MatchUpdatedStage(Stage[] before, Stage[] after, Stage previous) =>
        after.FirstOrDefault(stage => stage.Id == previous.Id) ??
        (before.Count(stage => stage.Name == previous.Name) == 1
            ? ResolveTrackedStage(after, null, previous.Name)
            : null);

    internal static bool MergeSourceRules(AffixPreset current, AffixPreset previous, AffixPreset updated)
    {
        bool hasLocalEdits = false;
        List<ItemAffix> Merge(List<ItemAffix> local, List<ItemAffix> baseline, List<ItemAffix> incoming)
        {
            static IEnumerable<string> Keys(List<ItemAffix> items) =>
                items.Select(item => JsonSerializer.Serialize(item)).Order(StringComparer.Ordinal);
            if (Keys(local).SequenceEqual(Keys(baseline))) return incoming;
            hasLocalEdits = true;
            return local;
        }

        current.ItemAffixes = Merge(current.ItemAffixes, previous.ItemAffixes, updated.ItemAffixes);
        current.ItemAspects = Merge(current.ItemAspects, previous.ItemAspects, updated.ItemAspects);
        current.ItemUniques = Merge(current.ItemUniques, previous.ItemUniques, updated.ItemUniques);
        current.ItemSigils = Merge(current.ItemSigils, previous.ItemSigils, updated.ItemSigils);
        current.ItemRunes = Merge(current.ItemRunes, previous.ItemRunes, updated.ItemRunes);
        return hasLocalEdits;
    }
}
