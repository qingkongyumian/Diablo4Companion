using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.WebBridge.Handlers
{
    public sealed class AdvisorRpcHandler : IDisposable
    {
        private readonly CharacterSnapshotService _snapshotService;
        private readonly IAffixManager _affixManager;
        private readonly ISettingsManager _settingsManager;
        private readonly Action<string, object?>? _publishEvent;
        private readonly Action<string>? _copyClipboard;
        private readonly Dictionary<string, BuildPageScanner> _drafts = new(StringComparer.OrdinalIgnoreCase);
        private string? _scanProfile;

        // All draft access is serialized with scan replacement and confirmation.
        private BuildPageScanner ScannerFor(string profile)
        {
            if (!_drafts.TryGetValue(profile, out var scanner))
                _drafts[profile] = scanner = new BuildPageScanner();
            return scanner;
        }

        internal void ForgetProfile(string name)
        {
            lock (_scanLock)
            {
                _drafts.Remove(name);
                if (string.Equals(name, _scanProfile, StringComparison.OrdinalIgnoreCase))
                {
                    _scanCts?.Cancel();
                    _scanCts = null;
                    _scanProfile = null;
                    _scanStatus = "尚未扫描";
                }
            }
        }

        private string CheckProfile(JsonElement? parameters)
        {
            var active = _snapshotService.ActiveProfileName;
            if (ReadString(parameters, "profile") is string expected && expected != active)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "角色已切换，请重新核对当前档案。");
            return active;
        }
        private readonly object _scanLock = new();

        private CancellationTokenSource? _scanCts;
        private string _scanStatus = "尚未扫描 · 点击“扫描游戏四页”后切回游戏依次打开护身符/技能/巅峰/战争计划页面";

        public AdvisorRpcHandler(
            CharacterSnapshotService snapshotService,
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            Action<string, object?>? publishEvent = null,
            Action<string>? copyClipboard = null)
        {
            _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
            _affixManager = affixManager ?? throw new ArgumentNullException(nameof(affixManager));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _publishEvent = publishEvent;
            _copyClipboard = copyClipboard;
        }

        public void RegisterAll(WebRpcDispatcher dispatcher)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);

            dispatcher.RegisterSync("advisor.getState", _ => BuildStatePayload());
            dispatcher.RegisterSync("advisor.generatePrompt", GeneratePrompt);
            dispatcher.RegisterSync("advisor.copyPrompt", CopyPrompt);
            dispatcher.RegisterSync("advisor.copyGapReport", CopyGapReport);
            dispatcher.Register("advisor.openChatGpt", async (p, _) => await OpenChatGptAsync(p).ConfigureAwait(false));
            dispatcher.Register("advisor.askCodex", AskCodexAsync);
            dispatcher.Register("advisor.askOpenAi", AskOpenAiAsync);
            dispatcher.RegisterSync("advisor.saveManualSections", SaveManualSections);
            dispatcher.RegisterSync("advisor.startPageScan", _ => StartPageScan());
            dispatcher.RegisterSync("advisor.stopPageScan", _ => StopPageScan());
            dispatcher.RegisterSync("advisor.confirmPageDraft", ConfirmPageDraft);
        }

        public object BuildStatePayload()
        {
            string profile = _snapshotService.ActiveProfileName;
            var snap = _snapshotService.GetSnapshotCopy();
            string? openAiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            string? openAiModel = Environment.GetEnvironmentVariable("D4COMPANION_OPENAI_MODEL");
            bool hasCodex = CodexBuildAdvisor.FindInstallation() != null;

            string[] drafts;
            bool isScanning;
            string status;
            lock (_scanLock)
            {
                var scanner = ScannerFor(profile);
                drafts = Enumerable.Range(0, BuildPageScanner.Pages.Length)
                    .Select(i => scanner.Draft(i))
                    .ToArray();
                isScanning = _scanProfile == profile && _scanCts != null && !_scanCts.IsCancellationRequested;
                status = _scanProfile == null || _scanProfile == profile ? _scanStatus : "当前角色未在扫描";
            }

            return new
            {
                profile,
                hasCodex,
                hasOpenAi = !string.IsNullOrWhiteSpace(openAiKey) && !string.IsNullOrWhiteSpace(openAiModel),
                openAiModel = openAiModel ?? string.Empty,
                pages = BuildPageScanner.Pages,
                isScanningPages = isScanning,
                scanStatus = status,
                pageDrafts = drafts,
                manualSections = new
                {
                    charms = snap.ManualSections.Charms,
                    skills = snap.ManualSections.Skills,
                    paragon = snap.ManualSections.Paragon,
                    warPlans = snap.ManualSections.WarPlans
                }
            };
        }

        private (string Prompt, string TextReport) BuildPromptPayload(JsonElement? parameters)
        {
            AffixPreset? preset = ResolvePreset(ReadString(parameters, "presetName"));
            var snap = _snapshotService.GetSnapshotCopy();
            string? context = ReadString(parameters, "context");
            AdviceDetail detail = ParseDetail(ReadString(parameters, "detail"));
            AdviceFocus focus = ParseFocus(ReadString(parameters, "focus"));
            string? focusSlot = ReadString(parameters, "focusSlot");

            bool isChinese = IsChinese();
            string dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            var report = CharacterUpgradeDiagnostics.Analyze(snap, preset, _affixManager, isChinese, dataDir);
            if (focus == AdviceFocus.SlotOnly && string.IsNullOrWhiteSpace(focusSlot))
            {
                focusSlot = report.WorstGapSlot?.SlotKey;
            }

            var history = ParseHistory(parameters);
            string prompt = BuildAdvicePrompt.Create(
                preset,
                snap,
                _affixManager,
                context,
                detail,
                focus,
                focusSlot,
                history);

            return (prompt, report.FormatTextReport(isChinese));
        }

        private object GeneratePrompt(JsonElement? parameters)
        {
            var (prompt, textReport) = BuildPromptPayload(parameters);
            return new
            {
                prompt,
                charCount = prompt.Length,
                textReport
            };
        }

        private object CopyPrompt(JsonElement? parameters)
        {
            var (prompt, _) = BuildPromptPayload(parameters);
            if (_copyClipboard == null)
                throw new WebRpcException(WebRpcErrorCodes.InternalError, "Clipboard action is not configured.");

            _copyClipboard(prompt);
            return new
            {
                copied = true,
                charCount = prompt.Length,
                prompt
            };
        }

        private object CopyGapReport(JsonElement? parameters)
        {
            var (_, textReport) = BuildPromptPayload(parameters);
            if (_copyClipboard == null)
                throw new WebRpcException(WebRpcErrorCodes.InternalError, "Clipboard action is not configured.");

            _copyClipboard(textReport);
            return new
            {
                copied = true,
                text = textReport
            };
        }

        private async Task<object?> OpenChatGptAsync(JsonElement? parameters)
        {
            var (prompt, _) = BuildPromptPayload(parameters);
            _copyClipboard?.Invoke(prompt);
            bool desktop = await ChatGptLauncher.OpenAsync().ConfigureAwait(false);
            return new
            {
                copied = true,
                desktop,
                charCount = prompt.Length
            };
        }

        private async Task<object?> AskCodexAsync(JsonElement? parameters, CancellationToken ct)
        {
            var installation = CodexBuildAdvisor.FindInstallation()
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "未找到已登录的 Codex CLI，请先安装并登录 Codex，或使用“复制完整 AI 提问”。");

            var (prompt, _) = BuildPromptPayload(parameters);
            var answer = await CodexBuildAdvisor.AskAsync(installation, prompt, ct).ConfigureAwait(false);
            return new
            {
                text = answer.Text,
                sources = answer.Sources.Select(s => new { title = s.Title, url = s.Url }).ToList()
            };
        }

        private async Task<object?> AskOpenAiAsync(JsonElement? parameters, CancellationToken ct)
        {
            string? key = ReadString(parameters, "apiKey");
            if (string.IsNullOrWhiteSpace(key))
                key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");

            string? model = ReadString(parameters, "model");
            if (string.IsNullOrWhiteSpace(model))
                model = Environment.GetEnvironmentVariable("D4COMPANION_OPENAI_MODEL");

            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(model))
            {
                throw new WebRpcException(
                    WebRpcErrorCodes.InvalidParams,
                    "未配置 OPENAI_API_KEY 与 D4COMPANION_OPENAI_MODEL，可在设置中配置环境变量，或使用“复制并打开 ChatGPT”。");
            }

            var (prompt, _) = BuildPromptPayload(parameters);
            var answer = await OpenAiBuildAdvisor.AskAsync(prompt, key.Trim(), model.Trim(), ct).ConfigureAwait(false);
            return new
            {
                text = answer.Text,
                sources = answer.Sources.Select(s => new { title = s.Title, url = s.Url }).ToList()
            };
        }

        private object SaveManualSections(JsonElement? parameters)
        {
            CheckProfile(parameters);
            var current = _snapshotService.GetSnapshotCopy().ManualSections;
            var updated = new BuildSections(
                Charms: ReadString(parameters, "charms") ?? current.Charms,
                Skills: ReadString(parameters, "skills") ?? current.Skills,
                Paragon: ReadString(parameters, "paragon") ?? current.Paragon,
                WarPlans: ReadString(parameters, "warPlans") ?? current.WarPlans);
            if (new[] { updated.Charms, updated.Skills, updated.Paragon, updated.WarPlans }.Any(s => s?.Length > 4000))
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "每页最多保存 4000 字。");
            _snapshotService.SetManualSections(updated);
            return BuildStatePayload();
        }

        private object StartPageScan()
        {
            lock (_scanLock)
            {
                _scanCts?.Cancel();
                string profile = _snapshotService.ActiveProfileName;
                _scanProfile = profile;
                var scanner = ScannerFor(profile);
                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                _scanCts = cts;
                _scanStatus = "正在监听游戏前台窗口（60秒内）· 请切换游戏依次打开护身符/技能/巅峰/战争计划页面";

                _ = Task.Run(async () =>
                {
                    int recognized = 0;
                    try
                    {
                        while (!cts.IsCancellationRequested)
                        {
                            await Task.Delay(1000, cts.Token).ConfigureAwait(false);
                            if (_snapshotService.ActiveProfileName != profile) break;
                            string raw = await Task.Run(scanner.ReadForeground, cts.Token).ConfigureAwait(false);
                            lock (_scanLock)
                            {
                                if (cts.IsCancellationRequested || _scanCts != cts || _snapshotService.ActiveProfileName != profile) break;
                                int page = scanner.Collect(raw);
                                if (page < 0) continue;
                                recognized = Enumerable.Range(0, BuildPageScanner.Pages.Length)
                                    .Count(i => scanner.Draft(i).Length > 0);
                                _scanStatus = $"已识别 {recognized}/4 页 · 最近识别「{BuildPageScanner.Pages[page]}」";
                            }
                            PublishScanEvent();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        lock (_scanLock)
                        {
                            if (_scanCts != cts || _scanStatus.StartsWith("已停止", StringComparison.Ordinal)) return;
                            _scanStatus = recognized == 0
                                ? "未捕获到页面标题 · 请确认游戏窗口在前台并显示简体中文游戏内面板"
                                : $"扫描结束：共采集 {recognized}/4 页草稿，请在下方核对并确认导入";
                        }
                    }
                    catch (Exception ex)
                    {
                        lock (_scanLock)
                        {
                            if (_scanCts != cts) return;
                            _scanStatus = $"扫描中止：{ex.Message}";
                        }
                    }
                    finally
                    {
                        lock (_scanLock)
                        {
                            if (ReferenceEquals(_scanCts, cts))
                            {
                                if (_snapshotService.ActiveProfileName != profile) _scanStatus = "切换角色后扫描已停止";
                                _scanCts = null;
                            }
                        }
                        cts.Dispose();
                        PublishScanEvent();
                    }
                });
            }

            PublishScanEvent();
            return BuildStatePayload();
        }

        private object StopPageScan()
        {
            lock (_scanLock)
            {
                _scanCts?.Cancel();
                _scanStatus = "已停止扫描 · 可在下方面板编辑或确认草稿";
            }
            PublishScanEvent();
            return BuildStatePayload();
        }

        private object ConfirmPageDraft(JsonElement? parameters)
        {
            int pageIndex = ReadInt(parameters, "pageIndex")
                ?? throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "Missing pageIndex.");
            if (pageIndex < 0 || pageIndex >= BuildPageScanner.Pages.Length)
                throw new WebRpcException(WebRpcErrorCodes.InvalidParams, $"Invalid pageIndex: {pageIndex}");

            lock (_scanLock)
            {
                var scanner = ScannerFor(CheckProfile(parameters));
                string draft = scanner.Draft(pageIndex);
                if (ReadString(parameters, "sourceDraft") is string source && source != draft)
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "扫描内容已有更新，请重新核对。");
                string text = ReadString(parameters, "text") ?? draft;
                if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(draft))
                    throw new WebRpcException(WebRpcErrorCodes.InvalidParams, "没有可追加的扫描内容。");
                var current = _snapshotService.GetSnapshotCopy().ManualSections;
                _snapshotService.SetManualSections(BuildPageScanner.Append(current, pageIndex, text));
                scanner.Discard(pageIndex);
                if (_scanCts == null) _scanProfile = _snapshotService.ActiveProfileName;
                _scanStatus = $"已确认写入游戏提取「{BuildPageScanner.Pages[pageIndex]}」";
            }

            PublishScanEvent();
            return BuildStatePayload();
        }

        private void PublishScanEvent()
        {
            try
            {
                _publishEvent?.Invoke("advisor.scanUpdated", BuildStatePayload());
            }
            catch
            {
                // Best-effort push
            }
        }

        private AffixPreset? ResolvePreset(string? requested)
        {
            string preferred = !string.IsNullOrWhiteSpace(requested)
                ? requested.Trim()
                : _settingsManager.Settings.SelectedAffixPreset;

            return _affixManager.AffixPresets.FirstOrDefault(p =>
                string.Equals(p.Name, preferred, StringComparison.OrdinalIgnoreCase))
                ?? _affixManager.AffixPresets.FirstOrDefault();
        }

        private bool IsChinese() =>
            (_settingsManager.Settings.SelectedAppLanguage ?? "zh-CN").StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            || (_settingsManager.Settings.SelectedAffixLanguage ?? "zhCN").StartsWith("zh", StringComparison.OrdinalIgnoreCase);

        private static AdviceDetail ParseDetail(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "summary" => AdviceDetail.Summary,
            "evidence" => AdviceDetail.Evidence,
            _ => AdviceDetail.Comparison
        };

        private static AdviceFocus ParseFocus(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "slotonly" => AdviceFocus.SlotOnly,
            "warplansonly" => AdviceFocus.WarPlansOnly,
            _ => AdviceFocus.FullBuild
        };

        private static IReadOnlyList<AdviceTurn>? ParseHistory(JsonElement? parameters)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj ||
                !obj.TryGetProperty("history", out var arr) ||
                arr.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var list = new List<AdviceTurn>();
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string q = ReadString(item, "question") ?? string.Empty;
                string a = ReadString(item, "answer") ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(q) || !string.IsNullOrWhiteSpace(a))
                    list.Add(new AdviceTurn(q, a));
            }
            return list;
        }

        private static string? ReadString(JsonElement? parameters, string propName)
        {
            if (parameters is not { ValueKind: JsonValueKind.Object } obj)
                return null;
            return ReadString(obj, propName);
        }

        private static string? ReadString(JsonElement obj, string propName)
        {
            return obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
                ? el.GetString()
                : null;
        }

        private static int? ReadInt(JsonElement? parameters, string propName)
        {
            if (parameters is { ValueKind: JsonValueKind.Object } obj &&
                obj.TryGetProperty(propName, out var el) &&
                el.ValueKind == JsonValueKind.Number &&
                el.TryGetInt32(out int val))
            {
                return val;
            }
            return null;
        }

        public void Dispose()
        {
            lock (_scanLock)
            {
                _scanCts?.Cancel();
                _scanCts = null;
            }
        }
    }
}
