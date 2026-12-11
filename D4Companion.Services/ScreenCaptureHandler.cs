using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace D4Companion.Services
{
    public class ScreenCaptureHandler : IScreenCaptureHandler
    {
        private readonly ILogger _logger;
        private readonly ISettingsManager _settingsManager;

        private Bitmap? _currentScreen = null;
        private readonly object _captureLock = new();
        private double _delayUpdateMouse = ScreenCaptureConstants.DelayMouse;
        private double _delayUpdateScreen = ScreenCaptureConstants.DefaultDelay;
        private readonly AdaptiveCapturePolicy _adaptiveCapturePolicy = new();
        private readonly object _wakeUpLock = new();
        private CancellationTokenSource? _delayWakeUpCts = null;
        private bool _isEnabled = false;
        private bool _isSaveScreenshotRequested = false;
        private ScreenCapture _screenCapture = new ScreenCapture();
        private int _offsetTop = 0;
        private (string Stage, int ProcessCount, int Width, int Height)? _lastCaptureLog;
        private bool LogCaptureState(string stage, int processCount, int width = 0, int height = 0)
        {
            var state = (stage, processCount, width, height);
            if (_lastCaptureLog == state)
                return false;

            _lastCaptureLog = state;
            _logger.LogInformation("Game capture {Stage} processes={Processes} frame={Width}x{Height} origin={X},{Y}",
                stage, processCount, width, height, _offsetLeft, _offsetTop);
            return true;
        }

        private int _offsetLeft = 0;
        private System.Timers.Timer _timerDispose = new();

        // Start of Constructors region

        #region Constructors

        public ScreenCaptureHandler(ILogger<ScreenCaptureHandler> logger, ISettingsManager settingsManager)
        {
            // Init services
            _logger = logger;
            _settingsManager = settingsManager;

            // Init messages
            WeakReferenceMessenger.Default.Register<ApplicationLoadedMessage>(this, HandleApplicationLoadedMessage);
            WeakReferenceMessenger.Default.Register<ScreenProcessFrameActivityMessage>(this, HandleScreenProcessFrameActivityMessage);
            WeakReferenceMessenger.Default.Register<TakeScreenshotRequestedMessage>(this, HandleScreencaptureSaveRequestedMessage);
            WeakReferenceMessenger.Default.Register<ToggleDebugLockScreencaptureKeyBindingMessage>(this, HandleToggleDebugLockScreencaptureKeyBindingMessage);
            WeakReferenceMessenger.Default.Register<ToggleOverlayMessage>(this, HandleToggleOverlayMessage);
            WeakReferenceMessenger.Default.Register<ToggleOverlayFromGUIMessage>(this, HandleToggleOverlayFromGUIMessage);

            // Init timers
            _timerDispose.Interval = 500;
            _timerDispose.Elapsed += TimerDisposeElapsed;
        }

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Properties region

        #region Properties

        public bool IsEnabled { get => _isEnabled; set => _isEnabled = value; }
        public bool IsScreencaptureLocked { get; private set; }

        #endregion

        // Start of Event handlers region

        #region Event handlers

        private void HandleApplicationLoadedMessage(object recipient, ApplicationLoadedMessage message)
        {
            _ = StartMouseTask();
            _ = StartScreenTask();
        }

        private void HandleScreenProcessFrameActivityMessage(object recipient, ScreenProcessFrameActivityMessage message)
        {
            var activity = message.Value;
            _adaptiveCapturePolicy.NotifyFrameActivity(activity.FrameChanged);
            if (activity.FrameChanged)
            {
                WakeUpScreenCaptureLoop();
            }
        }

        private void HandleScreencaptureSaveRequestedMessage(object recipient, TakeScreenshotRequestedMessage message)
        {
            _isSaveScreenshotRequested = true;
            _adaptiveCapturePolicy.Reset();
            WakeUpScreenCaptureLoop();
        }

        private void HandleToggleDebugLockScreencaptureKeyBindingMessage(object recipient, ToggleDebugLockScreencaptureKeyBindingMessage message)
        {
            lock (_captureLock)
            {
                IsScreencaptureLocked = !IsScreencaptureLocked;
                _currentScreen?.Dispose();
                _currentScreen = null;
            }
            WakeUpScreenCaptureLoop();
        }

        private void HandleToggleOverlayMessage(object recipient, ToggleOverlayMessage message)
        {
            var toggleOverlayMessageParams = message.Value;

            IsEnabled = toggleOverlayMessageParams.IsEnabled;
            _adaptiveCapturePolicy.Reset();
            if (IsEnabled)
            {
                WakeUpScreenCaptureLoop();
            }
        }

        private void HandleToggleOverlayFromGUIMessage(object recipient, ToggleOverlayFromGUIMessage message)
        {
            var toggleOverlayFromGUIMessageParams = message.Value;

            IsEnabled = toggleOverlayFromGUIMessageParams.IsEnabled;
            _adaptiveCapturePolicy.Reset();
            if (IsEnabled)
            {
                WakeUpScreenCaptureLoop();
            }
        }

        private void TimerDisposeElapsed(object? sender, System.Timers.ElapsedEventArgs e)
        {
            _timerDispose.Stop();
        }

        #endregion

        // Start of Methods region

        #region Methods

        private void WakeUpScreenCaptureLoop()
        {
            lock (_wakeUpLock)
            {
                try
                {
                    _delayWakeUpCts?.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private async Task WaitForNextScreenTickAsync(double delayMs)
        {
            CancellationTokenSource cts;
            lock (_wakeUpLock)
            {
                _delayWakeUpCts?.Dispose();
                cts = new CancellationTokenSource();
                _delayWakeUpCts = cts;
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1, delayMs)), cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Woken up immediately by mouse movement, window change, or frame activity.
            }
            finally
            {
                lock (_wakeUpLock)
                {
                    if (ReferenceEquals(_delayWakeUpCts, cts))
                    {
                        _delayWakeUpCts = null;
                    }
                }
                cts.Dispose();
            }
        }

        private async Task StartScreenTask()
        {
            while (true)
            {
                await Task.Run(() =>
                {
                    try
                    {
                        UpdateScreen();
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
                        _delayUpdateScreen = ScreenCaptureConstants.DelayErrorShort;
                    }
                });
                await WaitForNextScreenTickAsync(_delayUpdateScreen);
            }
        }

        private async Task StartMouseTask()
        {
            while (true)
            {
                await Task.Run(() =>
                {
                    try
                    {
                        //Application.Current.Dispatcher.Invoke((Action)delegate
                        //{
                            UpdateMouse();
                        //});

                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
                        _delayUpdateMouse = ScreenCaptureConstants.DelayErrorShort;
                    }
                });
                await Task.Delay(TimeSpan.FromMilliseconds(_delayUpdateMouse));
            }
        }

        private void UpdateScreen()
        {
            // Note: Keep windowHandle local. On some systems making this a private class variable somehow locks the variable and prevents any garbage collection from happening.
            // Memory usage jumps to 10GB+ after a few minutes.
            HWND windowHandle = HWND.Null;

            bool windowFound = false;
            Process[] processes = new Process[0];
            Process[] processesGeForceNOW = new Process[0];

            if (_settingsManager.Settings.DebugMode)
            {
                // Debug mode - using firefox
                processes = Process.GetProcessesByName("firefox");
                foreach (Process p in processes)
                {
                    windowHandle = (HWND)p.MainWindowHandle;
                    if (p.MainWindowTitle.StartsWith("Screenshot"))
                    {
                        windowFound = true;
                        break;
                    }
                }
                if (!windowFound)
                    windowHandle = HWND.Null;
            }
            else
            {
                HWND windowHandleActive = PInvoke.GetForegroundWindow();

                // Release mode - using game client
                processes = Process.GetProcessesByName("Diablo IV");
                foreach (Process p in processes)
                {
                    windowHandle = (HWND)p.MainWindowHandle;
                    if (windowHandle == windowHandleActive)
                    {
                        windowFound = true;
                        break;
                    }
                }

                if (!windowFound)
                {
                    // Release mode - using GeForceNOW
                    processesGeForceNOW = Process.GetProcessesByName("GeForceNOW");
                    foreach (Process p in processesGeForceNOW)
                    {
                        windowHandle = (HWND)p.MainWindowHandle;
                        if (windowHandle == windowHandleActive && p.MainWindowTitle.Contains("Diablo"))
                        {
                            windowFound = true;
                            break;
                        }
                    }
                }

                // Skip screencapture process when there is no active Diablo window.
                if (!windowFound)
                {
                    RecognitionDiagnostics.UpdateCaptureState(IsEnabled, false, processes.Length);
                    LogCaptureState(IsEnabled ? "waiting-for-game-foreground" : "disabled", processes.Length);

                    // Reset offset used for mousecoordinates.
                    _offsetTop = 0;
                    _offsetLeft = 0;

                    // Reset screencapture. Empty screencapture will clear tooltip.
                    lock (_captureLock)
                    {
                        _currentScreen?.Dispose();
                        _currentScreen = null;
                    }
                    WeakReferenceMessenger.Default.Send(new ScreenCaptureReadyMessage(new ScreenCaptureReadyMessageParams
                    {
                        CurrentScreen = null
                    }));
                    _delayUpdateScreen = ScreenCaptureConstants.DelayErrorShort;
                    return;
                }
            }

            if (!windowHandle.IsNull)
            {
                WeakReferenceMessenger.Default.Send(new WindowHandleUpdatedMessage(new WindowHandleUpdatedMessageParams
                {
                    WindowHandle = windowHandle
                }));

                // Update window position
                RECT region;
                PInvoke.GetWindowRect(windowHandle, out region);
                _offsetTop = region.top;
                _offsetLeft = region.left;
                _adaptiveCapturePolicy.NotifyWindowChanged((nint)windowHandle, region.left, region.top, region.right, region.bottom);

                if (IsEnabled)
                {
                    Bitmap frame;
                    try
                    {
                        lock (_captureLock)
                        {
                            if (IsScreencaptureLocked)
                            {
                                _currentScreen ??= _screenCapture.GetScreenCapture(windowHandle);
                                frame = new Bitmap(_currentScreen);
                            }
                            else
                            {
                                frame = _screenCapture.GetScreenCapture(windowHandle);
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        if (LogCaptureState("capture-failed", processes.Length))
                            _logger.LogWarning(exception, "Unable to capture the game window.");
                        RecognitionDiagnostics.UpdateCaptureState(true, true, processes.Length);
                        WeakReferenceMessenger.Default.Send(new ScreenCaptureReadyMessage(new ScreenCaptureReadyMessageParams
                        {
                            CurrentScreen = null
                        }));
                        _delayUpdateScreen = ScreenCaptureConstants.DelayErrorShort;
                        return;
                    }

                    RecognitionDiagnostics.UpdateCaptureState(
                        true,
                        true,
                        Math.Max(1, processes.Length),
                        frame.Width,
                        frame.Height);

                    LogCaptureState("capturing", Math.Max(1, processes.Length), frame.Width, frame.Height);

                    if (_isSaveScreenshotRequested)
                    {
                        _isSaveScreenshotRequested = false;
                        ScreenCapture.WriteBitmapToFile($"Screenshots/{_settingsManager.Settings.SelectedSystemPreset}_{DateTime.Now.ToFileTimeUtc()}.png", frame);
                    }

                    WeakReferenceMessenger.Default.Send(new ScreenCaptureReadyMessage(new ScreenCaptureReadyMessageParams
                    {
                        CurrentScreen = frame
                    }));
                }
                else
                {
                    RecognitionDiagnostics.UpdateCaptureState(false, true, Math.Max(1, processes.Length), region.right - region.left, region.bottom - region.top);
                    LogCaptureState("disabled", Math.Max(1, processes.Length));
                }

                _delayUpdateScreen = _adaptiveCapturePolicy.ComputeNextDelayMs(
                    _settingsManager.Settings.ScreenCaptureDelay,
                    _settingsManager.Settings.ControllerMode,
                    _settingsManager.Settings.IsAdaptiveCaptureEnabled && !_settingsManager.Settings.IsDebugInfoEnabled);
            }
            else
            {
                _logger.LogWarning($"{MethodBase.GetCurrentMethod()?.Name}: Invalid windowHandle. Diablo IV processes found: {processes.Length}. Retry in {ScreenCaptureConstants.DelayError / 1000} seconds.");
                _logger.LogWarning($"{MethodBase.GetCurrentMethod()?.Name}: Invalid windowHandle. Diablo IV (GeForceNOW) processes found: {processesGeForceNOW.Length}. Retry in {ScreenCaptureConstants.DelayError / 1000} seconds.");
                _delayUpdateScreen = ScreenCaptureConstants.DelayError;
            }

            if(!_timerDispose.Enabled)
            {
                GC.Collect();
                //GC.WaitForPendingFinalizers();
                //GC.Collect();

                _timerDispose.Start();
            }
        }

        private void UpdateMouse()
        {
            CURSORINFO cursorInfo = new CURSORINFO();
            cursorInfo.cbSize = (uint)Marshal.SizeOf(cursorInfo);
            PInvoke.GetCursorInfo(ref cursorInfo);

            //var monitor = PInvoke.User32.MonitorFromPoint(cursorInfo.ptScreenPos, PInvoke.User32.MonitorOptions.MONITOR_DEFAULTTONEAREST);
            //var dpi = PInvoke.User32.GetDpiForMonitor(monitor, PInvoke.User32.MonitorDpiType.EFFECTIVE_DPI, out int dpiX, out int dpiY);
            var dpi = PInvoke.GetDpiForSystem();
            var dpiScaling = Math.Round(dpi / (double)96, 2);

            string mouseCoordinates = $"X: {cursorInfo.ptScreenPos.X}, Y: {cursorInfo.ptScreenPos.Y}";
            string mouseCoordinatesScaled = $"X: {(int)(cursorInfo.ptScreenPos.X / dpiScaling)}, Y: {(int)(cursorInfo.ptScreenPos.Y / dpiScaling)}";
            string mouseCoordinatesWindow = $"X: {cursorInfo.ptScreenPos.X - _offsetLeft}, Y: {cursorInfo.ptScreenPos.Y - _offsetTop}";
            string mouseCoordinatesWindowScaled = $"X: {(int)((cursorInfo.ptScreenPos.X - _offsetLeft) / dpiScaling)}, Y: {(int)((cursorInfo.ptScreenPos.Y - _offsetTop) / dpiScaling)}";

            int windowMouseX = cursorInfo.ptScreenPos.X - _offsetLeft;
            int windowMouseY = cursorInfo.ptScreenPos.Y - _offsetTop;

            if (_adaptiveCapturePolicy.NotifyMouseMoved(windowMouseX, windowMouseY))
            {
                WakeUpScreenCaptureLoop();
            }

            WeakReferenceMessenger.Default.Send(new MouseUpdatedMessage(new MouseUpdatedMessageParams
            {
                CoordsMouseX = windowMouseX,
                CoordsMouseY = windowMouseY
            }));

            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: {mouseCoordinates}");
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: {mouseCoordinatesScaled} (SCALED)");
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: {mouseCoordinatesWindow}");
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: {mouseCoordinatesWindowScaled} (SCALED)");

            _delayUpdateMouse = 100;
        }

        #endregion
    }
}
