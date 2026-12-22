using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class BuildsHubRpcHandler
    {
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly CharacterSnapshotService _snapshotService;
        private readonly IBuildsManagerD2Core _buildsManagerD2Core;
        private readonly IBuildsManagerD4Builds _buildsManagerD4Builds;
        private readonly IBuildsManagerInfinityBuilds _buildsManagerInfinityBuilds;
        private readonly IBuildsManagerMaxroll _buildsManagerMaxroll;
        private readonly IBuildsManagerMobalytics _buildsManagerMobalytics;
        private readonly RemoteDataSyncService? _remoteDataSyncService;
        private readonly Func<DetectedCommunityBuild, Task>? _importPage;
        private readonly Action<string?>? _openBrowserCallback;
        private readonly Action? _prepareBrowser;
        private readonly string _dataDirectory;

        public BuildsHubRpcHandler(
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            CharacterSnapshotService snapshotService,
            IBuildsManagerD2Core buildsManagerD2Core,
            IBuildsManagerD4Builds buildsManagerD4Builds,
            IBuildsManagerInfinityBuilds buildsManagerInfinityBuilds,
            IBuildsManagerMaxroll buildsManagerMaxroll,
            IBuildsManagerMobalytics buildsManagerMobalytics,
            RemoteDataSyncService? remoteDataSyncService = null,
            Action<string?>? openBrowserCallback = null,
            string? dataDirectory = null,
            Func<DetectedCommunityBuild, Task>? importPage = null,
            Action? prepareBrowser = null)
        {
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _buildsManagerD2Core = buildsManagerD2Core ?? throw new ArgumentNullException(nameof(buildsManagerD2Core));
            _buildsManagerD4Builds = buildsManagerD4Builds ?? throw new ArgumentNullException(nameof(buildsManagerD4Builds));
            _buildsManagerInfinityBuilds = buildsManagerInfinityBuilds ?? throw new ArgumentNullException(nameof(buildsManagerInfinityBuilds));
            _buildsManagerMaxroll = buildsManagerMaxroll ?? throw new ArgumentNullException(nameof(buildsManagerMaxroll));
            _buildsManagerMobalytics = buildsManagerMobalytics ?? throw new ArgumentNullException(nameof(buildsManagerMobalytics));
            _remoteDataSyncService = remoteDataSyncService;
            _importPage = importPage;
            _prepareBrowser = prepareBrowser;
            _openBrowserCallback = openBrowserCallback;
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("builds.getHubData", _ => GetHubData());
            dispatcher.RegisterSync("builds.importCurated", ImportCurated);
            dispatcher.RegisterSync("builds.detectUrl", DetectUrl);
            dispatcher.Register("builds.downloadByUrl", async (parameters, _) => await DownloadByUrlAsync(parameters));
            dispatcher.RegisterSync("builds.createPresetFromLocalBuild", CreatePresetFromLocalBuild);
            dispatcher.RegisterSync("builds.removeLocalBuild", RemoveLocalBuild);
            dispatcher.Register("builds.syncRemoteData", async (_, _) => await SyncRemoteDataAsync().ConfigureAwait(false));
            dispatcher.RegisterSync("builds.openCommunityBrowser", OpenCommunityBrowser);
        }

        private bool IsChinese() =>
            _settingsManager.Settings.SelectedAppLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || _settingsManager.Settings.SelectedAffixLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private object GetHubData()
        {
            _prepareBrowser?.Invoke();
            bool isChinese = IsChinese();
            var portals = CommunityBuildUrlParser.Portals.Select(p => new
            {
                source = p.Source.ToString(),
                name = p.GetName(isChinese),
                browseUrl = p.BrowseUrl,
                hint = p.GetHint(isChinese)
            }).ToList();

            var localBuilds = CollectLocalBuilds();

            return new
            {
                dataVersion = _remoteDataSyncService?.GetLocalCuratedVersion() ?? "local",
                curatedBuilds = Array.Empty<object>(),
                portals,
                localBuilds
            };
        }

        private List<object> CollectLocalBuilds()
        {
            var results = new List<object>();

            foreach (var b in _buildsManagerD2Core.D2CoreBuilds)
            {
                string title = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name;
                results.Add(new
                {
                    source = "D2Core",
                    sourceName = "暗黑核",
                    id = b.Id,
                    name = title,
                    date = b.Date ?? string.Empty,
                    variants = b.Data?.Variants?.Select(v => v.Name).Where(v => !string.IsNullOrWhiteSpace(v)).ToList() ?? new List<string>()
                });
            }

            results.AddRange(ImportedBuilds().Select(b => new
            {
                source = b.Source.ToString(), sourceName = b.Source.ToString(),
                id = b.Id, name = b.Title, date = b.Date,
                variants = b.Stages.Select(stage => stage.Name)
            }));
            return results;
        }

        internal sealed record Stage(string Name, int GearCount, int ParagonCount, Func<string, AffixPreset> Create);
        internal sealed record ImportedBuild(CommunityBuildSource Source, string Id, string? Url, string Title,
            string Date, Stage[] Stages);

        private IEnumerable<ImportedBuild> ImportedBuilds()
        {
            static Stage FromPreset(string name, AffixPreset preset) =>
                new(name, preset.ImportedEquipment?.Count ?? 0, preset.ParagonBoardsList.Sum(g => g.Count),
                    // Do not let the workbench or validation mutate the downloaded template.
                    _ => JsonSerializer.Deserialize<AffixPreset>(JsonSerializer.SerializeToUtf8Bytes(preset))!);

            static ImportedBuild Build(CommunityBuildSource source, string id, string title, string date,
                IEnumerable<Stage> stages, string? url = null) =>
                new(source, string.IsNullOrWhiteSpace(id) ? url ?? "" : id, url,
                    string.IsNullOrWhiteSpace(title) ? id : title, date ?? "",
                    stages.Where(v => !string.IsNullOrWhiteSpace(v.Name)).ToArray());

            foreach (var b in _buildsManagerD4Builds.D4BuildsBuilds)
                yield return Build(CommunityBuildSource.D4Builds, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset)));
            foreach (var b in _buildsManagerMaxroll.MaxrollBuilds)
                yield return Build(CommunityBuildSource.Maxroll, b.Id, b.Name, b.Date,
                    b.Data.Profiles.Select(v => new Stage(v.Name, v.Items.Count(i => i.Key is >= 4 and <= 18 && b.Data.Items.ContainsKey(i.Value)),
                        v.Paragon?.Steps?.LastOrDefault()?.Data?.Boards?.Count ?? 0, name => _buildsManagerMaxroll.BuildProfilePreset(b, v.Name, name))));
            foreach (var b in _buildsManagerInfinityBuilds.InfinityBuildsBuilds)
                yield return Build(CommunityBuildSource.InfinityBuilds, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset)), b.Url);
            foreach (var b in _buildsManagerMobalytics.MobalyticsBuilds)
                yield return Build(CommunityBuildSource.Mobalytics, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset)), b.Url);
        }

        private ImportedBuild? FindBuild(CommunityBuildSource source, string? id) =>
            string.IsNullOrWhiteSpace(id) ? null : ImportedBuilds().FirstOrDefault(b =>
                b.Source == source && (b.Id == id || b.Url == id));

        internal ImportedBuild? FindBuild(AffixPreset preset) =>
            FindBuild(CommunityBuildUrlParser.ParseSourceName(preset.SourceSite), preset.LinkedBuildId ?? preset.SourceBuildId);

        internal string ApplyStage(ImportedBuild build, string variantName, bool activate,
            string? customName = null, AffixPreset? origin = null)
        {
            var stage = build.Stages.FirstOrDefault(v => v.Name == variantName)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到阶段「{variantName}」。");
            bool linked = string.IsNullOrWhiteSpace(customName);
            var previous = linked ? _affixManager.AffixPresets.FirstOrDefault(p =>
                p.LinkedBuildId == build.Id && CommunityBuildUrlParser.ParseSourceName(p.SourceSite) == build.Source) : null;
            string name = previous?.Name ?? EnsureUniquePresetName(linked ? build.Title : customName!);
            var created = stage.Create(name);
            created.Name = name;
            created.SourceSite = build.Source.ToString();
            created.SourceBuildId = string.IsNullOrWhiteSpace(build.Url) ? build.Id : build.Url;
            created.SourceVariantName = stage.Name;
            created.LastSyncedAt = DateTimeOffset.UtcNow;
            created.LinkedBuildId = linked ? build.Id : null;
            created.LootChecklistId = previous?.LootChecklistId ?? Guid.NewGuid();
            created.PreserveProgressFrom(previous ?? origin);
            if (previous != null) created.RestoreStageFilters(previous, refresh: origin == null);
            created.BuildNotes ??= (previous ?? origin)?.BuildNotes;

            var presets = _affixManager.AffixPresets;
            if (previous != null) presets.Remove(previous);
            try
            {
                _affixManager.AddAffixPreset(created);
            }
            catch
            {
                presets.Remove(created);
                if (previous != null) presets.Add(previous);
                throw;
            }
            if (activate) ActivateAndSync(name);
            return name;
        }

        private object ImportCurated(JsonElement? parameters)
        {
            string buildId = (ReadString(parameters, "buildId") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(buildId))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing required parameter \"buildId\".");

            var entry = CuratedBuildsCatalog.Load(_dataDirectory)
                .FirstOrDefault(b => string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到精选构筑「{buildId}」。");

            bool isChinese = IsChinese();
            var preset = CuratedBuildsCatalog.BuildPreset(entry, _affixManager, _settingsManager, isChinese);
            _affixManager.AddAffixPreset(preset);
            _affixManager.SaveLootChecklistProgress();

            bool activate = ReadBool(parameters, "activate") ?? true;
            if (activate)
                ActivateAndSync(preset.Name);

            return new { presetName = preset.Name };
        }

        private object DetectUrl(JsonElement? parameters)
        {
            string rawUrl = (ReadString(parameters, "url") ?? string.Empty).Trim();
            var detected = DetectWithShorthand(rawUrl);
            if (detected == null)
            {
                return new
                {
                    detected = false,
                    source = string.Empty,
                    sourceName = string.Empty,
                    importTarget = string.Empty,
                    displayId = string.Empty,
                    originalUrl = rawUrl
                };
            }

            return new
            {
                detected = true,
                source = detected.Source.ToString(),
                sourceName = detected.SourceDisplayName(IsChinese()),
                importTarget = detected.ImportTarget,
                displayId = detected.DisplayId,
                originalUrl = detected.OriginalUrl
            };
        }

        private async Task<object> DownloadByUrlAsync(JsonElement? parameters)
        {
            string rawUrl = (ReadString(parameters, "url") ?? string.Empty).Trim();
            var detected = DetectWithShorthand(rawUrl)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "未能识别该链接，请粘贴暗黑核 / D4Builds / Maxroll / Mobalytics / InfinityBuilds 具体配装链接，或输入暗黑核 BD ID。");

            if (_importPage == null)
                throw new WebRpcException(WebRpcErrorCodes.InternalError, "当前窗口未启用网站导入。");
            await _importPage(detected);
            return new
            {
                imported = true,
                source = detected.Source.ToString(),
                sourceName = detected.SourceDisplayName(IsChinese()),
                importTarget = detected.ImportTarget,
                displayId = detected.DisplayId
            };
        }

        private object CreatePresetFromLocalBuild(JsonElement? parameters)
        {
            string sourceRaw = (ReadString(parameters, "source") ?? string.Empty).Trim();
            string buildId = (ReadString(parameters, "buildId") ?? string.Empty).Trim();
            string variantName = (ReadString(parameters, "variantName") ?? string.Empty).Trim();
            string customName = (ReadString(parameters, "presetName") ?? string.Empty).Trim();
            bool activate = ReadBool(parameters, "activate") ?? true;

            if (string.IsNullOrWhiteSpace(buildId) || string.IsNullOrWhiteSpace(variantName))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing buildId or variantName.");

            var source = CommunityBuildUrlParser.ParseSourceName(sourceRaw);
            string resolvedPresetName;

            switch (source)
            {
                case CommunityBuildSource.D2Core:
                {
                    var build = _buildsManagerD2Core.D2CoreBuilds.FirstOrDefault(b => string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到暗黑核本地构筑「{buildId}」。");
                    string baseTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                    resolvedPresetName = EnsureUniquePresetName(!string.IsNullOrWhiteSpace(customName) ? customName : $"{baseTitle} - {variantName}");
                    _buildsManagerD2Core.CreatePresetFromD2CoreBuild(build, variantName, resolvedPresetName);
                    break;
                }
                case CommunityBuildSource.D4Builds:
                case CommunityBuildSource.Maxroll:
                case CommunityBuildSource.InfinityBuilds:
                case CommunityBuildSource.Mobalytics:
                {
                    var build = FindBuild(source, buildId)
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到本地构筑「{buildId}」。");
                    return new { presetName = ApplyStage(build, variantName, activate, customName) };
                }
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未知构筑来源「{sourceRaw}」。");
            }

            if (activate)
                ActivateAndSync(resolvedPresetName);

            return new { presetName = resolvedPresetName };
        }

        private object RemoveLocalBuild(JsonElement? parameters)
        {
            string sourceRaw = (ReadString(parameters, "source") ?? string.Empty).Trim();
            string buildId = (ReadString(parameters, "buildId") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(buildId))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing buildId.");

            switch (CommunityBuildUrlParser.ParseSourceName(sourceRaw))
            {
                case CommunityBuildSource.D2Core:
                    _buildsManagerD2Core.RemoveD2CoreBuild(buildId);
                    break;
                case CommunityBuildSource.D4Builds:
                    _buildsManagerD4Builds.RemoveD4BuildsBuild(buildId);
                    break;
                case CommunityBuildSource.InfinityBuilds:
                    _buildsManagerInfinityBuilds.RemoveInfinityBuildsBuild(buildId);
                    break;
                case CommunityBuildSource.Maxroll:
                    _buildsManagerMaxroll.RemoveMaxrollBuild(buildId);
                    break;
                case CommunityBuildSource.Mobalytics:
                    _buildsManagerMobalytics.RemoveMobalyticsBuild(buildId);
                    break;
                default:
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未知构筑来源「{sourceRaw}」。");
            }

            return new { removed = true, source = sourceRaw, buildId };
        }

        private async Task<object> SyncRemoteDataAsync()
        {
            if (_remoteDataSyncService == null)
            {
                return new
                {
                    success = false,
                    anyFileUpdated = false,
                    curatedVersion = "local",
                    message = IsChinese() ? "当前环境未启用云端热更新服务。" : "Cloud sync service unavailable."
                };
            }

            var result = await _remoteDataSyncService.SyncNowAsync(IsChinese()).ConfigureAwait(false);
            return new
            {
                success = result.Success,
                anyFileUpdated = result.AnyFileUpdated,
                curatedVersion = result.CuratedVersion,
                message = result.Message
            };
        }

        private object OpenCommunityBrowser(JsonElement? parameters)
        {
            string? url = ReadString(parameters, "url");
            _openBrowserCallback?.Invoke(url);
            return new
            {
                opened = _openBrowserCallback != null,
                url = url ?? string.Empty
            };
        }

        private void ActivateAndSync(string presetName)
        {
            _settingsManager.Settings.SelectedAffixPreset = presetName;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(presetName);

            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = presetName
            }));
        }

        private string EnsureUniquePresetName(string baseName)
        {
            string candidate = baseName;
            int suffix = 2;
            while (_affixManager.AffixPresets.Any(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                candidate = $"{baseName} ({suffix++})";
            }
            return candidate;
        }

        private static DetectedCommunityBuild? DetectWithShorthand(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
                return null;

            var direct = CommunityBuildUrlParser.TryDetect(rawUrl);
            if (direct != null)
                return direct;

            string trimmed = rawUrl.Trim();
            if (trimmed.Length is >= 4 and <= 16 && trimmed.All(char.IsLetterOrDigit))
            {
                return CommunityBuildUrlParser.TryDetect($"https://www.d2core.com/d4/planner?bd={trimmed}");
            }

            return null;
        }

        private static string? ReadString(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }

        private static bool? ReadBool(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            if (!obj.TryGetProperty(propName, out var el))
                return null;
            return el.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null
            };
        }
    }
}
