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
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace D4Companion.WebBridge.Handlers
{
    public sealed partial class BuildsHubRpcHandler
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
        private readonly Action? _enablePickupCapture;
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
            Action? prepareBrowser = null,
            Func<DetectedCommunityBuild, Func<object, bool>, Task>? refreshPage = null,
            Action<string, bool>? publishRefresh = null,
            Action? enablePickupCapture = null)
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
            _refreshPage = refreshPage;
            _publishRefresh = publishRefresh;
            _enablePickupCapture = enablePickupCapture;
            _openBrowserCallback = openBrowserCallback;
            _dataDirectory = string.IsNullOrWhiteSpace(dataDirectory)
                ? Path.Combine(AppContext.BaseDirectory, "Data")
                : dataDirectory;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            dispatcher.RegisterSync("builds.getHubData", _ => GetHubData());
            dispatcher.Register("builds.refreshCommunityBuild", async (p, _) => await RefreshRequestedBuildAsync(p));
            dispatcher.RegisterSync("builds.importCurated", ImportCurated);
            dispatcher.RegisterSync("builds.detectUrl", DetectUrl);
            dispatcher.Register("builds.downloadByUrl", async (parameters, _) => await DownloadByUrlAsync(parameters));
            dispatcher.RegisterSync("builds.createPresetFromLocalBuild", CreatePresetFromLocalBuild);
            dispatcher.RegisterSync("builds.importStages", ImportStages);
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
            return ImportedBuilds().Select(b =>
            {
                string key = BuildKey(b.Source, b.Url ?? b.Id);
                return (object)new
                {
                    source = b.Source.ToString(),
                    sourceName = b.Source == CommunityBuildSource.D2Core ? "暗黑核" : b.Source.ToString(),
                    id = b.Id, name = b.Title, date = b.Date, url = b.Url,
                    lastStageId = _settingsManager.Settings.LastStageByBuild.GetValueOrDefault(key),
                    sync = GetRefreshStatus(b),
                    variants = b.Stages.Select(stage => stage.Name),
                    stages = b.Stages.Select(stage => new
                    {
                        stage.Id, stage.Name, stage.GearCount, stage.AffixCount, stage.ParagonCount, stage.ParagonPoints,
                        presetName = FindStagePreset(b, stage)?.Name
                    })
                };
            }).ToList();
        }

        internal sealed record Stage(string Id, string Name, int GearCount, int ParagonCount, Func<string, AffixPreset> Create,
            int AffixCount, int ParagonPoints);
        internal sealed record ImportedBuild(CommunityBuildSource Source, string Id, string? Url, string Title,
            string Date, Stage[] Stages, string? Revision = null);

        private static string StageId(object data) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

        private static JsonElement? RawStageField(JsonElement value) =>
            value.ValueKind == JsonValueKind.Undefined ? null : value;

        private static string BuildKey(CommunityBuildSource source, string id) => $"{source}:{id}";

        internal static Dictionary<D2CoreBuildDataVariantJson, string> D2CoreStageIds(D2CoreBuild build)
        {
            var entries = build.Data.Variants.Where(v => v != null).Select(variant => (variant, id: StageId(new
            {
                gear = variant.Gear.OrderBy(pair => pair.Key), paragon = variant.Paragon.OrderBy(pair => pair.Key),
                charms = RawStageField(variant.Charms), skillBar = RawStageField(variant.EquipSkills),
                expertise = RawStageField(variant.Expertise), mercenary = RawStageField(variant.Mercenary),
                skill = RawStageField(variant.Skill), warPlan = RawStageField(variant.WarPlan)
            }))).ToList();
            return Disambiguate(entries, entry => entry.id, entry => entry.variant.Name)
                .ToDictionary(pair => pair.Item.variant, pair => pair.Id);
        }

        private static IEnumerable<(T Item, string Id)> Disambiguate<T>(List<T> entries, Func<T, string> id, Func<T, string> name)
        {
            var shared = entries.GroupBy(id).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
            var used = new Dictionary<string, int>();
            foreach (var item in entries)
            {
                string key = id(item);
                if (shared.Contains(key)) key += ":" + StageId(name(item));
                int number = used.GetValueOrDefault(key);
                used[key] = number + 1;
                yield return (item, number > 0 ? $"{key}:{number}" : key);
            }
        }

        private IEnumerable<ImportedBuild> ImportedBuilds() =>
            _buildsManagerD2Core.D2CoreBuilds.ToArray().Cast<object>().Concat(_buildsManagerD4Builds.D4BuildsBuilds.ToArray())
                .Concat(_buildsManagerMaxroll.MaxrollBuilds.ToArray()).Concat(_buildsManagerInfinityBuilds.InfinityBuildsBuilds.ToArray())
                .Concat(_buildsManagerMobalytics.MobalyticsBuilds.ToArray()).Select(DescribeBuild);

        private ImportedBuild DescribeBuild(object data)
        {
            static Stage FromPreset(string name, AffixPreset preset) =>
                new(StageId(new { preset.ImportedEquipment, preset.ParagonBoardsList, preset.TargetSections,
                        preset.ItemAffixes, preset.ItemAspects, preset.ItemUniques, preset.ItemRunes }),
                    name, preset.ImportedEquipment?.Count ?? 0, preset.ParagonBoardsList.Sum(g => g.Count),
                    _ => JsonSerializer.Deserialize<AffixPreset>(JsonSerializer.SerializeToUtf8Bytes(preset))!,
                    preset.ImportedEquipment?.Values.Sum(gear => gear.Modifiers.Count) ?? 0,
                    preset.ParagonBoardsList.Sum(g => g.Sum(board => board.Nodes.Count(active => active))));

            static ImportedBuild Build(CommunityBuildSource source, string id, string title, string date,
                IEnumerable<Stage> stages, string? url = null) =>
                new(source, string.IsNullOrWhiteSpace(id) ? url ?? "" : id, url,
                    string.IsNullOrWhiteSpace(title) ? id : title, date ?? "",
                    source == CommunityBuildSource.D2Core ? stages.ToArray() :
                        Disambiguate(stages.ToList(), s => s.Id, s => s.Name)
                            .Select(s => s.Item with { Id = s.Id }).ToArray());

            return data switch
            {
                D2CoreBuild b => (Build(CommunityBuildSource.D2Core, b.Id, b.Name, b.Date,
                    D2CoreStageIds(b).Select(pair =>
                    {
                        var v = pair.Key;
                        var boards = v.Paragon.Values.Where(p => !p.Deleted).ToArray();
                        return new Stage(pair.Value, v.Name, v.Gear.Count, boards.Length,
                            name => _buildsManagerD2Core.BuildVariantPreset(b, v, name),
                            v.Gear.Values.Sum(g => g.Mods.Count), boards.Sum(p => p.Data.Distinct().Count()));
                    }))) with { Revision = StageId(b.Data) },
                D4BuildsBuild b => Build(CommunityBuildSource.D4Builds, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset))),
                MaxrollBuild b => Build(CommunityBuildSource.Maxroll, b.Id, b.Name, b.Date,
                    b.Data.Profiles.Select(v =>
                    {
                        var items = v.Items.Where(i => (i.Key is >= 4 and <= 18 or >= 20 and <= 26) && b.Data.Items.ContainsKey(i.Value))
                            .OrderBy(i => i.Key).Select(i => new { Slot = i.Key, Gear = b.Data.Items[i.Value] }).ToArray();
                        var boards = v.Paragon?.Steps?.LastOrDefault()?.Data?.Boards ?? [];
                        return new Stage(StageId(new { items, boards }), v.Name, items.Length, boards.Count,
                            name => _buildsManagerMaxroll.BuildProfilePreset(new MaxrollBuild
                            {
                                Id = b.Id, Name = b.Name, Date = b.Date,
                                Data = new MaxrollBuildDataJson { Items = b.Data.Items, Profiles = [v] }
                            }, v.Name, name),
                            items.Sum(i => i.Gear.Explicits.Count + i.Gear.Implicits.Count + i.Gear.Tempered.Count),
                            boards.Sum(board => board.Nodes.Count(node => node.Value > 0)));
                    })),
                InfinityBuildsBuild b => Build(CommunityBuildSource.InfinityBuilds, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset)), b.Url),
                MobalyticsBuild b => Build(CommunityBuildSource.Mobalytics, b.Id, b.Name, b.Date,
                    b.Variants.Select(v => FromPreset(v.Name, v.AffixPreset)), b.Url),
                _ => throw new InvalidDataException("未知社区构筑格式。")
            };
        }

        internal ImportedBuild? FindBuild(CommunityBuildSource source, string? id) =>
            string.IsNullOrWhiteSpace(id) ? null : ImportedBuilds().FirstOrDefault(b =>
                b.Source == source && (string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase) || b.Url == id));

        internal ImportedBuild? FindBuild(AffixPreset preset) =>
            FindBuild(CommunityBuildUrlParser.ParseSourceName(preset.SourceSite), preset.LinkedBuildId ?? preset.SourceBuildId);

        internal AffixPreset? FindStagePreset(ImportedBuild build, Stage stage)
        {
            var candidates = _affixManager.AffixPresets.Where(p =>
                CommunityBuildUrlParser.ParseSourceName(p.SourceSite) == build.Source &&
                (string.Equals(p.SourceBuildId, build.Id, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(build.Url) && string.Equals(p.SourceBuildId, build.Url, StringComparison.OrdinalIgnoreCase)))).ToList();
            return candidates.FirstOrDefault(p => p.SourceStageId == stage.Id) ??
                (build.Stages.Count(s => s.Name == stage.Name) == 1
                    ? candidates.FirstOrDefault(p => p.SourceStageId == null && p.SourceVariantName == stage.Name)
                    : null);
        }

        internal AffixPreset ImportStage(ImportedBuild build, Stage stage)
        {
            var previous = FindStagePreset(build, stage);
            if (previous != null) return previous;
            var name = EnsureUniquePresetName($"{build.Title} - {stage.Name}");
            var preset = stage.Create(name);
            preset.Name = name;
            preset.SourceSite = build.Source.ToString();
            preset.SourceBuildId = build.Url ?? build.Id;
            preset.SourceVariantName = stage.Name;
            preset.SourceStageId = stage.Id;
            preset.LinkedBuildId = null;
            preset.LootChecklistId = Guid.NewGuid();
            preset.LastSyncedAt = DateTimeOffset.UtcNow;

            var linked = _affixManager.AffixPresets.FirstOrDefault(p =>
                p.LinkedBuildId == build.Id && CommunityBuildUrlParser.ParseSourceName(p.SourceSite) == build.Source);
            if (build.Stages.Count(s => s.Name == stage.Name) == 1 &&
                linked?.InactiveStageFilters?.TryGetValue(stage.Name, out var saved) == true)
            {
                var restored = JsonSerializer.Deserialize<StageFilters>(JsonSerializer.SerializeToUtf8Bytes(saved))!;
                preset.ItemAffixes = restored.Affixes;
                preset.ItemAspects = restored.Aspects;
                preset.ItemUniques = restored.Uniques;
                preset.ItemSigils = restored.Sigils;
                preset.ItemRunes = restored.Runes;
            }
            try
            {
                _affixManager.AddAffixPreset(preset);
            }
            catch
            {
                _affixManager.AffixPresets.Remove(preset);
                throw;
            }
            return preset;
        }

        private object ImportStages(JsonElement? parameters)
        {
            var source = CommunityBuildUrlParser.ParseSourceName(ReadString(parameters, "source"));
            var build = FindBuild(source, ReadString(parameters, "buildId"))
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "本地构筑已变更，请重新选择。");
            if (parameters is not { ValueKind: JsonValueKind.Object } args ||
                !args.TryGetProperty("stageIds", out var ids) || ids.ValueKind != JsonValueKind.Array ||
                ids.EnumerateArray().Any(id => id.ValueKind != JsonValueKind.String))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "请选择要导入的阶段。");
            var selected = ids.EnumerateArray().Select(id => id.GetString()).ToHashSet();
            var stages = build.Stages.Where(stage => selected.Contains(stage.Id)).ToArray();
            var startId = ReadString(parameters, "startStageId");
            if (stages.Length == 0 || stages.Length != selected.Count || (startId != null && !selected.Contains(startId)))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "阶段选择已失效，请重新选择。");

            string? active = null;
            foreach (var stage in stages)
            {
                var preset = ImportStage(build, stage);
                if (stage.Id == startId) active = preset.Name;
            }

            if (active != null)
            {
                _settingsManager.Settings.IsPickupFilterPaused = false;
                ActivateAndSync(active, build, startId);
                _enablePickupCapture?.Invoke();
            }
            return new { activePresetName = active };
        }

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
            await PullFromSourceAsync(detected);

            string? activePresetName = ReadBool(parameters, "activateOnImport") == true
                ? ImportAndStartAll(detected)
                : null;
            return new
            {
                imported = true,
                activePresetName,
                source = detected.Source.ToString(),
                sourceName = detected.SourceDisplayName(IsChinese()),
                importTarget = detected.ImportTarget,
                displayId = detected.DisplayId
            };
        }

        internal string ImportAndStartAll(DetectedCommunityBuild target)
        {
            var build = FindBuild(target.Source, target.ImportTarget) ?? FindBuild(target.Source, target.DisplayId)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "未找到刚下载的构筑，请从已下载列表选择阶段。");
            string key = BuildKey(build.Source, build.Url ?? build.Id);
            var stage = build.Stages.FirstOrDefault(s => s.Id == _settingsManager.Settings.LastStageByBuild.GetValueOrDefault(key))
                ?? build.Stages.FirstOrDefault()
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "下载的构筑没有可用阶段。");
            string? activePresetName = null;
            foreach (var candidate in build.Stages)
            {
                var preset = ImportStage(build, candidate);
                if (candidate.Id == stage.Id) activePresetName = preset.Name;
            }
            _settingsManager.Settings.IsPickupFilterPaused = false;
            ActivateAndSync(activePresetName!, build, stage.Id);
            _enablePickupCapture?.Invoke();
            return activePresetName!;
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

        internal void ActivateAndSync(string presetName, ImportedBuild? build = null, string? stageId = null)
        {
            if (build != null && stageId != null)
                _settingsManager.Settings.LastStageByBuild[BuildKey(build.Source, build.Url ?? build.Id)] = stageId;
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
