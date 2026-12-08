using System;

namespace D4Companion.Helpers
{
    /// <summary>
    /// Controls adaptive screen capture sampling intervals.
    /// Ramps capture delay down to 200-260ms when the cursor and tooltip region are stationary,
    /// and immediately snaps back to the configured base delay (default 50ms) on mouse movement,
    /// window change, or frame content change.
    /// </summary>
    public sealed class AdaptiveCapturePolicy
    {
        public const int DefaultMouseDeadzonePixels = 3;
        public const int DefaultIdleMaxDelayMs = 260;
        public const int DefaultControllerIdleMaxDelayMs = 140;
        public const int MinimumBaseDelayMs = 16;

        private readonly object _lock = new();
        private int _consecutiveIdleFrames;
        private bool _hasMousePosition;
        private int _lastMouseX;
        private int _lastMouseY;
        private bool _hasWindowState;
        private nint _lastWindowHandle;
        private int _lastWindowLeft;
        private int _lastWindowTop;
        private int _lastWindowRight;
        private int _lastWindowBottom;

        public int MouseDeadzonePixels { get; }
        public int IdleMaxDelayMs { get; }
        public int ControllerIdleMaxDelayMs { get; }

        public int ConsecutiveIdleFrames
        {
            get
            {
                lock (_lock)
                {
                    return _consecutiveIdleFrames;
                }
            }
        }

        public AdaptiveCapturePolicy(
            int mouseDeadzonePixels = DefaultMouseDeadzonePixels,
            int idleMaxDelayMs = DefaultIdleMaxDelayMs,
            int controllerIdleMaxDelayMs = DefaultControllerIdleMaxDelayMs)
        {
            MouseDeadzonePixels = Math.Max(1, mouseDeadzonePixels);
            IdleMaxDelayMs = Math.Max(MinimumBaseDelayMs, idleMaxDelayMs);
            ControllerIdleMaxDelayMs = Math.Max(MinimumBaseDelayMs, controllerIdleMaxDelayMs);
        }

        /// <summary>
        /// Records the latest cursor position. Returns true when movement exceeds the deadzone,
        /// resetting idle backoff so the next frame captures immediately at base cadence.
        /// </summary>
        public bool NotifyMouseMoved(int x, int y)
        {
            lock (_lock)
            {
                if (!_hasMousePosition)
                {
                    _hasMousePosition = true;
                    _lastMouseX = x;
                    _lastMouseY = y;
                    _consecutiveIdleFrames = 0;
                    return false;
                }

                int delta = Math.Abs(x - _lastMouseX) + Math.Abs(y - _lastMouseY);
                if (delta >= MouseDeadzonePixels)
                {
                    _lastMouseX = x;
                    _lastMouseY = y;
                    _consecutiveIdleFrames = 0;
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Records foreground game window handle and bounds. Returns true when the window or
        /// its geometry changed, resetting idle backoff.
        /// </summary>
        public bool NotifyWindowChanged(nint windowHandle, int left, int top, int right, int bottom)
        {
            lock (_lock)
            {
                if (!_hasWindowState ||
                    _lastWindowHandle != windowHandle ||
                    _lastWindowLeft != left ||
                    _lastWindowTop != top ||
                    _lastWindowRight != right ||
                    _lastWindowBottom != bottom)
                {
                    _hasWindowState = true;
                    _lastWindowHandle = windowHandle;
                    _lastWindowLeft = left;
                    _lastWindowTop = top;
                    _lastWindowRight = right;
                    _lastWindowBottom = bottom;
                    _consecutiveIdleFrames = 0;
                    return true;
                }

                return false;
            }
        }

        /// <summary>
        /// Feeds back whether the last processed frame had meaningful content changes.
        /// </summary>
        public void NotifyFrameActivity(bool frameChanged)
        {
            lock (_lock)
            {
                if (frameChanged)
                {
                    _consecutiveIdleFrames = 0;
                }
                else
                {
                    if (_consecutiveIdleFrames < int.MaxValue)
                    {
                        _consecutiveIdleFrames++;
                    }
                }
            }
        }

        public void Reset()
        {
            lock (_lock)
            {
                _consecutiveIdleFrames = 0;
            }
        }

        /// <summary>
        /// Computes the delay (ms) before the next capture tick.
        /// </summary>
        public int ComputeNextDelayMs(int configuredBaseDelayMs, bool isControllerMode, bool isAdaptiveEnabled)
        {
            int baseDelay = Math.Max(MinimumBaseDelayMs, configuredBaseDelayMs);
            if (!isAdaptiveEnabled)
            {
                return baseDelay;
            }

            int idleFrames;
            lock (_lock)
            {
                idleFrames = _consecutiveIdleFrames;
            }

            int maxDelay = Math.Max(baseDelay, isControllerMode ? ControllerIdleMaxDelayMs : IdleMaxDelayMs);

            if (idleFrames < 4)
            {
                return baseDelay;
            }

            if (idleFrames < 8)
            {
                return Math.Min(maxDelay, baseDelay * 2);
            }

            if (idleFrames < 14)
            {
                return Math.Min(maxDelay, baseDelay * 4);
            }

            return maxDelay;
        }
    }
}
