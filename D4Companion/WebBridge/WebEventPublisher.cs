using System;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Windows.Threading;

namespace D4Companion.WebBridge
{
    public sealed class WebEventPublisher : IDisposable
    {
        private readonly Action<string> _sendJson;
        private readonly Action<Action> _dispatchToUi;
        private readonly ConcurrentDictionary<string, long> _lastPublishedTicks = new(StringComparer.Ordinal);
        private volatile bool _disposed;

        public WebEventPublisher(Action<string> sendJson, Dispatcher? dispatcher = null)
        {
            _sendJson = sendJson ?? throw new ArgumentNullException(nameof(sendJson));
            _dispatchToUi = dispatcher != null
                ? action => dispatcher.InvokeAsync(action)
                : action => action();
        }

        public WebEventPublisher(Action<string> sendJson, Action<Action> dispatchToUi)
        {
            _sendJson = sendJson ?? throw new ArgumentNullException(nameof(sendJson));
            _dispatchToUi = dispatchToUi ?? throw new ArgumentNullException(nameof(dispatchToUi));
        }

        public void Publish(string eventName, object? data = null)
        {
            if (_disposed || string.IsNullOrWhiteSpace(eventName))
                return;

            string json = JsonSerializer.Serialize(new WebRpcEvent(eventName, data), WebRpcJson.SerializerOptions);
            _dispatchToUi(() =>
            {
                if (_disposed) return;
                _sendJson(json);
            });
        }

        public void PublishThrottled(string eventName, object? data, TimeSpan minInterval)
        {
            if (_disposed || string.IsNullOrWhiteSpace(eventName))
                return;

            long nowTicks = Environment.TickCount64;
            long minMs = Math.Max(0L, (long)minInterval.TotalMilliseconds);
            long prevTicks = _lastPublishedTicks.GetOrAdd(eventName, 0L);

            if (nowTicks - prevTicks < minMs)
                return;

            if (_lastPublishedTicks.TryUpdate(eventName, nowTicks, prevTicks) || prevTicks == 0L)
            {
                _lastPublishedTicks[eventName] = nowTicks;
                Publish(eventName, data);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _lastPublishedTicks.Clear();
        }
    }
}
