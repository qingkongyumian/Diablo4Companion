using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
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
        private readonly Action<string?>? _openBrowserCallback;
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
            string? dataDirectory = null)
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
            dispatcher.RegisterSync("builds.downloadByUrl", DownloadByUrl);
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
            bool isChinese = IsChinese();
            var entries = Directory.Exists(_dataDirectory)
                ? CuratedBuildsCatalog.Load(_dataDirectory)
                : Array.Empty<CuratedBuildEntry>();

            Dictionary<string, LootGuideEntry> guideMap;
            try
            {
                guideMap = Directory.Exists(_dataDirectory)
                    ? LootGuideCatalog.Load(_dataDirectory, isChinese)
                        .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, LootGuideEntry>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                guideMap = new Dictionary<string, LootGuideEntry>(StringComparer.OrdinalIgnoreCase);
            }

            var curatedBuilds = entries.Select(entry =>
            {
                var uniques = entry.CoreUniques.Select(id =>
                {
                    guideMap.TryGetValue($"Uniques:{id}", out var guideEntry);
                    string name = guideEntry?.DisplayName ?? _affixManager.GetUniqueName(id);
                    if (string.IsNullOrWhiteSpace(name)) name = id;
                    string source = guideEntry?.Boss?.GetName(isChinese) ?? (isChinese ? "世界 / 随机掉落" : "General drop");
                    return new { id, name, source };
                }).ToList();

                var aspects = entry.CoreAspects.Select(a =>
                {
                    guideMap.TryGetValue($"Aspects:{a.Id}", out var guideEntry);
                    string name = guideEntry?.DisplayName ?? _affixManager.GetAspectName(a.Id);
                    if (string.IsNullOrWhiteSpace(name)) name = a.Id;
                    string slotName = GetSlotDisplayName(a.Slot, isChinese);
                    return new { id = a.Id, name, slot = a.Slot, slotName };
                }).ToList();

                var portal = CommunityBuildUrlParser.GetPortal(entry.Source);
                return new
                {
                    id = entry.Id,
                    classId = entry.ClassId,
                    className = GetClassDisplayName(entry.ClassId, isChinese),
                    tier = entry.Tier,
                    title = entry.GetName(isChinese),
                    summary = entry.GetSummary(isChinese),
                    playstyleTags = entry.PlaystyleTags,
                    sourceSite = entry.Source.ToString(),
                    sourceName = portal.GetName(isChinese),
                    browseUrl = entry.BrowseUrl,
                    uniques,
                    aspects
                };
            }).ToList();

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
                curatedBuilds,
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

            foreach (var b in _buildsManagerD4Builds.D4BuildsBuilds)
            {
                results.Add(new
                {
                    source = "D4Builds",
                    sourceName = "D4Builds",
                    id = b.Id,
                    name = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name,
                    date = b.Date ?? string.Empty,
                    variants = b.Variants.Select(v => v.Name).Where(v => !string.IsNullOrWhiteSpace(v)).ToList()
                });
            }

            foreach (var b in _buildsManagerMaxroll.MaxrollBuilds)
            {
                results.Add(new
                {
                    source = "Maxroll",
                    sourceName = "Maxroll",
                    id = b.Id,
                    name = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name,
                    date = b.Date ?? string.Empty,
                    variants = b.Data?.Profiles?.Select(p => p.Name).Where(v => !string.IsNullOrWhiteSpace(v)).ToList() ?? new List<string>()
                });
            }

            foreach (var b in _buildsManagerInfinityBuilds.InfinityBuildsBuilds)
            {
                results.Add(new
                {
                    source = "InfinityBuilds",
                    sourceName = "InfinityBuilds",
                    id = string.IsNullOrWhiteSpace(b.Id) ? b.Url : b.Id,
                    name = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name,
                    date = b.Date ?? string.Empty,
                    variants = b.Variants.Select(v => v.Name).Where(v => !string.IsNullOrWhiteSpace(v)).ToList()
                });
            }

            foreach (var b in _buildsManagerMobalytics.MobalyticsBuilds)
            {
                results.Add(new
                {
                    source = "Mobalytics",
                    sourceName = "Mobalytics",
                    id = string.IsNullOrWhiteSpace(b.Id) ? b.Url : b.Id,
                    name = string.IsNullOrWhiteSpace(b.Name) ? b.Id : b.Name,
                    date = b.Date ?? string.Empty,
                    variants = b.Variants.Select(v => v.Name).Where(v => !string.IsNullOrWhiteSpace(v)).ToList()
                });
            }

            return results;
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

        private object DownloadByUrl(JsonElement? parameters)
        {
            string rawUrl = (ReadString(parameters, "url") ?? string.Empty).Trim();
            var detected = DetectWithShorthand(rawUrl)
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "未能识别该链接，请粘贴暗黑核 / D4Builds / Maxroll / Mobalytics / InfinityBuilds 具体配装链接，或输入暗黑核 BD ID。");

            _ = Task.Run(() =>
            {
                switch (detected.Source)
                {
                    case CommunityBuildSource.D2Core:
                        _buildsManagerD2Core.DownloadD2CoreBuild(detected.ImportTarget);
                        break;
                    case CommunityBuildSource.D4Builds:
                        _buildsManagerD4Builds.DownloadD4BuildsBuild(detected.ImportTarget);
                        break;
                    case CommunityBuildSource.InfinityBuilds:
                        _buildsManagerInfinityBuilds.DownloadInfinityBuildsBuild(detected.ImportTarget);
                        break;
                    case CommunityBuildSource.Maxroll:
                        _buildsManagerMaxroll.DownloadMaxrollBuild(detected.ImportTarget);
                        break;
                    case CommunityBuildSource.Mobalytics:
                        _buildsManagerMobalytics.DownloadMobalyticsBuild(detected.ImportTarget);
                        break;
                }
            });

            return new
            {
                started = true,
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
                {
                    var build = _buildsManagerD4Builds.D4BuildsBuilds.FirstOrDefault(b => string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到 D4Builds 本地构筑「{buildId}」。");
                    var variant = build.Variants.FirstOrDefault(v => string.Equals(v.Name, variantName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到分支「{variantName}」。");
                    string baseTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                    resolvedPresetName = EnsureUniquePresetName(!string.IsNullOrWhiteSpace(customName) ? customName : $"{baseTitle} - {variant.Name}");
                    _buildsManagerD4Builds.CreatePresetFromD4BuildsBuild(variant, variant.Name, resolvedPresetName);
                    break;
                }
                case CommunityBuildSource.Maxroll:
                {
                    var build = _buildsManagerMaxroll.MaxrollBuilds.FirstOrDefault(b => string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到 Maxroll 本地构筑「{buildId}」。");
                    string baseTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                    resolvedPresetName = EnsureUniquePresetName(!string.IsNullOrWhiteSpace(customName) ? customName : $"{baseTitle} - {variantName}");
                    _buildsManagerMaxroll.CreatePresetFromMaxrollBuild(build, variantName, resolvedPresetName);
                    break;
                }
                case CommunityBuildSource.InfinityBuilds:
                {
                    var build = _buildsManagerInfinityBuilds.InfinityBuildsBuilds.FirstOrDefault(b =>
                            string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(b.Url, buildId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到 InfinityBuilds 本地构筑「{buildId}」。");
                    var variant = build.Variants.FirstOrDefault(v => string.Equals(v.Name, variantName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到分支「{variantName}」。");
                    string baseTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                    resolvedPresetName = EnsureUniquePresetName(!string.IsNullOrWhiteSpace(customName) ? customName : $"{baseTitle} - {variant.Name}");
                    _buildsManagerInfinityBuilds.CreatePresetFromInfinityBuildsBuild(variant, variant.Name, resolvedPresetName);
                    break;
                }
                case CommunityBuildSource.Mobalytics:
                {
                    var build = _buildsManagerMobalytics.MobalyticsBuilds.FirstOrDefault(b =>
                            string.Equals(b.Id, buildId, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(b.Url, buildId, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到 Mobalytics 本地构筑「{buildId}」。");
                    var variant = build.Variants.FirstOrDefault(v => string.Equals(v.Name, variantName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"未找到分支「{variantName}」。");
                    string baseTitle = string.IsNullOrWhiteSpace(build.Name) ? build.Id : build.Name;
                    resolvedPresetName = EnsureUniquePresetName(!string.IsNullOrWhiteSpace(customName) ? customName : $"{baseTitle} - {variant.Name}");
                    _buildsManagerMobalytics.CreatePresetFromMobalyticsBuild(variant, variant.Name, resolvedPresetName);
                    break;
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

        private static string GetClassDisplayName(string classId, bool isChinese) => (classId ?? string.Empty).ToLowerInvariant() switch
        {
            "barb" => isChinese ? "野蛮人" : "Barbarian",
            "druid" => isChinese ? "德鲁伊" : "Druid",
            "necro" => isChinese ? "死灵法师" : "Necromancer",
            "rogue" => isChinese ? "游侠" : "Rogue",
            "spiritborn" => isChinese ? "魂灵师" : "Spiritborn",
            "paladin" => isChinese ? "圣骑士" : "Paladin",
            "warlock" => isChinese ? "术士" : "Warlock",
            _ => isChinese ? "巫师" : "Sorcerer"
        };

        private static string GetSlotDisplayName(string slot, bool isChinese) => slot switch
        {
            ItemTypeConstants.Helm => isChinese ? "头盔" : "Helm",
            ItemTypeConstants.Chest => isChinese ? "胸甲" : "Chest",
            ItemTypeConstants.Gloves => isChinese ? "手套" : "Gloves",
            ItemTypeConstants.Pants => isChinese ? "裤子" : "Pants",
            ItemTypeConstants.Boots => isChinese ? "靴子" : "Boots",
            ItemTypeConstants.Amulet => isChinese ? "项链" : "Amulet",
            ItemTypeConstants.Ring => isChinese ? "戒指" : "Ring",
            ItemTypeConstants.Weapon => isChinese ? "武器" : "Weapon",
            ItemTypeConstants.Ranged => isChinese ? "远程" : "Ranged",
            ItemTypeConstants.Offhand => isChinese ? "副手" : "Offhand",
            _ => slot
        };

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
