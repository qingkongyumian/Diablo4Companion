using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace D4Companion.WebBridge
{
    public sealed class WebRpcDispatcher
    {
        private readonly ConcurrentDictionary<string, Func<JsonElement?, CancellationToken, Task<object?>>> _handlers =
            new(StringComparer.Ordinal);
        private readonly ILogger<WebRpcDispatcher>? _logger;

        public WebRpcDispatcher(ILogger<WebRpcDispatcher>? logger = null)
        {
            _logger = logger;
        }

        public void Register(string method, Func<JsonElement?, CancellationToken, Task<object?>> handler)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(method);
            ArgumentNullException.ThrowIfNull(handler);
            _handlers[method] = handler;
        }

        public void RegisterSync(string method, Func<JsonElement?, object?> handler)
        {
            ArgumentNullException.ThrowIfNull(handler);
            Register(method, (parameters, _) => Task.FromResult(handler(parameters)));
        }

        public bool ContainsMethod(string method) => _handlers.ContainsKey(method);

        public async Task<string> DispatchJsonAsync(string rawJson, CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            JsonElement? requestId = null;
            string methodName = "<invalid>";

            try
            {
                if (string.IsNullOrWhiteSpace(rawJson))
                {
                    return SerializeResponse(new WebRpcResponse(null, Error: new WebRpcError(
                        WebRpcErrorCodes.InvalidRequest,
                        "Empty JSON-RPC payload.")));
                }

                var request = JsonSerializer.Deserialize<WebRpcRequest>(rawJson, WebRpcJson.SerializerOptions);
                if (request == null || string.IsNullOrWhiteSpace(request.Method))
                {
                    return SerializeResponse(new WebRpcResponse(request?.Id, Error: new WebRpcError(
                        WebRpcErrorCodes.InvalidRequest,
                        "JSON-RPC request must include a non-empty method.")));
                }

                requestId = request.Id;
                methodName = request.Method.Trim();

                if (!_handlers.TryGetValue(methodName, out var handler))
                {
                    _logger?.LogWarning("[WebRpc] Unknown method: {Method}", methodName);
                    return SerializeResponse(new WebRpcResponse(requestId, Error: new WebRpcError(
                        WebRpcErrorCodes.MethodNotFound,
                        $"RPC method \"{methodName}\" is not registered.")));
                }

                object? result = await handler(request.Params, cancellationToken).ConfigureAwait(false);
                stopwatch.Stop();
                _logger?.LogInformation("[WebRpc] {Method} succeeded in {ElapsedMs:F1}ms", methodName, stopwatch.Elapsed.TotalMilliseconds);

                return SerializeResponse(new WebRpcResponse(requestId, Result: result));
            }
            catch (WebRpcException ex)
            {
                stopwatch.Stop();
                _logger?.LogWarning("[WebRpc] {Method} failed ({Code}) in {ElapsedMs:F1}ms: {Message}",
                    methodName, ex.Code, stopwatch.Elapsed.TotalMilliseconds, ex.Message);

                return SerializeResponse(new WebRpcResponse(requestId, Error: new WebRpcError(
                    ex.Code,
                    ex.Message,
                    ex.ErrorData)));
            }
            catch (JsonException ex)
            {
                stopwatch.Stop();
                _logger?.LogWarning(ex, "[WebRpc] Malformed JSON payload ({ElapsedMs:F1}ms)", stopwatch.Elapsed.TotalMilliseconds);

                return SerializeResponse(new WebRpcResponse(requestId, Error: new WebRpcError(
                    WebRpcErrorCodes.InvalidRequest,
                    $"Malformed JSON-RPC request: {ex.Message}")));
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger?.LogError(ex, "[WebRpc] Unhandled exception in {Method} ({ElapsedMs:F1}ms)",
                    methodName, stopwatch.Elapsed.TotalMilliseconds);

                return SerializeResponse(new WebRpcResponse(requestId, Error: new WebRpcError(
                    WebRpcErrorCodes.InternalError,
                    ex.Message)));
            }
        }

        private static string SerializeResponse(WebRpcResponse response)
        {
            return JsonSerializer.Serialize(response, WebRpcJson.SerializerOptions);
        }
    }
}
