using D4Companion.Entities;
using D4Companion.Helpers;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace D4Companion.WebBridge;

public partial class CommunityBrowserWindow
{
    private bool _importing;
    private (string Id, string Json)? _planner;

    private TaskCompletionSource? _plannerReady;

    private bool IsCurrentPage(DetectedCommunityBuild target) =>
        IsVisible && _initialized && !_awaitingDocument && _detected?.Source == target.Source && _detected.ImportTarget == target.ImportTarget;

    // Only keep a planner returned for the current page. D2Core uses the same
    // endpoint for several unrelated requests, including account information.
    private async void CapturePlannerResponse(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs args)
    {
        if (_detected is not { Source: CommunityBuildSource.D2Core } target ||
            !args.Request.Uri.StartsWith("https://tcb-api.tencentcloudapi.com/web?env=diablocore", StringComparison.Ordinal))
            return;
        try
        {
            var navigationId = _navigationId;
            using var stream = await args.Response.GetContentAsync();
            if (stream == null) return;
            using var reader = new StreamReader(stream);
            var json = await reader.ReadToEndAsync();
            var payload = JsonSerializer.Deserialize<D2CoreBuildJson>(json)?.Data?.ResponseData;
            if (string.IsNullOrEmpty(payload)) return;
            using var doc = JsonDocument.Parse(payload);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("_id", out var id) && id.GetString() == target.DisplayId &&
                data.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array)
            {
                if (navigationId != _navigationId || !IsCurrentPage(target)) return;
                _planner = (target.DisplayId, json);
                _plannerReady?.TrySetResult();
            }
        }
        catch (Exception ex) { _logger.LogDebug(ex, "Ignored non-planner response"); }
    }

    public async Task ImportAsync(DetectedCommunityBuild target)
    {
        if (_importing) throw new InvalidOperationException("已有构筑正在导入，请稍后重试。");
        _importing = true;
        if (target.Source == CommunityBuildSource.D2Core)
            _plannerReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ImportBtn.IsEnabled = false;
        var watch = Stopwatch.StartNew();
        var label = target.SourceDisplayName(true);
        var wasVisible = IsVisible;
        try
        {
            StatusText.Text = $"正在读取 {label} 配装…";
            if (target.Source == CommunityBuildSource.Maxroll)
                await _buildsManagerMaxroll.ImportPlannerAsync(target.ImportTarget);
            else
            {
                if (!IsCurrentPage(target) || _navigationFailed)
                {
                    // Navigate returns before NavigationStarting. Until the new document
                    // commits, even a matching URL may still expose the previous DOM.
                    _awaitingDocument = true;
                    _navigationFailed = false;
                    _planner = null;
                    NavigateOrFocus(target.OriginalUrl);
                }
                await ReadPageAsync(target, watch);
            }
            StatusText.Text = $"已导入 {label} · {target.DisplayId}，可在 BD 大厅选择分支。";
            if (!wasVisible && target.Source != CommunityBuildSource.Maxroll) Hide();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Import failed for {Source} in {Elapsed}ms", target.Source, watch.ElapsedMilliseconds);
            var reason = ex switch
            {
                InvalidDataException => ex.Message,
                UnauthorizedAccessException or IOException => "无法保存或读取本地构筑，请检查目录权限、磁盘空间和文件占用后重试。",
                System.Net.Http.HttpRequestException => "网站请求失败，请检查网络后重试。",
                OperationCanceledException or TimeoutException => "读取超时，请检查网络后重试。",
                _ => "未能解析配装，请确认页面已加载且构筑公开。"
            };
            StatusText.Text = $"导入失败 · {label} · {reason}";
            throw new WebRpcException(WebRpcErrorCodes.InternalError, $"{label} · {reason}");
        }
        finally
        {
            _plannerReady = null;
            _importing = false;
            ImportBtn.IsEnabled = _detected != null;
        }
    }

    private async Task ReadPageAsync(DetectedCommunityBuild target, Stopwatch watch)
    {
        bool matched = false;
        while (watch.Elapsed < TimeSpan.FromSeconds(45))
        {
            if (_navigationFailed)
                throw new InvalidDataException("配装页加载失败，请检查网络后重试。");
            if (IsCurrentPage(target))
            {
                if (!matched) _logger.LogInformation("{Site} URL matched at {Elapsed}ms", target.Source, watch.ElapsedMilliseconds);
                matched = true;
                if (target.Source == CommunityBuildSource.D2Core)
                {
                    if (_planner is { } plan && plan.Id == target.DisplayId)
                    {
                        _logger.LogInformation("D2Core planner ready at {Elapsed}ms", watch.ElapsedMilliseconds);
                        if (!await Task.Run(() => _buildsManagerD2Core.ImportPlannerResponse(plan.Id, plan.Json)))
                            throw new InvalidDataException("暗黑核配装没有可用分支。");
                        return;
                    }
                }
                else
                {
                    var script = target.Source switch
                    {
                        CommunityBuildSource.Mobalytics => MobalyticsScript,
                        CommunityBuildSource.InfinityBuilds => InfinityScript,
                        _ => D4ReadyScript
                    };
                    var navigationId = _navigationId;
                    var json = await BrowserView.ExecuteScriptAsync(script);
                    if (navigationId != _navigationId || !IsCurrentPage(target)) throw new InvalidDataException("配装页已关闭或切换，请重新导入。");
                    if (json != "null")
                    {
                        _logger.LogInformation("{Site} data ready at {Elapsed}ms", target.Source, watch.ElapsedMilliseconds);
                        StatusText.Text = "正在转换装备和词缀…";
                        if (target.Source == CommunityBuildSource.Mobalytics)
                            await Task.Run(() => _buildsManagerMobalytics.ImportPageBuild(target.ImportTarget, json));
                        else if (target.Source == CommunityBuildSource.InfinityBuilds)
                            await Task.Run(() => _buildsManagerInfinityBuilds.ImportPageBuild(target.ImportTarget, json));
                        else
                            await ReadD4BuildsAsync(target, watch);
                        return;
                    }
                }
                var title = BrowserView.CoreWebView2.DocumentTitle;
                if (title.Contains("请稍候") || title.Contains("Just a moment"))
                    StatusText.Text = "等待网站验证，请在此页完成验证，随后将继续导入。";
            }
            else if (matched || !IsVisible)
                throw new InvalidDataException("配装页已关闭或切换，请重新导入。");
            var poll = Task.Delay(target.Source == CommunityBuildSource.D4Builds ? 100 : 250);
            if (_plannerReady is { Task.IsCompleted: false } ready)
                await Task.WhenAny(poll, ready.Task);
            else
                await poll;
        }
        throw new InvalidDataException("未读到配装，请完成网站验证或检查链接，页面加载后可再次导入。");
    }

    private const string MobalyticsScript = """
        (() => {
          const queries = window.__PRELOADED_STATE__?.diablo4State?.apollo?.graphqlV2?.queries ?? [];
          for (const query of queries) {
            const records = query.state?.data;
            for (const record of Array.isArray(records) ? records : [records]) {
              const docs = record?.game?.documents;
              const doc = docs?.userGeneratedDocumentBySlug ?? docs?.userGeneratedDocumentBySlugifiedName ?? docs?.userGeneratedDocumentById;
              if (doc?.data?.data?.buildVariants?.values?.length) return doc;
            }
          }
          return null;
        })()
        """;

    private const string InfinityScript = """
        (() => {
          function find(value) {
            if (!value || typeof value !== 'object') return;
            if (value.shareSlug && location.pathname.replace(/\/$/, '').endsWith('/' + value.shareSlug)
                && Array.isArray(value.variants) && value.variants.length) return value;
            for (const child of Object.values(value)) {
              const result = find(child);
              if (result) return result;
            }
          }
          const chunks = [];
          for (const script of document.scripts) {
            const text = script.textContent;
            if (!text.startsWith('self.__next_f.push(')) continue;
            try {
              const [type, data] = JSON.parse(text.slice(text.indexOf('(')+1, text.lastIndexOf(')')));
              if (type === 1) chunks.push(data);
            } catch {}
          }
          for (const line of chunks.join('').split('\n')) {
            if (!line.includes('shareSlug')) continue;
            try {
              // A length-prefixed HTML block may end immediately before this record.
              const start = line.lastIndexOf(':["$', line.indexOf('"shareSlug"'));
              const build = find(JSON.parse(line.slice((start >= 0 ? start : line.indexOf(':')) + 1)));
              if (build) return build;
            } catch {}
          }
          return null;
        })()
        """;
}
