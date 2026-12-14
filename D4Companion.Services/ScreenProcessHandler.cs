using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Messages;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Structure;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Media;

namespace D4Companion.Services
{
    public class ScreenProcessHandler : IScreenProcessHandler
    {
        private readonly ILogger _logger;
        private readonly IAffixManager _affixManager;
        private readonly IOcrHandler _ocrHandler;
        private readonly ISettingsManager _settingsManager;
        private readonly ISystemPresetManager _systemPresetManager;
        private readonly ITradeItemManager _tradeItemManager;
        private readonly CharacterSnapshotService? _characterSnapshot;

        private readonly object _mouseLock = new();
        private int _mouseCoordsX;
        private int _mouseCoordsY;
        private Point? _lastProcessedMousePosition;
        private Image<Bgr, byte>? _currentScreenTooltip;
        private Image<Gray, byte>? _currentScreenTooltipFilter;
        private ItemTooltipDescriptor _currentTooltip = new ItemTooltipDescriptor();
        Dictionary<string, Image<Gray, byte>> _imageListItemTooltips = new Dictionary<string, Image<Gray, byte>>();
        Dictionary<string, Image<Gray, byte>> _imageListItemAffixLocations = new Dictionary<string, Image<Gray, byte>>();
        Dictionary<string, Image<Gray, byte>> _imageListItemAspectLocations = new Dictionary<string, Image<Gray, byte>>();
        Dictionary<string, Image<Gray, byte>> _imageListItemSocketLocations = new Dictionary<string, Image<Gray, byte>>();
        Dictionary<string, Image<Gray, byte>> _imageListItemSplitterLocations = new Dictionary<string, Image<Gray, byte>>();
        private readonly FramePublicationGate _publicationGate = new();
        private sealed record Frame(Bitmap Bitmap, long Generation, Point Mouse, long Session) : IDisposable
        {
            public void Dispose() => Bitmap.Dispose();
        }
        private readonly LatestFrameWorker<Frame> _frames;
        private long _currentCaptureSession;
        private long _processedGeneration = -1;
        private long _lastRecognitionLogAt;
        private string? _lastRecognitionStage;
        private object _lockCloneImage = new object();
        private object _lockOcrDebugInfo = new object();
        private string _previousItemRarity = string.Empty;
        private string _previousItemType = string.Empty;        
        private int _previousItemPower = 0;

        private bool _updateAvailableImages = false;
        private bool _updateBrightnessThreshold = false;

        // Frame deduplication cache (P0-1)
        private const int MaxConsecutiveCachedHits = 30;
        private FrameFingerprint? _lastTooltipFingerprint;
        private Rectangle _lastTooltipScreenRect;
        private ItemTooltipDescriptor? _cachedTooltipResult;
        private FrameFingerprint? _lastEmptyScanFingerprint;
        private Rectangle _lastEmptyScanRect;
        private int _consecutiveCachedHits = 0;
        private long _lastCacheRefreshTimestamp;
        private long _totalFramesProcessed = 0;
        private long _deduplicatedFramesCount = 0;
        private long _ocrRunCount = 0;
        private volatile bool _invalidateFrameCache = false;

        // Start of Constructors region

        #region Constructors

        public ScreenProcessHandler(ILogger<ScreenProcessHandler> logger, IAffixManager affixManager,
            IOcrHandler ocrHandler, ISettingsManager settingsManager, ISystemPresetManager systemPresetManager, ITradeItemManager tradeItemManager,
            CharacterSnapshotService? characterSnapshot = null)
        {
            // Init services
            _affixManager = affixManager;
            _logger = logger;
            _ocrHandler = ocrHandler;
            _settingsManager = settingsManager;
            _systemPresetManager = systemPresetManager;
            _tradeItemManager = tradeItemManager;
            _characterSnapshot = characterSnapshot;
            _frames = new LatestFrameWorker<Frame>(frame =>
            {
                if (!_publicationGate.TryGetGeneration(out var current) || frame.Generation != current) return;
                _currentCaptureSession = frame.Session;
                ProcessScreen(frame.Bitmap, current, frame.Mouse);
                if (_settingsManager.Settings.OverlayUpdateDelay > 0)
                    Thread.Sleep(_settingsManager.Settings.OverlayUpdateDelay);
            }, ex => _logger.LogError(ex, "Frame processing failed"));

            // Init messages
            WeakReferenceMessenger.Default.Register<AffixLanguageChangedMessage>(this, HandleAffixLanguageChangedMessage);
            WeakReferenceMessenger.Default.Register<AffixPresetChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<AvailableImagesChangedMessage>(this, HandleAvailableImagesChangedMessage);
            WeakReferenceMessenger.Default.Register<BrightnessThresholdChangedMessage>(this, HandleBrightnessThresholdChangedMessage);
            WeakReferenceMessenger.Default.Register<DungeonTiersEnabledChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<ScreenCaptureReadyMessage>(this, HandleScreenCaptureReadyMessage);
            WeakReferenceMessenger.Default.Register<SelectedAffixesChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<SelectedAspectsChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<SelectedRunesChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<SelectedSigilsChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<SelectedUniquesChangedMessage>(this, HandleCacheInvalidationMessage);
            WeakReferenceMessenger.Default.Register<SystemPresetChangedMessage>(this, HandleSystemPresetChangedMessage);
            WeakReferenceMessenger.Default.Register<ToggleOverlayMessage>(this, HandleToggleOverlayMessage);
            WeakReferenceMessenger.Default.Register<ToggleOverlayFromGUIMessage>(this, HandleToggleOverlayFromGUIMessage);
            WeakReferenceMessenger.Default.Register<MouseUpdatedMessage>(this, HandleMouseUpdatedMessage);

            // Init image list.
            LoadImageList();
        }

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Properties region

        #region Properties

        public bool IsEnabled
        {
            get => _publicationGate.IsEnabled;
            set
            {
                _publicationGate.SetEnabled(value, PublishEmptyTooltip);
                if (!value) _frames.Clear();
            }
        }

        #endregion

        // Start of Event handlers region

        #region Event handlers

        private void HandleAffixLanguageChangedMessage(object recipient, AffixLanguageChangedMessage message)
        {
            _updateAvailableImages = true;
            _invalidateFrameCache = true;
        }

        private void HandleAvailableImagesChangedMessage(object recipient, AvailableImagesChangedMessage message)
        {
            _updateAvailableImages = true;
            _invalidateFrameCache = true;
        }

        private void HandleBrightnessThresholdChangedMessage(object recipient, BrightnessThresholdChangedMessage message)
        {
            _updateBrightnessThreshold = true;
            _invalidateFrameCache = true;
        }

        private void HandleCacheInvalidationMessage(object recipient, object message)
        {
            _invalidateFrameCache = true;
        }

        private void HandleScreenCaptureReadyMessage(object recipient, ScreenCaptureReadyMessage message)
        {
            var parameters = message.Value;
            var frame = parameters.CurrentScreen;
            parameters.CurrentScreen = null;

            // Capture loss must invalidate even while OCR is still processing an older frame.
            if (frame == null)
            {
                _invalidateFrameCache = true;
                _publicationGate.Invalidate(PublishEmptyTooltip);
                _frames.Clear();
                return;
            }

            if (!_publicationGate.TryGetGeneration(out long generation))
            {
                frame.Dispose();
                return;
            }

            Point mouse;
            lock (_mouseLock) mouse = new Point(_mouseCoordsX, _mouseCoordsY);
            _frames.Post(new(frame, generation, mouse, _characterSnapshot?.CaptureSession ?? 0));
        }

        private static void PublishEmptyTooltip()
        {
            WeakReferenceMessenger.Default.Send(new TooltipDataReadyMessage(new TooltipDataReadyMessageParams
            {
                Tooltip = new ItemTooltipDescriptor()
            }));
        }

        private bool HasMoved(Point original)
        {
            lock (_mouseLock) return Math.Abs(original.X - _mouseCoordsX) + Math.Abs(original.Y - _mouseCoordsY) > 15;
        }

        private void PublishTooltip(long generation, ItemTooltipDescriptor tooltip)
        {
            _publicationGate.TryPublish(generation, () =>
            {
                // A completed scan can still belong to the previously hovered item. Save its
                // verified snapshot but never paint it over a different slot.
                if (_characterSnapshot != null && _currentCaptureSession != _characterSnapshot.CaptureSession)
                {
                    _invalidateFrameCache = true;
                    return;
                }
                RecognitionDiagnostics.UpdateRecognizedItem(tooltip.ItemType, tooltip.TrackedAffixIndices.Count);
                WeakReferenceMessenger.Default.Send(new TooltipDataReadyMessage(new TooltipDataReadyMessageParams
                {
                    Tooltip = tooltip
                }));
            });
        }

        private void HandleSystemPresetChangedMessage(object recipient, SystemPresetChangedMessage message)
        {
            _invalidateFrameCache = true;
            LoadImageList();
        }

        private void HandleToggleOverlayMessage(object recipient, ToggleOverlayMessage message)
        {
            var toggleOverlayMessageParams = message.Value;

            IsEnabled = toggleOverlayMessageParams.IsEnabled;
            _invalidateFrameCache = true;
        }

        private void HandleToggleOverlayFromGUIMessage(object recipient, ToggleOverlayFromGUIMessage message)
        {
            var toggleOverlayFromGUIMessageParams = message.Value;

            IsEnabled = toggleOverlayFromGUIMessageParams.IsEnabled;
            _invalidateFrameCache = true;
        }

        private void HandleMouseUpdatedMessage(object recipient, MouseUpdatedMessage message)
        {
            var mouseUpdatedMessageParams = message.Value;

            lock (_mouseLock)
            {
                _mouseCoordsX = mouseUpdatedMessageParams.CoordsMouseX;
                _mouseCoordsY = mouseUpdatedMessageParams.CoordsMouseY;
            }
        }

        #endregion

        // Start of Methods region

        #region Methods

        private void LoadImageList()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            _imageListItemTooltips.Clear();
            _imageListItemAffixLocations.Clear();
            _imageListItemAspectLocations.Clear();
            _imageListItemSocketLocations.Clear();
            _imageListItemSplitterLocations.Clear();

            string systemPreset = _settingsManager.Settings.SelectedSystemPreset;
            string directory = $"Images\\{systemPreset}\\";
            if (!Directory.Exists(directory))
            {
                WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                {
                    Message = $"System preset not found at \"{directory}\". Go to settings to select one."
                }));
                return;
            }

            // Local function for loading template matching images
            void LoadTemplateMatchingImageDirectory(string folder, Dictionary<string, Image<Gray, byte>> imageDictionary, Func<string, bool>? fileNameFilter, Func<string, bool>? languageFilter, bool applyBinaryThreshold)
            {
                directory = string.IsNullOrWhiteSpace(folder) ? $"Images\\{systemPreset}\\" : $"Images\\{systemPreset}\\{folder}\\";
                if (Directory.Exists(directory))
                {
                    var fileEntries = Directory.EnumerateFiles(directory).Where(tooltip => tooltip.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
                    if (fileNameFilter != null)
                    {
                        fileEntries = fileEntries.Where(fileName => fileNameFilter(fileName));
                    }

                    if (languageFilter != null)
                    {
                        int count = fileEntries.Where(fileName => languageFilter(fileName)).Count();
                        if (count > 0)
                        {
                            fileEntries = fileEntries.Where(fileName => languageFilter(fileName));
                        }
                        else
                        {
                            // No specific language image available use the general one.
                            fileEntries = fileEntries.Where(fileName =>
                                !fileName.Contains("deDE",StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("enUS", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("esES", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("esMX", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("frFR", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("itIT", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("jaJP", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("koKR", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("plPL", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("ptBR", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("ruRU", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("trTR", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("zhCN", StringComparison.OrdinalIgnoreCase) &&
                                !fileName.Contains("zhTW", StringComparison.OrdinalIgnoreCase));
                        }
                    }

                    foreach (string fileName in fileEntries)
                    {
                        var image = new Image<Gray, byte>(fileName);
                        if (applyBinaryThreshold) 
                        {
                            image = image.ThresholdBinaryInv(new Gray(_settingsManager.Settings.ThresholdMin), new Gray(_settingsManager.Settings.ThresholdMax));
                        }

                        imageDictionary.TryAdd(Path.GetFileName(fileName).ToLower(), image);
                    }
                }
            }

            string currentLanguage = _settingsManager.Settings.SelectedAffixLanguage;
            LoadTemplateMatchingImageDirectory("Tooltips", _imageListItemTooltips, fileName => fileName.Contains("tooltip_gc_"), language => language.Contains($"_{currentLanguage}", StringComparison.OrdinalIgnoreCase), false);
            LoadTemplateMatchingImageDirectory("Tooltips", _imageListItemTooltips, fileName => fileName.Contains("tooltip_kb_"), language => language.Contains($"_{currentLanguage}", StringComparison.OrdinalIgnoreCase), false);
            LoadTemplateMatchingImageDirectory(string.Empty, _imageListItemAffixLocations, fileName => fileName.Contains("dot-affixes_"), null, true);
            LoadTemplateMatchingImageDirectory(string.Empty, _imageListItemAspectLocations, fileName => fileName.Contains("dot-aspects_"), null, true);
            LoadTemplateMatchingImageDirectory(string.Empty, _imageListItemSocketLocations, fileName => fileName.Contains("dot-socket_"), null, true);
            LoadTemplateMatchingImageDirectory(string.Empty, _imageListItemSplitterLocations, fileName => fileName.Contains("dot-splitter"), null, true);

            // Verify image list
            VerifyImageList();
        }

        private void VerifyImageList()
        {
            try
            {
                string systemPreset = _settingsManager.Settings.SelectedSystemPreset;
                string directory = $"Images\\{systemPreset}\\";
                var files = Directory.GetFiles(directory);

                void SendMissingPresetImageMessage(string file)
                {
                    WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                    {
                        Message = $"System preset {systemPreset} image missing: {file}"
                    }));
                }

                if (!files.Any(f => f.Contains("dot-affixes_greater", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-affixes_greater.png");
                if (!files.Any(f => f.Contains("dot-affixes_normal", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-affixes_normal.png");
                if (!files.Any(f => f.Contains("dot-affixes_reroll", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-affixes_reroll.png");
                if (!files.Any(f => f.Contains("dot-affixes_temper_", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-affixes_temper_*.png");
                if (!files.Any(f => f.Contains("dot-affixes_rune_", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-affixes_rune_*.png");
                if (!files.Any(f => f.Contains("dot-aspects_legendary", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-aspects_legendary.png");
                if (!files.Any(f => f.Contains("dot-aspects_unique", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-aspects_unique.png");
                if (!files.Any(f => f.Contains("dot-aspects_mythic", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-aspects_mythic.png");
                if (!files.Any(f => f.Contains("dot-socket_1", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_1.png");
                if (!files.Any(f => f.Contains("dot-socket_1_mask", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_1_mask.png");
                if (!files.Any(f => f.Contains("dot-socket_invocation", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_invocation.png");
                if (!files.Any(f => f.Contains("dot-socket_invocation_mask", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_invocation_mask.png");
                if (!files.Any(f => f.Contains("dot-socket_ritual", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_ritual.png");
                if (!files.Any(f => f.Contains("dot-socket_ritual_mask", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-socket_ritual_mask.png");
                if (!files.Any(f => f.Contains("dot-splitter", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-splitter.png");
                if (!files.Any(f => f.Contains("dot-splitter_top", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("dot-splitter_top.png");

                directory = $"Images\\{systemPreset}\\Tooltips\\";
                files = Directory.GetFiles(directory);

                if (!files.Any(f => f.Contains("tooltip_kb_all", StringComparison.OrdinalIgnoreCase))) SendMissingPresetImageMessage("tooltip_kb_all.png");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
            }
        }

        private void ClearFrameDedupCache()
        {
            _lastTooltipFingerprint = null;
            _lastTooltipScreenRect = Rectangle.Empty;
            _cachedTooltipResult = null;
            _lastEmptyScanFingerprint = null;
            _lastEmptyScanRect = Rectangle.Empty;
            _consecutiveCachedHits = 0;
            _lastCacheRefreshTimestamp = 0;
        }

        private Rectangle ComputeTooltipScanRect(Bitmap currentScreenBitmap, Point mousePosition)
        {
            return TooltipScanGeometry.GetScanRectangle(
                currentScreenBitmap.Width,
                currentScreenBitmap.Height,
                mousePosition.X,
                _settingsManager.Settings.TooltipWidth,
                _settingsManager.Settings.ScanHeight,
                _settingsManager.Settings.ControllerMode);
        }

        private void PublishFrameActivity(bool frameChanged, bool wasDeduplicated)
        {
            WeakReferenceMessenger.Default.Send(new ScreenProcessFrameActivityMessage(new ScreenProcessFrameActivityMessageParams
            {
                FrameChanged = frameChanged,
                WasDeduplicated = wasDeduplicated,
                TotalFrames = _totalFramesProcessed,
                DeduplicatedFrames = _deduplicatedFramesCount,
                OcrInvocations = _ocrRunCount
            }));
        }

        private void ProcessScreen(Bitmap? currentScreen, long generation, Point mousePosition)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            if (currentScreen == null) return;

            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                _totalFramesProcessed++;
                if (_processedGeneration != generation)
                {
                    _processedGeneration = generation;
                    ClearFrameDedupCache();
                    _currentTooltip = new ItemTooltipDescriptor();
                    _lastProcessedMousePosition = null;
                    _previousItemPower = 0;
                    _previousItemType = string.Empty;
                    _previousItemRarity = string.Empty;
                }

                // Reload images when:
                // - New images have been added
                // - The brightness threshold setting has been changed
                // - Affix language has been changed
                if (_updateAvailableImages || _updateBrightnessThreshold)
                {
                    LoadImageList();
                    _updateAvailableImages = false;
                    _updateBrightnessThreshold = false;
                    _invalidateFrameCache = true;
                }

                if (_invalidateFrameCache)
                {
                    ClearFrameDedupCache();
                    _invalidateFrameCache = false;
                }

                if (currentScreen.Height < 100)
                {
                    ClearFrameDedupCache();
                    _currentTooltip = new ItemTooltipDescriptor();

                    // Publish empty tooltip to clear overlay.
                    PublishTooltip(generation, _currentTooltip);
                    PublishFrameActivity(frameChanged: false, wasDeduplicated: false);
                    return;
                }

                bool controllerMode = _settingsManager.Settings.ControllerMode;
                bool sameHover = TooltipReusePolicy.IsSameHover(mousePosition, _lastProcessedMousePosition, controllerMode);
                bool cacheFresh = _lastCacheRefreshTimestamp != 0 && TooltipReusePolicy.IsCacheFresh(
                    System.Diagnostics.Stopwatch.GetElapsedTime(_lastCacheRefreshTimestamp));
                bool dedupEnabled = _characterSnapshot?.IsCapturing != true && _settingsManager.Settings.IsFrameDeduplicationEnabled && !_settingsManager.Settings.IsDebugInfoEnabled && sameHover && cacheFresh;
                Rectangle currentScanRect = ComputeTooltipScanRect(currentScreen, mousePosition);

                // Fast-path A1: identical tooltip still at the same screen coordinates.
                if (dedupEnabled &&
                    _cachedTooltipResult != null &&
                    _lastTooltipFingerprint != null &&
                    !_lastTooltipScreenRect.IsEmpty &&
                    _consecutiveCachedHits < MaxConsecutiveCachedHits)
                {
                    var currentTooltipFp = FrameFingerprint.ComputeFromBitmap(currentScreen, _lastTooltipScreenRect);
                    if (currentTooltipFp != null && currentTooltipFp.IsSimilarTo(_lastTooltipFingerprint))
                    {
                        _deduplicatedFramesCount++;
                        _consecutiveCachedHits++;
                        watch.Stop();
                        PublishFrameActivity(frameChanged: false, wasDeduplicated: true);
                        return;
                    }
                }

                // Fast-path A2: no tooltip previously found and the scan ROI around cursor is unchanged.
                if (dedupEnabled &&
                    _cachedTooltipResult == null &&
                    _lastEmptyScanFingerprint != null &&
                    _lastEmptyScanRect == currentScanRect &&
                    _consecutiveCachedHits < MaxConsecutiveCachedHits)
                {
                    var currentEmptyFp = FrameFingerprint.ComputeFromBitmap(currentScreen, currentScanRect);
                    if (currentEmptyFp != null && currentEmptyFp.IsSimilarTo(_lastEmptyScanFingerprint))
                    {
                        _deduplicatedFramesCount++;
                        _consecutiveCachedHits++;
                        watch.Stop();
                        PublishFrameActivity(frameChanged: false, wasDeduplicated: true);
                        return;
                    }
                }

                bool hadCachedTooltip = _cachedTooltipResult != null;

                // Clear previous tooltip
                var previousTooltipRect = new Rectangle(_currentTooltip.Location.X + _currentTooltip.OffsetX,
                    _currentTooltip.Location.Y, _currentTooltip.Location.Width, _currentTooltip.Location.Height);
                _previousItemPower = _currentTooltip.ItemPower;
                _previousItemType = _currentTooltip.ItemType;
                _previousItemRarity = _currentTooltip.ItemRarity;

                _currentTooltip = new ItemTooltipDescriptor();

                bool result = FindTooltips(currentScreen, currentScanRect, controllerMode, out var probe);
                bool tooltipFound = result;
                FrameFingerprint? detectedTooltipFp = null;
                Rectangle detectedTooltipScreenRect = Rectangle.Empty;

                if (result)
                {
                    detectedTooltipScreenRect = new Rectangle(
                        _currentTooltip.Location.X + _currentTooltip.OffsetX,
                        _currentTooltip.Location.Y,
                        _currentTooltip.Location.Width,
                        _currentTooltip.Location.Height);
                    detectedTooltipFp = FrameFingerprint.ComputeFromBitmap(currentScreen, detectedTooltipScreenRect);

                    // Fast-path B: identical tooltip content found (possibly shifted on screen).
                    if (dedupEnabled &&
                        _cachedTooltipResult != null &&
                        _lastTooltipFingerprint != null &&
                        detectedTooltipFp != null &&
                        detectedTooltipFp.IsSimilarTo(_lastTooltipFingerprint) &&
                        _consecutiveCachedHits < MaxConsecutiveCachedHits)
                    {
                        _cachedTooltipResult.Location = _currentTooltip.Location;
                        _cachedTooltipResult.OffsetX = _currentTooltip.OffsetX;
                        _cachedTooltipResult.OffsetY = _currentTooltip.OffsetY;
                        _currentTooltip = _cachedTooltipResult;
                        _lastTooltipScreenRect = detectedTooltipScreenRect;
                        _deduplicatedFramesCount++;
                        _consecutiveCachedHits++;

                        watch.Stop();
                        _currentTooltip.PerformanceResults["Total"] = (int)watch.ElapsedMilliseconds;
                        PublishTooltip(generation, _currentTooltip);
                        PublishFrameActivity(frameChanged: false, wasDeduplicated: true);
                        return;
                    }
                }

                // First search for affix, aspect, and socket locations
                // Those are used to set the affix areas and limit the search area for the item types.
                if (result)
                {
                    FindItemAffixLocations();
                    FindItemAspectLocations();
                    if (probe.Template == "chinese-tooltip-border")
                        _currentTooltip.IsUniqueItem |= _currentTooltip.ItemRarity is ItemRarityConstants.Unique or ItemRarityConstants.Mythic;
                    if (_settingsManager.Settings.IsSocketDetectionEnabled)
                    {
                        FindItemSocketLocations();
                    }
                    FindItemSplitterLocations();

                    // Remove invalid socket locations based on affix locations.
                    RemoveInvalidSocketLocations();
                    // Remove invalid affix locations based on aspect and socket locations.
                    RemoveInvalidAffixLocations();
                }
                else
                {
                    // Reset item type info when there is no tooltip on your screen
                    _previousItemPower = 0;
                    _previousItemType = string.Empty;
                    _previousItemRarity = string.Empty;
                }

                // Set affix areas
                if (_currentTooltip.ItemAffixLocations.Any())
                {
                    FindItemAffixAreas();
                }

                // Set aspect areas
                if (!_currentTooltip.ItemAspectLocation.IsEmpty)
                {
                    FindItemAspectAreas();
                }

                // Processes top of tooltip for itemtypes and power info
                if (result)
                {
                    if (!string.IsNullOrEmpty(_currentTooltip.ItemType))
                    {
                        // Border fallback already verified the title and power on this frame.
                        result = true;
                    }
                    else if (_currentTooltip.ItemSplitterLocations.Any() && _currentTooltip.HasTooltipTopSplitter)
                    {
                        result = FindItemTypesPower();
                    }
                    else
                    {
                        // The title may have scrolled out of view. Only reuse its type while
                        // the mouse and tooltip anchor remain unchanged; controller selection
                        // cannot establish that continuity from a mouse position.
                        var currentTooltipRect = new Rectangle(_currentTooltip.Location.X + _currentTooltip.OffsetX,
                            _currentTooltip.Location.Y, _currentTooltip.Location.Width, _currentTooltip.Location.Height);
                        bool canCarry = TooltipReusePolicy.CanCarryType(mousePosition, _lastProcessedMousePosition,
                            controllerMode, previousTooltipRect, currentTooltipRect);
                        if (canCarry)
                        {
                            _currentTooltip.ItemPower = _previousItemPower;
                            _currentTooltip.ItemType = _previousItemType;
                            _currentTooltip.ItemRarity = _previousItemRarity;
                        }
                        result = !string.IsNullOrWhiteSpace(_currentTooltip.ItemType);
                    }

                    // Clear affix/aspect locations when itemtype is not found.
                    if (!result)
                    {
                        _currentTooltip.ItemAffixLocations.Clear();
                        _currentTooltip.ItemAspectLocation = new Rectangle();
                    }
                }

                // Skip disabled item types - Config
                if (_currentTooltip.ItemType.Equals(ItemTypeConstants.Rune) && !_settingsManager.Settings.IsRuneDetectionEnabled)
                {
                    _currentTooltip.ItemAffixLocations.Clear();
                }

                // Skip disabled item types - Not implemented
                if (_currentTooltip.ItemType.Equals(ItemTypeConstants.Charm) ||
                    _currentTooltip.ItemType.Equals(ItemTypeConstants.HoradricSeal) ||
                    _currentTooltip.ItemType.Equals(ItemTypeConstants.DungeonEscalation))
                {
                    _currentTooltip.ItemAffixLocations.Clear();
                }

                // Skip disabled item types - Seasonal
                //if (_currentTooltip.ItemType.Equals(ItemTypeConstants))
                //{
                //    _currentTooltip.ItemAffixLocations.Clear();
                //}

                // Update affix areas
                // - Requires item type information
                if (_currentTooltip.ItemAffixLocations.Any())
                {
                    // Ignore for now. Most items no longer have implicit affixes.

                    // Weapons: no implicits
                    // Armor: no implicits
                    // Jewelry: no implicits
                    // Uniques: no implicits
                    // Mythics: some have fixed implicit / inherent properties
                    // Shields: block and other implicits
                    // Boots: implicits no longer seperated from normal affixes.

                    //UpdateItemAffixAreas();
                }

                Parallel.Invoke(
                                () =>
                                {
                                    bool useTextSearch = result && probe.Template == "chinese-tooltip-border" &&
                                        _currentTooltip.ItemType is not (ItemTypeConstants.Rune or ItemTypeConstants.Sigil
                                            or ItemTypeConstants.Charm or ItemTypeConstants.HoradricSeal or ItemTypeConstants.DungeonEscalation);
                                    var templateMarkers = useTextSearch
                                        ? _currentTooltip.ItemAffixLocations.Select(marker => marker.Location).ToArray()
                                        : Array.Empty<Rectangle>();
                                    if (_currentTooltip.ItemAffixLocations.Any())
                                    {
                                        FindItemAffixes();
                                        UpdateItemAffixAreasWithOcrResults();
                                    }
                                    if (useTextSearch)
                                        FindChineseAffixesByText(templateMarkers);
                                },
                                () =>
                                {
                                    // Aspect detection should be enabled,
                                    // and only search for aspects when the item tooltip contains one.
                                    if (_settingsManager.Settings.IsAspectDetectionEnabled &&
                                    !_currentTooltip.ItemAspectLocation.IsEmpty && !_currentTooltip.IsUniqueItem)
                                    {
                                        FindItemAspects();
                                    }
                                    else if (_settingsManager.Settings.IsUniqueDetectionEnabled &&
                                    !_currentTooltip.ItemAspectLocation.IsEmpty && _currentTooltip.IsUniqueItem)
                                    {
                                        FindItemUniqueAspects();
                                    }
                                    else
                                    {
                                        // Remove unique aspect
                                        _currentTooltip.ItemAspectLocation = new Rectangle();
                                    }
                                });

                // Find tradable item
                if (_settingsManager.Settings.IsTradeOverlayEnabled && !_currentTooltip.HasUnclassifiedAffixes && _currentTooltip.ItemAffixes.Any())
                {
                    _currentTooltip.TradeItem = _tradeItemManager.FindTradeItem(_currentTooltip.ItemType, _currentTooltip.ItemAffixes, _currentTooltip.ItemAffixAreas);
                }

                // Multi build mode
                if (_settingsManager.Settings.IsMultiBuildModeEnabled && !_currentTooltip.HasUnclassifiedAffixes)
                {
                    SetMultiBuildMode();
                }

                watch.Stop();
                var elapsedMs = watch.ElapsedMilliseconds;

                _currentTooltip.PerformanceResults["Total"] = (int)elapsedMs;

                if (result && detectedTooltipFp != null)
                {
                    _ocrRunCount++;
                    _cachedTooltipResult = _currentTooltip;
                    _lastTooltipFingerprint = detectedTooltipFp;
                    _lastTooltipScreenRect = detectedTooltipScreenRect;
                    _lastEmptyScanFingerprint = null;
                    _lastEmptyScanRect = Rectangle.Empty;
                    _consecutiveCachedHits = 0;
                    PublishFrameActivity(frameChanged: true, wasDeduplicated: false);
                }
                else
                {
                    _cachedTooltipResult = null;
                    _lastTooltipFingerprint = null;
                    _lastTooltipScreenRect = Rectangle.Empty;
                    // A located tooltip whose OCR failed is not an empty screen. Retry it
                    // instead of suppressing recognition for the next cached frames.
                    _lastEmptyScanRect = tooltipFound ? Rectangle.Empty : currentScanRect;
                    _lastEmptyScanFingerprint = tooltipFound ? null : FrameFingerprint.ComputeFromBitmap(currentScreen, currentScanRect);
                    _consecutiveCachedHits = 0;
                    PublishFrameActivity(frameChanged: hadCachedTooltip, wasDeduplicated: false);
                }

                LogRecognition(currentScreen, mousePosition, currentScanRect, probe, tooltipFound, result, elapsedMs);
                _lastProcessedMousePosition = mousePosition;
                _lastCacheRefreshTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
                if (!controllerMode && _characterSnapshot?.IsCapturing == true && HasMoved(mousePosition))
                {
                    _publicationGate.TryPublish(generation, () =>
                    {
                        if (_currentCaptureSession == _characterSnapshot.CaptureSession && _currentTooltip.IsEquipped)
                            _characterSnapshot.TryCaptureFromTooltip(_currentTooltip);
                        PublishEmptyTooltip();
                    });
                    _invalidateFrameCache = true;
                }
                else PublishTooltip(generation, _currentTooltip);

                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Tooltip data ready:");
                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}:    Item type: {_currentTooltip.ItemType}");
                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}:    Item power: {_currentTooltip.ItemPower}");
                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}:    Item affixes: {_currentTooltip.ItemAffixes.Count}");
                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}:    Item aspect: {!string.IsNullOrEmpty(_currentTooltip.ItemAspect.Id)}");
                _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Total Elapsed time: {elapsedMs}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, MethodBase.GetCurrentMethod()?.Name);
                _invalidateFrameCache = true;
                _lastProcessedMousePosition = null;
                _currentTooltip = new ItemTooltipDescriptor();
                PublishTooltip(generation, _currentTooltip);
            }
        }

        private void LogRecognition(Bitmap frame, Point cursor, Rectangle scan,
            (int Count, string Template, double Error) probe, bool tooltipFound, bool typeFound, long elapsedMs)
        {
            var tooltip = _currentTooltip;
            string stage = probe.Count == 0 && !tooltipFound ? "no-templates"
                : !tooltipFound ? "tooltip-not-found"
                : !typeFound ? "item-type-not-found"
                : tooltip.OcrResultAffixes.Count == 0 ? "no-affix-ocr"
                : tooltip.TrackedAffixIndices.Count == 0 ? "no-preset-hits"
                : "tracked";
            long now = Environment.TickCount64;
            if (stage == _lastRecognitionStage && now - _lastRecognitionLogAt < 5000)
                return;

            _lastRecognitionStage = stage;
            _lastRecognitionLogAt = now;
            var settings = _settingsManager.Settings;
            _logger.LogInformation(
                "Recognition {Stage} frame={Width}x{Height} cursor={Cursor} scan={Scan} systemPreset={SystemPreset} language={Language} configuredOcr={Engine} templateCount={TemplateCount} bestTemplate={Template} error={Error:F4} threshold={Threshold:F4} crop={Crop} cropOffsetX={Offset} titleHeight={TitleHeight} type={ItemType} power={Power} affixMarkers={Markers} affixRows={Rows} lowConfidenceRows={LowConfidence} aspectIdentified={AspectIdentified} selectedPreset={Preset} trackedRows={Tracked} timeMs={Elapsed}",
                stage, frame.Width, frame.Height, cursor, scan, settings.SelectedSystemPreset,
                settings.SelectedAffixLanguage, settings.OcrEngineType, probe.Count, probe.Template, probe.Error,
                settings.ThresholdSimilarityTooltip, tooltip.Location, tooltip.OffsetX, settings.TooltipMaxHeight,
                tooltip.ItemType, tooltip.ItemPower, tooltip.ItemAffixLocations.Count, tooltip.OcrResultAffixes.Count,
                tooltip.OcrResultAffixes.Count(row => row.OcrResult.IsLowConfidence),
                !string.IsNullOrWhiteSpace(tooltip.OcrResultAspect.AffixId), settings.SelectedAffixPreset,
                tooltip.TrackedAffixIndices.Count, elapsedMs);
        }

        private static (double Similarity, Point Location) FindMatchTemplate(Image<Gray, byte> image, Image<Gray, byte> template)
        {
            var minVal = 0.0;
            var maxVal = 0.0;
            var minLoc = new Point();
            var maxLoc = new Point();
            using var result = new Mat();

            CvInvoke.MatchTemplate(image, template, result, TemplateMatchingType.SqdiffNormed);
            CvInvoke.MinMaxLoc(result, ref minVal, ref maxVal, ref minLoc, ref maxLoc);

            return (minVal, minLoc);
        }

        private static (double Similarity, Point Location) FindMatchTemplateMasked(Image<Gray, byte> image, Image<Gray, byte> template, Image<Gray, byte> templateMasked)
        {
            var minVal = 0.0;
            var maxVal = 0.0;
            var minLoc = new Point();
            var maxLoc = new Point();
            using var result = new Mat();

            CvInvoke.MatchTemplate(image, template, result, TemplateMatchingType.SqdiffNormed, templateMasked);
            CvInvoke.MinMaxLoc(result, ref minVal, ref maxVal, ref minLoc, ref maxLoc);

            return (minVal, minLoc);
        }

        /// <summary>
        /// Searches the current screen for an item tooltip.
        /// </summary>
        /// <returns>True when item tooltip is found.</returns>
        private bool FindTooltips(Bitmap currentScreenBitmap, Rectangle scanRect, bool controllerMode,
            out (int Count, string Template, double Error) probe)
        {
            probe = (0, string.Empty, 1.0);
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            // Create ROI for current tooltip
            int scanPosX = scanRect.X;
            int scanPosY = scanRect.Y;
            using var currentScreenSource = currentScreenBitmap.ToImage<Bgr, byte>();
            Rectangle location = Rectangle.Empty;
            if (_characterSnapshot?.IsCapturing == true)
            {
                int left = Math.Max(0, scanRect.Left - _settingsManager.Settings.TooltipWidth);
                var equippedScan = Rectangle.FromLTRB(left, 0, scanRect.Right, currentScreenSource.Height);
                location = FindChineseTooltipByBorder(currentScreenSource, equippedScan, requireEquipped: true);
                if (!location.IsEmpty)
                    _currentTooltip.OffsetX = _currentTooltip.OffsetY = 0;
            }

            // An equipped border match already includes a verified header. Skip the footer
            // template sweep unless the debug view needs its annotated image.
            if (location.IsEmpty || IsDebugInfoEnabled)
            {
                using var currentScreen = controllerMode ? currentScreenSource.Clone() : currentScreenSource.Copy(scanRect);

                // Handle window resize issues
                if (currentScreen.Width == 1) return false;

                // Convert the image to grayscale
                using var currentScreenFilter = currentScreen.Convert<Gray, byte>();

                // Filter Tooltip images
                var tooltipImagesFiltered = controllerMode ?
                    _imageListItemTooltips.Keys.ToList().FindAll(t => (t.StartsWith("tooltip_gc_", StringComparison.OrdinalIgnoreCase) || t.StartsWith("tooltip_kb_", StringComparison.OrdinalIgnoreCase)) && _systemPresetManager.IsControllerActive(t)) :
                    _imageListItemTooltips.Keys.ToList().FindAll(t => t.StartsWith("tooltip_kb_", StringComparison.OrdinalIgnoreCase));

                ConcurrentBag<(ItemTooltipDescriptor Tooltip, double Similarity, string Template)> itemTooltipBag = new();
                Parallel.ForEach(tooltipImagesFiltered, itemTooltip =>
                {
                    var (tooltip, similarity) = FindTooltip(currentScreenFilter, itemTooltip);
                    itemTooltipBag.Add((tooltip, similarity, itemTooltip));
                });

                // Sort results by similarity
                var itemTooltips = itemTooltipBag.OrderBy(item => item.Similarity).ToList();
                var best = itemTooltips.FirstOrDefault();
                probe = (itemTooltips.Count, best.Template ?? string.Empty, best.Tooltip != null ? best.Similarity : 1.0);
                RecognitionDiagnostics.UpdateTooltipProbe(probe.Error, probe.Template,
                    best.Tooltip != null && !best.Tooltip.Location.IsEmpty);

                foreach (var match in itemTooltips)
                {
                    var itemTooltip = match.Tooltip;
                    if (itemTooltip.Location.IsEmpty) continue;

                    if (!location.IsEmpty) break;
                    _currentTooltip.Location = itemTooltip.Location;
                    _currentTooltip.OffsetX = controllerMode ? 0 : scanPosX;
                    _currentTooltip.OffsetY = controllerMode ? 0 : scanPosY;

                    if (IsDebugInfoEnabled)
                    {
                        CvInvoke.Rectangle(currentScreen, itemTooltip.Location, new MCvScalar(0, 0, 255), 2);
                    }

                    // Skip foreach after the first valid tooltip is found.
                    break;
                }

                if (IsDebugInfoEnabled)
                {
                    WeakReferenceMessenger.Default.Send(new ScreenProcessItemTooltipReadyMessage(new ScreenProcessItemTooltipReadyMessageParams
                    {
                        ProcessedScreen = currentScreen.ToBitmap()
                    }));
                }
            }

            if (location.IsEmpty && !_currentTooltip.Location.IsEmpty)
            {
                var templateLocation = _currentTooltip.Location;
                location = Rectangle.Intersect(new Rectangle(Point.Empty, currentScreenSource.Size),
                    new Rectangle(templateLocation.X + _currentTooltip.OffsetX, 0,
                        templateLocation.Width, templateLocation.Height + _currentTooltip.OffsetY));
                _currentTooltip.Location = new Rectangle(templateLocation.X, 0, location.Width, location.Height);
            }
            else
            {
                if (location.IsEmpty)
                    location = FindChineseTooltipByBorder(currentScreenSource, scanRect);
                if (!location.IsEmpty)
                {
                    probe.Template = "chinese-tooltip-border";
                    RecognitionDiagnostics.UpdateTooltipProbe(probe.Error, probe.Template, true);
                }
            }

            if (location.Width > 0 && location.Height > 0)
            {
                _currentScreenTooltip?.Dispose();
                _currentScreenTooltipFilter?.Dispose();
                _currentScreenTooltip = currentScreenSource.Copy(location);
                using var grayscaleTooltip = _currentScreenTooltip.Convert<Gray, byte>();
                _currentScreenTooltipFilter = grayscaleTooltip.ThresholdBinaryInv(new Gray(_settingsManager.Settings.ThresholdMin), new Gray(_settingsManager.Settings.ThresholdMax));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["Tooltip"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return location.Width > 0 && location.Height > 0;
        }

        private Rectangle FindChineseTooltipByBorder(Image<Bgr, byte> frame, Rectangle scanRect, bool requireEquipped = false)
        {
            var settings = _settingsManager.Settings;
            if (!string.Equals(settings.SelectedAffixLanguage, "zhCN", StringComparison.OrdinalIgnoreCase))
                return Rectangle.Empty;

            // The title may be above the footer search area.
            var search = Rectangle.Intersect(new Rectangle(0, 0, frame.Width, frame.Height),
                new Rectangle(scanRect.X, 0, scanRect.Width, frame.Height));
            if (search.Width < 32 || search.Height < 32)
                return Rectangle.Empty;

            using var gray = frame.Convert<Gray, byte>();
            bool useRapidOcr = OcrHandler.UseRapidOcr(settings.OcrEngineType);

            // Fast-path: re-verify the previous tooltip box first before running 4K Canny + Hough border detection.
            var prev = _lastTooltipScreenRect;
            if (!prev.IsEmpty
                && prev.Width >= settings.TooltipWidth * 0.65
                && prev.Height >= 160
                && search.Contains(prev)
                && TryVerifyChineseTooltipCandidate(frame, gray, prev, settings, requireEquipped, useRapidOcr))
            {
                _currentTooltip.PerformanceResults["BorderFastHit"] = 1;
                return prev;
            }

            var candidates = TooltipBorderSearch.Find(gray, search, settings.TooltipWidth);
            _logger.LogDebug("Chinese tooltip border candidates: {Count}", candidates.Count);
            foreach (var bounds in candidates)
            {
                if (!prev.IsEmpty && Math.Abs(bounds.X - prev.X) < 12 && Math.Abs(bounds.Y - prev.Y) < 12
                    && Math.Abs(bounds.Width - prev.Width) < 16)
                    continue;

                if (TryVerifyChineseTooltipCandidate(frame, gray, bounds, settings, requireEquipped, useRapidOcr))
                {
                    _currentTooltip.PerformanceResults["BorderFastHit"] = 0;
                    return bounds;
                }
            }
            return Rectangle.Empty;
        }

        private bool TryVerifyChineseTooltipCandidate(
            Image<Bgr, byte> frame,
            Image<Gray, byte> gray,
            Rectangle bounds,
            SettingsD4 settings,
            bool requireEquipped,
            bool useRapidOcr)
        {
            int margin = Math.Max(4, bounds.Width / 32);
            int titleHeight = Math.Min(bounds.Height / 2, settings.TooltipMaxHeight);
            if (titleHeight < 24 || bounds.Width <= margin * 2)
                return false;

            var header = new Rectangle(bounds.X + margin, bounds.Y + margin,
                bounds.Width * 2 / 3, Math.Max(1, titleHeight - margin));
            string text;
            if (useRapidOcr)
            {
                using var colorCrop = frame.GetSubRect(header);
                using var bitmap = colorCrop.ToBitmap();
                text = _ocrHandler.ConvertToTextUpperTooltipSection(bitmap);
            }
            else
            {
                using var crop = gray.GetSubRect(header);
                using var filtered = new Image<Gray, byte>(crop.Size);
                CvInvoke.Threshold(crop, filtered, 0, 255, ThresholdType.BinaryInv | ThresholdType.Otsu);
                using var bitmap = filtered.ToBitmap();
                text = _ocrHandler.ConvertToTextUpperTooltipSection(bitmap);
            }
            _logger.LogDebug("Chinese tooltip candidate {Bounds}: {Header}", bounds, text.Trim());
            string[] lines = text.Split('\n');
            int powerLine = Array.FindIndex(lines, line =>
            {
                string compact = string.Concat(line.Where(c => !char.IsWhiteSpace(c))).Replace('強', '强');
                return compact.Contains("物品强度", StringComparison.Ordinal) ||
                       compact.Contains("装备强度", StringComparison.Ordinal);
            });
            if (powerLine < 1)
                return false;

            string powerText = lines[powerLine].Trim();
            var type = _ocrHandler.ConvertToItemType(lines[powerLine - 1] + "\n" + powerText);
            var power = _ocrHandler.ConvertToPower(powerText);
            if (string.IsNullOrWhiteSpace(type.TypeId) || type.Similarity < Math.Max(80, settings.MinimalOcrMatchType) ||
                !int.TryParse(power.TextClean, out int itemPower))
                return false;

            bool equipped = HasEquippedHeader(text);
            if (!equipped && requireEquipped)
            {
                int bandHeight = Math.Max(12, bounds.Width / 8);
                int bandTop = Math.Max(0, bounds.Y - bandHeight);
                var badge = Rectangle.FromLTRB(bounds.X + bounds.Width / 6, bandTop,
                    bounds.Right - bounds.Width / 6, bounds.Y + bandHeight / 4);
                if (useRapidOcr && _ocrHandler is OcrHandler rapidBadgeOcr)
                {
                    using var badgeColor = frame.GetSubRect(badge);
                    using var badgeBitmap = badgeColor.ToBitmap();
                    string badgeText = rapidBadgeOcr.RecognizeLineOnly(badgeBitmap);
                    equipped = HasEquippedBadge(badgeText);
                }
                else
                {
                    using var badgeImage = gray.GetSubRect(badge);
                    using var invertedBadge = badgeImage.Not();
                    using var badgeBitmap = invertedBadge.ToBitmap();
                    string badgeText = _ocrHandler.ConvertToTextUpperTooltipSection(badgeBitmap);
                    equipped = HasEquippedBadge(badgeText);
                }
            }
            if (requireEquipped && !equipped)
                return false;

            _currentTooltip.IsEquipped = equipped;
            _currentTooltip.Location = bounds;
            _currentTooltip.ItemType = type.TypeId;
            _currentTooltip.ItemRarity = type.Rarity;
            _currentTooltip.ItemPower = itemPower;
            _currentTooltip.OcrResultItemType = type;
            _currentTooltip.OcrResultPower = power;
            _logger.LogDebug("Chinese tooltip border verified at {Bounds} with item type {Type} and power {Power}",
                bounds, type.TypeId, itemPower);
            return true;
        }

        private (ItemTooltipDescriptor Tooltip, double Similarity) FindTooltip(Image<Gray, byte> currentScreen, string currentItemTooltip)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            ItemTooltipDescriptor tooltip = new ItemTooltipDescriptor();
            double bestSimilarity = 1.0;
            try
            {
                Image<Gray, byte> currentItemTooltipImage;
                lock (_lockCloneImage)
                {
                    currentItemTooltipImage = _imageListItemTooltips[currentItemTooltip].Clone();
                }

                using var template = currentItemTooltipImage;
                if (currentScreen.Width < currentItemTooltipImage.Width ||
                    currentScreen.Height < currentItemTooltipImage.Height)
                    return (tooltip, bestSimilarity);

                var (similarity, location) = FindMatchTemplate(currentScreen, currentItemTooltipImage);
                bestSimilarity = similarity;

                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ({currentItemTooltip}) Similarity: {String.Format("{0:0.0000000000}", minVal)} @ {minLoc.X},{minLoc.Y}");

                if (similarity < _settingsManager.Settings.ThresholdSimilarityTooltip)
                {
                    tooltip.Similarity = similarity;
                    tooltip.Location = new Rectangle(new Point(location.X, 0), new Size(_settingsManager.Settings.TooltipWidth, location.Y));
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }

            return (tooltip, bestSimilarity);
        }

        /// <summary>
        /// Processes top of tooltip for itemtypes and power info
        /// </summary>
        /// <returns></returns>
        private bool FindItemTypesPower()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            int offsetLeft = _settingsManager.Settings.TypeAreaOffsetLeft;
            int offsetRight = _settingsManager.Settings.TypeAreaOffsetRight;
            int startY = Math.Max(0, _currentTooltip.ItemSplitterLocations[0].Location.Y - _settingsManager.Settings.TooltipMaxHeight);
            int height = Math.Min(_currentTooltip.ItemSplitterLocations[0].Location.Y, _settingsManager.Settings.TooltipMaxHeight);
            int width = (_currentScreenTooltip!.Width - offsetLeft - offsetRight) <= 0 ? _currentScreenTooltip!.Width - offsetLeft : (_currentScreenTooltip!.Width - offsetLeft - offsetRight);
            //var area = _currentTooltip.ItemSplitterLocations.Count > 0 ?
            //    _currentScreenTooltipFilter!.Copy(new Rectangle(0 + offset, startY, _currentScreenTooltip!.Width - offset, height)) :
            //    _currentScreenTooltipFilter!;

            var rect = new Rectangle(offsetLeft, startY, width, height);
            using var area = _currentScreenTooltipFilter!.GetSubRect(rect);
            FindItemTypePower(area);
            
            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemTypePowerOcrReadyMessage(new ScreenProcessItemTypePowerOcrReadyMessageParams
                {
                    OcrResultPower = _currentTooltip.OcrResultPower,
                    OcrResultItemType = _currentTooltip.OcrResultItemType
                }));
            }

            _currentTooltip.ItemPower = int.TryParse(_currentTooltip.OcrResultPower.TextClean, out var power) ? power : 0;
            // A visible title that OCR could not read cannot prove this is the previous item.
            _currentTooltip.ItemType = _currentTooltip.OcrResultItemType.TypeId;
            _currentTooltip.ItemRarity = _currentTooltip.OcrResultItemType.Rarity;
            bool result = !string.IsNullOrWhiteSpace(_currentTooltip.ItemType);

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemTypeReadyMessage(new ScreenProcessItemTypeReadyMessageParams
                {
                    ProcessedScreen = area.ToBitmap()
                }));
            }
            
            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["ItemTypePower"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return result;
        }        

        // WinRT sometimes substitutes 己 for 已. Accept this only in the isolated badge crop.
        internal static bool HasEquippedBadge(string text) =>
            HasEquippedHeader(text) || text.Trim() == "己装备";

        internal static bool HasEquippedHeader(string text)
        {
            foreach (var line in text.Split('\n').Take(3))
            {
                string label = string.Concat(line.Where(c => !char.IsWhiteSpace(c)));
                if (label is "已装备" or "已裝備" || label.Equals("Equipped", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void FindItemTypePower(Image<Gray, byte> areaImageSource)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            using var bitmap = areaImageSource.ToBitmap();
            string rawText = _ocrHandler.ConvertToTextUpperTooltipSection(bitmap);
            _currentTooltip.IsEquipped = HasEquippedHeader(rawText);
            OcrResult ocrResultPower = _ocrHandler.ConvertToPower(rawText);
            OcrResultItemType ocrResultItemType = _ocrHandler.ConvertToItemType(rawText);

            _currentTooltip.OcrResultPower = ocrResultPower;
            _currentTooltip.OcrResultItemType = ocrResultItemType;
        }

        /// <summary>
        /// Searches the current tooltip for the affix locations.
        /// </summary>
        /// <returns>True when item affixes are found.</returns>
        private bool FindItemAffixLocations()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            using var currentScreenTooltipFilter = _currentScreenTooltipFilter!.Copy(new Rectangle(0, 0, _currentScreenTooltip!.Width / 7, _currentScreenTooltip.Height));
            using Image<Bgr, byte>? currentScreenTooltip = IsDebugInfoEnabled ? currentScreenTooltipFilter.Convert<Bgr, byte>() : null;

            ConcurrentBag<ItemAffixLocationDescriptor> itemAffixLocationBag = new ConcurrentBag<ItemAffixLocationDescriptor>();
            Parallel.ForEach(_imageListItemAffixLocations.Keys, itemAffixLocation =>
            {
                var itemAffixLocations = FindItemAffixLocation(currentScreenTooltipFilter, itemAffixLocation);
                itemAffixLocations.ForEach(itemAffixLocationBag.Add);
            });

            // Sort results by Y-Pos
            var itemAffixLocations = itemAffixLocationBag.ToList();
            itemAffixLocations.Sort((x, y) =>
            {
                return x.Location.Top < y.Location.Top ? -1 : x.Location.Top > y.Location.Top ? 1 : 0;
            });

            foreach (var itemAffixLocation in itemAffixLocations)
            {
                _currentTooltip.ItemAffixLocations.Add(itemAffixLocation);

                if (IsDebugInfoEnabled)
                {
                    CvInvoke.Rectangle(currentScreenTooltip, itemAffixLocation.Location, new MCvScalar(0, 0, 255), 2);
                }
            }

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAffixLocationsReadyMessage(new ScreenProcessItemAffixLocationsReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["AffixLocations"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return _currentTooltip.ItemAffixLocations.Any();
        }

        private List<ItemAffixLocationDescriptor> FindItemAffixLocation(Image<Gray, byte> currentTooltipSource, string currentItemAffixLocation)
        {
            //_logger.LogDebug(string.Empty);
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            List<ItemAffixLocationDescriptor> itemAffixLocations = new List<ItemAffixLocationDescriptor>();
            Image<Gray, byte>? currentTooltip = null;
            Image<Gray, byte>? currentItemAffixLocationImage = null;
            int counter = 0;
            double similarity = 0.0;
            Point location = Point.Empty;

            try
            {
                lock (_lockCloneImage)
                {
                    currentTooltip = currentTooltipSource.Clone();
                    currentItemAffixLocationImage = _imageListItemAffixLocations[currentItemAffixLocation].Clone();
                }

                do
                {
                    counter++;

                    (similarity, location) = FindMatchTemplate(currentTooltip, currentItemAffixLocationImage);

                    //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ({currentItemAffixLocation}) Similarity: {String.Format("{0:0.0000000000}", similarity)}");

                    if (similarity < _settingsManager.Settings.ThresholdSimilarityAffixLocation)
                    {
                        itemAffixLocations.Add(new ItemAffixLocationDescriptor
                        {
                            Similarity = similarity,
                            Location = new Rectangle(location, currentItemAffixLocationImage.Size),
                            Name = currentItemAffixLocation
                        });
                    }

                    // Mark location so that it's only detected once.
                    var rectangle = new Rectangle(location, currentItemAffixLocationImage.Size);
                    CvInvoke.Rectangle(currentTooltip, rectangle, new MCvScalar(255, 255, 255), -1);

                } while (similarity < _settingsManager.Settings.ThresholdSimilarityAffixLocation && counter < 20);

                if (counter >= 20)
                {
                    WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                    {
                        Message = $"Too many affix locations found in tooltip. Aborted! Check images in debug view."
                    }));
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }

            finally
            {
                currentTooltip?.Dispose();
                currentItemAffixLocationImage?.Dispose();
            }

            return itemAffixLocations;
        }

        private void RemoveInvalidAffixLocations()
        {
            if (_currentTooltip.ItemAspectLocation.IsEmpty) return;
            
            _currentTooltip.ItemAffixLocations.RemoveAll(loc => loc.Location.Y >= _currentTooltip.ItemAspectLocation.Y);

            if (_currentTooltip.ItemSocketLocations.Count == 0) return;

            // An offset for the socket location is used because the ROI to look for sockets does not start at the top of the tooltip but after the aspect location.
            int offsetY = _currentTooltip.ItemAspectLocation.IsEmpty ? 0 : _currentTooltip.ItemAspectLocation.Y;
            _currentTooltip.ItemAffixLocations.RemoveAll(loc => loc.Location.Y >= _currentTooltip.ItemSocketLocations[0].Y + offsetY);
        }

        private void RemoveInvalidSocketLocations()
        {
            // An offset for the socket location is used because the ROI to look for sockets does not start at the top of the tooltip but after the aspect location.
            // When no aspect is found last affix location is used.
            int offsetY = _currentTooltip.ItemAspectLocation.IsEmpty ? 0 : _currentTooltip.ItemAspectLocation.Y;            

            if (_currentTooltip.ItemAffixLocations.Count == 0) return;

            int itemAffixLocationY = _currentTooltip.ItemAffixLocations[^1].Location.Y;
            offsetY = offsetY == 0 ? itemAffixLocationY : 0;

            _currentTooltip.ItemSocketLocations.RemoveAll(loc => loc.Y + offsetY <= _currentTooltip.ItemAffixLocations[0].Location.Y);
        }

        private void FindItemAffixAreas()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            // The width of the image to detect the affix-location is used to set the offset for the x-axis.
            int offsetAffixMarker = 0;
            if (_imageListItemAffixLocations.Keys.Any())
            {
                var affixMarkerImageName = _imageListItemAffixLocations.Keys.ToList()[0];
                offsetAffixMarker = (int)(_imageListItemAffixLocations[affixMarkerImageName].Width * 1.2);
            }

            List<Rectangle> areaSplitPoints = new List<Rectangle>();
            // Affix locations
            areaSplitPoints.AddRange(_currentTooltip.ItemAffixLocations.Select(loc => loc.Location));
            // Aspect location
            if (!_currentTooltip.ItemAspectLocation.IsEmpty) areaSplitPoints.Add(_currentTooltip.ItemAspectLocation);
            // Socket location
            if (_currentTooltip.ItemSocketLocations.Count > 0)
            {
                // An offset for the socket location is used because the ROI to look for sockets does not start at the top of the tooltip but after the aspect location.
                // When no aspect is found last affix location is used.
                int offsetY = _currentTooltip.ItemAspectLocation.IsEmpty ? 0 : _currentTooltip.ItemAspectLocation.Y;
                int itemAffixLocationY = _currentTooltip.ItemAffixLocations[^1].Location.Y;
                offsetY = offsetY == 0 ? itemAffixLocationY : 0;
                int socketOffsetY = 2; // A small offset is used to make sure the socket area does not overlap with the affix area when they are close to each other.
                offsetY += socketOffsetY;

                areaSplitPoints.Add(new Rectangle(
                    _currentTooltip.ItemSocketLocations[0].X,
                    _currentTooltip.ItemSocketLocations[0].Y + offsetY + socketOffsetY,
                    _currentTooltip.ItemSocketLocations[0].Width,
                    _currentTooltip.ItemSocketLocations[0].Height - socketOffsetY));
            }
            // Splitter locations
            areaSplitPoints.AddRange(_currentTooltip.ItemSplitterLocations.Select(s => s.Location));

            // Sort all point on their y-coordinates.
            areaSplitPoints.Sort((x, y) =>
            {
                return x.Top < y.Top ? -1 : x.Top > y.Top ? 1 : 0;
            });

            // Create affix areas
            foreach (var affixLocation in _currentTooltip.ItemAffixLocations)
            {
                var splitterLocation = areaSplitPoints.FirstOrDefault(loc => loc.Y > affixLocation.Location.Y);

                int yCoordsNextPoint = (splitterLocation.IsEmpty) ? _currentTooltip.Location.Height : splitterLocation.Y - _settingsManager.Settings.AffixAreaHeightOffsetBottom;

                _currentTooltip.ItemAffixAreas.Add(new ItemAffixAreaDescriptor
                {
                    Location = new Rectangle(
                        affixLocation.Location.X + offsetAffixMarker,
                        affixLocation.Location.Y - _settingsManager.Settings.AffixAreaHeightOffsetTop,
                        _currentTooltip.Location.Width - affixLocation.Location.X - offsetAffixMarker - _settingsManager.Settings.AffixAspectAreaWidthOffset,
                        yCoordsNextPoint - (affixLocation.Location.Y - _settingsManager.Settings.AffixAreaHeightOffsetTop)),
                    AffixType = affixLocation.Name.StartsWith("dot-affixes_normal") || affixLocation.Name.StartsWith("dot-affixes_reroll") ? Constants.AffixTypeConstants.Normal :
                    affixLocation.Name.StartsWith("dot-affixes_greater") ? Constants.AffixTypeConstants.Greater :
                    affixLocation.Name.StartsWith("dot-affixes_temper") ? Constants.AffixTypeConstants.Tempered :
                    affixLocation.Name.StartsWith("dot-affixes_rune") ? Constants.AffixTypeConstants.Rune : Constants.AffixTypeConstants.Normal
                });
            }

            if (IsDebugInfoEnabled)
            {
                using var currentScreenTooltip = _currentScreenTooltipFilter!.Convert<Bgr, byte>();
                foreach (var area in _currentTooltip.ItemAffixAreas)
                {
                    CvInvoke.Rectangle(currentScreenTooltip, area.Location, new MCvScalar(0, 0, 255), 2);
                }

                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAffixAreasReadyMessage(new ScreenProcessItemAffixAreasReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["AffixAreas"] = (int)elapsedMs;
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");
        }

        /// <summary>
        /// Update affix areas with extra information.
        /// - Implicit affixes.
        /// </summary>
        private void UpdateItemAffixAreas()
        {
            // Note: Boots: Implicit affixes are no longer seperated and are now listed under the normal affixes. (Season 13)
            //       Shield: Still has implicit affixes but item type is the same for all offhands. (Season 13)

            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            // Check if there are any areas with implicit affixes.
            // - Types with implicit affixes:
            //   - All rarities: Shield
            //   - Legendaries: Boots
            //   - Mythics: All
            // - Implicit area is between a top splitter and the first normal splitter.
            if (_currentTooltip.ItemType.Equals(ItemTypeConstants.Boots) && _currentTooltip.ItemRarity.Equals(ItemRarityConstants.Legendary))
            {
                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ItemType: {_currentTooltip.ItemType}");
                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: HasTooltipTopSplitter: {_currentTooltip.HasTooltipTopSplitter}");

                // Skip if top splitter icon is missing
                if (!_currentTooltip.HasTooltipTopSplitter) return;

                // List splitter variants
                var splittersTop = _currentTooltip.ItemSplitterLocations.FindAll(s => s.Name.Contains("dot-splitter_top"));
                var splitters = _currentTooltip.ItemSplitterLocations.FindAll(s => !s.Name.Contains("dot-splitter_top"));

                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Count splittersTop: {splittersTop.Count}");
                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Count splitters: {splitters.Count}");

                // Skip if splitters are missing
                if (splittersTop.Count == 0) return;
                if (splitters.Count == 0) return;

                int implicitBeginY = splittersTop[0].Location.Y;
                int implicitEndY = splitters[0].Location.Y;

                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: implicitBeginY: {implicitBeginY}");
                //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: implicitEndY: {implicitEndY}");

                // Validate implicit area
                // - No greater affixes
                // - No tempered affixes
                foreach (var itemAffixArea in _currentTooltip.ItemAffixAreas)
                {
                    if (implicitBeginY <= itemAffixArea.Location.Y && itemAffixArea.Location.Y <= implicitEndY)
                    {
                        if (itemAffixArea.AffixType.Equals(AffixTypeConstants.Greater) ||
                            itemAffixArea.AffixType.Equals(AffixTypeConstants.Tempered))
                        {
                            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Invalid implicit area. Type {itemAffixArea.AffixType} found.");

                            // Skip implicit affixes for this item. Implicit area is invalid.
                            // Probably caused because one of the splitter icons was not detected.
                            return;
                        }
                    }
                }

                // Validate implicit area
                // - No aspects
                if (!_currentTooltip.ItemAspectLocation.IsEmpty)
                {
                    if (implicitBeginY <= _currentTooltip.ItemAspectLocation.Location.Y && _currentTooltip.ItemAspectLocation.Location.Y <= implicitEndY)
                    {
                        //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Invalid implicit area. Contains aspect.");

                        // Skip implicit affixes for this item. Implicit area is invalid.
                        // Probably caused because one of the splitter icons was not detected.
                        return;
                    }
                }

                // Set implicit affix
                foreach (var itemAffixArea in _currentTooltip.ItemAffixAreas)
                {
                    if (implicitBeginY <= itemAffixArea.Location.Y && itemAffixArea.Location.Y <= implicitEndY)
                    {
                        //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Implicit affix found.");

                        itemAffixArea.AffixType = AffixTypeConstants.Implicit;
                    }
                }
            }

            //_logger.LogDebug($"~{MethodBase.GetCurrentMethod()?.Name}");
        }

        private void FindChineseAffixesByText(IReadOnlyList<Rectangle> templateMarkers)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var tooltip = _currentTooltip;
            var preset = _affixManager.AffixPresets.FirstOrDefault(preset => preset.Name == _settingsManager.Settings.SelectedAffixPreset);
            using var gray = _currentScreenTooltip!.Convert<Gray, byte>();
            int left = gray.Width / 10;
            int right = gray.Width * 94 / 100;
            int top = gray.Height / 6;
            int bottom = gray.Height * 9 / 10;
            var bodyRect = Rectangle.FromLTRB(left, top, right, bottom);
            var source = gray.Data;
            using var body = gray.GetSubRect(bodyRect);
            using var binary = new Image<Gray, byte>(body.Size);
            CvInvoke.Threshold(body, binary, 0, 255, ThresholdType.BinaryInv | ThresholdType.Otsu);
            var pixels = binary.Data;
            int minimumInk = Math.Max(3, body.Width / 80);
            int minimumLineHeight = Math.Max(6, gray.Width / 70);
            int maximumLineHeight = Math.Max(20, gray.Width / 9);
            int start = -1;
            int lastInk = -1;
            int candidates = 0;
            int recognized = 0;
            int wideMarkerRows = 0;
            bool useRapidOcr = OcrHandler.UseRapidOcr(_settingsManager.Settings.OcrEngineType);

            var projectedBands = new List<(int Top, int Height, bool HasMarker, bool HasWideIcon, Rectangle Crop)>();
            for (int y = 0; y <= body.Height && projectedBands.Count < 32; y++)
            {
                int ink = 0;
                if (y < body.Height)
                {
                    for (int x = 0; x < body.Width; x++)
                        if (pixels[y, x, 0] == 0)
                            ink++;
                }

                if (ink >= minimumInk && ink < body.Width * 3 / 4)
                {
                    if (start < 0)
                        start = y;
                    lastInk = y;
                    continue;
                }

                if (start < 0 || (y < body.Height && y - lastInk <= 3))
                    continue;

                int height = lastInk - start + 1;
                int lineTop = top + start;
                start = -1;
                if (height < minimumLineHeight || height > maximumLineHeight)
                    continue;

                int markerTolerance = Math.Max(3, height / 4);
                if (templateMarkers.Any(marker =>
                    marker.Top + marker.Height / 2 >= lineTop - markerTolerance &&
                    marker.Top + marker.Height / 2 <= lineTop + height + markerTolerance))
                    continue;

                int markerInk = 0;
                for (int row = lineTop; row < lineTop + height; row++)
                for (int x = gray.Width / 24; x < left; x++)
                    if (source[row, x, 0] >= 105)
                        markerInk++;

                bool hasMarker = markerInk >= Math.Max(4, height / 2);
                bool hasWideIcon = hasMarker && HasWideTooltipGutterIcon(source, lineTop, height);
                int pad = Math.Max(useRapidOcr ? 5 : 3, height / 5);
                var crop = Rectangle.FromLTRB(0, Math.Max(0, lineTop - top - pad),
                    body.Width, Math.Min(body.Height, lineTop - top + height + pad));
                projectedBands.Add((lineTop, height, hasMarker, hasWideIcon, crop));
            }

            if (useRapidOcr && _ocrHandler is OcrHandler rapidHandler)
            {
                // Stitch surviving candidate rows (plus immediate non-gutter continuation rows for wrapped affixes)
                // into one compact color image so RapidOCRLite runs a single batched DET+REC pass (zero gem/aspect overhead).
                var stitchBands = new List<(int OrigTop, int OrigHeight, bool HasMarker, Rectangle Crop, int StitchedY)>();
                int gap = 12;
                int totalHeight = gap;
                for (int i = 0; i < projectedBands.Count; i++)
                {
                    var band = projectedBands[i];
                    if (!band.HasMarker)
                        continue;

                    if (band.HasWideIcon)
                    {
                        wideMarkerRows++;
                        continue;
                    }

                    candidates++;
                    stitchBands.Add((band.Top, band.Height, true, band.Crop, totalHeight));
                    totalHeight += band.Crop.Height + gap;

                    if (i + 1 < projectedBands.Count)
                    {
                        var next = projectedBands[i + 1];
                        if (!next.HasMarker && next.Top - (band.Top + band.Height) <= Math.Max(12, band.Height))
                        {
                            stitchBands.Add((next.Top, next.Height, false, next.Crop, totalHeight));
                            totalHeight += next.Crop.Height + gap;
                        }
                    }
                }

                if (stitchBands.Count > 0)
                {
                    using var colorBody = _currentScreenTooltip.GetSubRect(bodyRect);
                    using var stitched = new Bitmap(bodyRect.Width, totalHeight, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(stitched))
                    {
                        g.Clear(System.Drawing.Color.FromArgb(16, 15, 14));
                        foreach (var sb in stitchBands)
                        {
                            using var sub = colorBody.GetSubRect(sb.Crop);
                            using var rowBmp = sub.ToBitmap();
                            g.DrawImageUnscaled(rowBmp, 0, sb.StitchedY);
                        }
                    }

                    var detectedLines = rapidHandler.RecognizeLines(stitched);
                    // Map each detected line back to the stitchBand it overlaps vertically
                    var bandTexts = new string[stitchBands.Count];
                    foreach (var box in detectedLines)
                    {
                        int boxCenterY = box.Bounds.Y + box.Bounds.Height / 2;
                        for (int b = 0; b < stitchBands.Count; b++)
                        {
                            var sb = stitchBands[b];
                            if (boxCenterY >= sb.StitchedY && boxCenterY <= sb.StitchedY + sb.Crop.Height)
                            {
                                bandTexts[b] = string.IsNullOrEmpty(bandTexts[b])
                                    ? box.Text
                                    : OcrTextNormalizer.NormalizeRawLine(bandTexts[b] + " " + box.Text);
                                break;
                            }
                        }
                    }

                    for (int b = 0; b < stitchBands.Count; b++)
                    {
                        var sb = stitchBands[b];
                        if (!sb.HasMarker)
                            continue;

                        string lineText = OcrTextNormalizer.NormalizeRawLine(bandTexts[b] ?? string.Empty);
                        var ocr = ParseNumericAffix(lineText);
                        int height = sb.OrigHeight;

                        if (b + 1 < stitchBands.Count && !stitchBands[b + 1].HasMarker)
                        {
                            string nextText = OcrTextNormalizer.NormalizeRawLine(bandTexts[b + 1] ?? string.Empty);
                            if (!string.IsNullOrWhiteSpace(nextText))
                            {
                                var combinedOcr = ParseNumericAffix(OcrTextNormalizer.NormalizeRawLine(lineText + nextText));
                                if (combinedOcr != null && (ocr == null || combinedOcr.Similarity > ocr.Similarity))
                                {
                                    ocr = combinedOcr;
                                    height = (stitchBands[b + 1].OrigTop + stitchBands[b + 1].OrigHeight) - sb.OrigTop;
                                    b++;
                                }
                            }
                        }

                        if (ocr == null)
                            continue;

                        int index = tooltip.ItemAffixAreas.Count;
                        recognized++;
                        var bounds = new Rectangle(left, sb.OrigTop, bodyRect.Width, height);
                        tooltip.HasUnclassifiedAffixes = true;
                        tooltip.ItemAffixLocations.Add(new ItemAffixLocationDescriptor
                        {
                            Location = bounds, Name = "text-affix-unclassified"
                        });
                        tooltip.ItemAffixAreas.Add(new ItemAffixAreaDescriptor
                        {
                            Location = bounds, AffixValue = ocr.TextValue, OcrSimilarity = ocr.Similarity,
                            AffixThresholdValue = _affixManager.GetAffixMinimalValue(ocr.AffixId)
                        });
                        tooltip.OcrResultAffixes.Add(new OcrResultDescriptor { AreaIndex = index, OcrResult = ocr });

                        var affix = _affixManager.GetAffix(ocr.AffixId, AffixTypeConstants.Normal, tooltip.ItemType);
                        if (affix.IsGreater || affix.IsTempered || affix.IsImplicit)
                            affix = new ItemAffix { Id = ocr.AffixId, Type = tooltip.ItemType, Color = Colors.Red };
                        if (preset?.ItemAffixes.Contains(affix) == true)
                            tooltip.TrackedAffixIndices.Add(index);
                        tooltip.ItemAffixes.Add(Tuple.Create(index, affix));
                    }
                }

                tooltip.PerformanceResults["Affixes"] += (int)watch.ElapsedMilliseconds;
                _logger.LogDebug("Chinese tooltip RapidOCR stitched rows: {Candidates} candidates, {Recognized} added beside {Markers} template markers, {WideMarkerRows} wide icon rows skipped",
                    candidates, recognized, templateMarkers.Count, wideMarkerRows);
                return;
            }

            var rows = new List<(int Top, int Height, Rectangle Crop)>();
            foreach (var band in projectedBands)
            {
                if (!band.HasMarker)
                    continue;
                if (band.HasWideIcon)
                {
                    wideMarkerRows++;
                    continue;
                }
                candidates++;
                rows.Add((band.Top, band.Height, band.Crop));
            }

            // Recognize independent numeric rows concurrently using Tesseract engine pool.
            var results = new OcrResultAffix?[rows.Count];
            var options = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount >= 6 ? 4 : 2 };
            Parallel.For(0, rows.Count, options, i =>
            {
                var crop = rows[i].Crop;
                using var line = binary.GetSubRect(crop);
                using var bitmap = line.ToBitmap();
                results[i] = ReadNumericAffix(bitmap);
            });

            for (int i = 0; i < rows.Count; i++)
            {
                var (lineTop, height, _) = rows[i];
                var ocr = results[i];
                if (ocr == null)
                    continue;

                int index = tooltip.ItemAffixAreas.Count;
                recognized++;
                var bounds = new Rectangle(left, lineTop, body.Width, height);
                tooltip.HasUnclassifiedAffixes = true;
                tooltip.ItemAffixLocations.Add(new ItemAffixLocationDescriptor
                {
                    Location = bounds, Name = "text-affix-unclassified"
                });
                tooltip.ItemAffixAreas.Add(new ItemAffixAreaDescriptor
                {
                    Location = bounds, AffixValue = ocr.TextValue, OcrSimilarity = ocr.Similarity,
                    AffixThresholdValue = _affixManager.GetAffixMinimalValue(ocr.AffixId)
                });
                tooltip.OcrResultAffixes.Add(new OcrResultDescriptor { AreaIndex = index, OcrResult = ocr });

                var affix = _affixManager.GetAffix(ocr.AffixId, AffixTypeConstants.Normal, tooltip.ItemType);
                if (affix.IsGreater || affix.IsTempered || affix.IsImplicit)
                    affix = new ItemAffix { Id = ocr.AffixId, Type = tooltip.ItemType, Color = Colors.Red };
                if (preset?.ItemAffixes.Contains(affix) == true)
                    tooltip.TrackedAffixIndices.Add(index);
                tooltip.ItemAffixes.Add(Tuple.Create(index, affix));
            }

            tooltip.PerformanceResults["Affixes"] += (int)watch.ElapsedMilliseconds;
            _logger.LogDebug("Chinese tooltip text rows: {Candidates} candidates, {Recognized} added beside {Markers} template markers, {WideMarkerRows} wide icon rows skipped",
                candidates, recognized, templateMarkers.Count, wideMarkerRows);
        }

        internal static bool HasWideTooltipGutterIcon(byte[,,] grayscale, int lineTop, int lineHeight)
        {
            int width = grayscale.GetLength(1);
            int minimumSpan = Math.Max(9, width / 25);
            int minimumRows = Math.Max(3, lineHeight / 6);
            int broadRows = 0;

            // A gem has a broad icon in the left gutter. Affix markers, including stars,
            // are compact. Scan below the text baseline too because the icon can sit lower.
            int bottom = Math.Min(grayscale.GetLength(0), lineTop + lineHeight + lineHeight / 3);
            for (int y = lineTop; y < bottom; y++)
            {
                int first = -1;
                int last = -1;
                int ink = 0;
                for (int x = width / 40; x < width * 19 / 200; x++)
                {
                    if (grayscale[y, x, 0] < 105)
                        continue;
                    if (first < 0)
                        first = x;
                    last = x;
                    ink++;
                }

                if (last - first + 1 >= minimumSpan && ink >= minimumSpan / 2)
                {
                    if (++broadRows >= minimumRows)
                        return true;
                }
                else
                {
                    broadRows = 0;
                }
            }

            return false;
        }

        private OcrResultAffix? ReadNumericAffix(Bitmap bitmap)
        {
            string raw = OcrTextNormalizer.NormalizeRawLine(_ocrHandler.ConvertToText(bitmap));
            return ParseNumericAffix(raw);
        }

        private OcrResultAffix? ParseNumericAffix(string raw)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(raw, @"^(?:\+\s*[0-9]|[xX×]?\s*[0-9][0-9.,\s]*%)"))
                return null;

            var result = _ocrHandler.ConvertToAffix(raw);
            return result.Similarity >= 88 && !string.IsNullOrEmpty(result.AffixId) ? result : null;
        }

        private void UpdateItemAffixAreasWithOcrResults()
        {
            // Add current affix value
            for (int i = 0; i < _currentTooltip.ItemAffixAreas.Count; i++)
            {
                var ocrResult = _currentTooltip.OcrResultAffixes[i].OcrResult;
                _currentTooltip.ItemAffixAreas[i].AffixValue = ocrResult.TextValue;
                _currentTooltip.ItemAffixAreas[i].AffixThresholdValue = _affixManager.GetAffixMinimalValue(ocrResult.AffixId);
                _currentTooltip.ItemAffixAreas[i].OcrSimilarity = ocrResult.Similarity;
                _currentTooltip.ItemAffixAreas[i].IsLowConfidence = ocrResult.IsLowConfidence;
            }
        }

        /// <summary>
        /// Search the current item tooltip for affixes.
        /// </summary>
        /// <returns>True when item affixes are found.</returns>
        private bool FindItemAffixes()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            // Delete tempered affixes areas and locations when disabled
            if (!_settingsManager.Settings.IsTemperedAffixDetectionEnabled)
            {
                _currentTooltip.ItemAffixAreas.RemoveAll(a => a.AffixType.Equals(Constants.AffixTypeConstants.Tempered));
                _currentTooltip.ItemAffixLocations.RemoveAll(l => l.Name.Contains("_temper_"));
            }

            // Delete non-rune affix areas and locations for rune types.
            if (_currentTooltip.ItemType.Equals(ItemTypeConstants.Rune))
            {
                _currentTooltip.ItemAffixAreas.RemoveAll(a => !a.AffixType.Equals(Constants.AffixTypeConstants.Rune));
                _currentTooltip.ItemAffixLocations.RemoveAll(l => !l.Name.Contains("_rune_"));
            }

            // Create image for each area
            var areaImages = new List<Image<Gray, byte>>();
            ConcurrentBag<ItemAffixDescriptor> itemAffixBag = new ConcurrentBag<ItemAffixDescriptor>();
            try
            {
                foreach (var area in _currentTooltip.ItemAffixAreas)
                    areaImages.Add(_currentScreenTooltipFilter!.GetSubRect(area.Location));

                Parallel.For(0, areaImages.Count, index =>
                {
                    var itemAffixResult = FindItemAffix(areaImages[index], index, _currentTooltip.ItemType);
                    itemAffixBag.Add(itemAffixResult);
                });
            }
            finally
            {
                foreach (var areaImage in areaImages)
                    areaImage.Dispose();
            }

            foreach (var itemAffix in itemAffixBag)
            {
                // Ignore "Revives allowed" and "Monster level" for sigils.
                if (_currentTooltip.ItemType.Contains(ItemTypeConstants.Sigil, StringComparison.OrdinalIgnoreCase) &&
                    (itemAffix.ItemAffix.Id.Equals("ItemDungeonAffixResses", StringComparison.OrdinalIgnoreCase) || itemAffix.ItemAffix.Id.Equals("MonsterLevel", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                _currentTooltip.ItemAffixes.Add(new Tuple<int, ItemAffix>(itemAffix.AreaIndex, itemAffix.ItemAffix));
            }

            var activePreset = _affixManager.AffixPresets.FirstOrDefault(
                preset => preset.Name.Equals(_settingsManager.Settings.SelectedAffixPreset));
            if (activePreset != null)
            {
                foreach (var (index, item) in _currentTooltip.ItemAffixes)
                {
                    if (activePreset.ItemAffixes.Contains(item) || activePreset.ItemSigils.Contains(item) ||
                        activePreset.ItemRunes.Contains(item))
                        _currentTooltip.TrackedAffixIndices.Add(index);
                }
            }

            // OCR results
            _currentTooltip.OcrResultAffixes.Sort((x, y) =>
            {
                return x.AreaIndex < y.AreaIndex ? -1 : x.AreaIndex > y.AreaIndex ? 1 : 0;
            });

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAffixesOcrReadyMessage(new ScreenProcessItemAffixesOcrReadyMessageParams
                {
                    OcrResults = _currentTooltip.OcrResultAffixes
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["Affixes"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return _currentTooltip.ItemAffixes.Any();
        }

        private ItemAffixDescriptor FindItemAffix(Image<Gray, byte> areaImageSource, int index, string itemType)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            ItemAffixDescriptor itemAffixResult = new ItemAffixDescriptor();
            OcrResultDescriptor ocrResultDescriptor = new OcrResultDescriptor();
            itemAffixResult.AreaIndex = index;
            ocrResultDescriptor.AreaIndex = index;

            using var bitmap = areaImageSource.ToBitmap();
            string rawText = _ocrHandler.ConvertToText(bitmap);

            OcrResultAffix ocrResult = 
                itemType.Equals(ItemTypeConstants.Sigil) ? _ocrHandler.ConvertToSigil(rawText) :
                itemType.Equals(ItemTypeConstants.Rune) ? _ocrHandler.ConvertToRune(rawText) :
                _settingsManager.Settings.IsSocketDetectionEnabled ? _ocrHandler.ConvertToAffix(rawText) :
                _ocrHandler.ConvertToAffixMultiline(rawText);
            ocrResultDescriptor.OcrResult = ocrResult;

            ItemAffix itemAffix = 
                itemType.Equals(ItemTypeConstants.Sigil) ? _affixManager.GetSigil(ocrResult.AffixId, _currentTooltip.ItemType) :
                itemType.Equals(ItemTypeConstants.Rune) ? _affixManager.GetRune(ocrResult.AffixId, _currentTooltip.ItemType) :
                _affixManager.GetAffix(ocrResult.AffixId, _currentTooltip.ItemAffixAreas[index].AffixType, _currentTooltip.ItemType);
            itemAffixResult.ItemAffix = itemAffix;

            // Add OCR debug info
            lock (_lockOcrDebugInfo)
            {
                _currentTooltip.OcrResultAffixes.Add(ocrResultDescriptor);
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Area: {index} Elapsed time: {elapsedMs}");

            return itemAffixResult;
        }

        /// <summary>
        /// Search the current item tooltip for the aspect location.
        /// </summary>
        /// <returns>True when item aspect is found.</returns>
        private bool FindItemAspectLocations()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            using var currentScreenTooltipFilter = _currentScreenTooltipFilter!.Copy(new Rectangle(0, 0, _currentScreenTooltip!.Width / 7, _currentScreenTooltip.Height));
            using Image<Bgr, byte>? currentScreenTooltip = IsDebugInfoEnabled ? currentScreenTooltipFilter.Convert<Bgr, byte>() : null;

            ConcurrentBag<ItemAspectLocationDescriptor> itemAspectLocationBag = new ConcurrentBag<ItemAspectLocationDescriptor>();
            Parallel.ForEach(_imageListItemAspectLocations.Keys, itemAspectLocation =>
            {
                var aspectLocations = FindItemAspectLocation(currentScreenTooltipFilter, itemAspectLocation);
                aspectLocations.ForEach(itemAspectLocationBag.Add);
            });

            // Sort results by y-axis position.
            var itemAspectLocations = itemAspectLocationBag.ToList();
            itemAspectLocations.RemoveAll(a => a.Location.IsEmpty);
            itemAspectLocations.Sort((x, y) =>
            {
                return x.Location.Y < y.Location.Y ? -1 : x.Location.Y > y.Location.Y ? 1 : 0;
            });

            foreach (var itemAspectLocation in itemAspectLocations)
            {
                if (itemAspectLocation.Location.IsEmpty) continue;

                _currentTooltip.ItemAspectLocation = itemAspectLocation.Location;
                _currentTooltip.IsUniqueItem = itemAspectLocation.Name.Contains("_unique", StringComparison.OrdinalIgnoreCase) ||
                    itemAspectLocation.Name.Contains("_mythic", StringComparison.OrdinalIgnoreCase);

                if (IsDebugInfoEnabled)
                {
                    CvInvoke.Rectangle(currentScreenTooltip, itemAspectLocation.Location, new MCvScalar(0, 0, 255), 2);
                }

                // Skip foreach after the first valid aspect location is found.
                break;
            }

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAspectLocationReadyMessage(new ScreenProcessItemAspectLocationReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["AspectLocations"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return !_currentTooltip.ItemAspectLocation.IsEmpty;
        }

        private List<ItemAspectLocationDescriptor> FindItemAspectLocation(Image<Gray, byte> currentTooltipSource, string currentItemAspectLocation)
        {
            //_logger.LogDebug(string.Empty);
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            List<ItemAspectLocationDescriptor> itemAspectLocations = new List<ItemAspectLocationDescriptor>();
            Image<Gray, byte>? currentTooltip = null;
            Image<Gray, byte>? currentItemAspectLocationImage = null;
            int counter = 0;
            Point location = Point.Empty;
            double similarity = 0.0;

            try
            {
                lock (_lockCloneImage)
                {
                    currentTooltip = currentTooltipSource.Clone();
                    currentItemAspectLocationImage = _imageListItemAspectLocations[currentItemAspectLocation].Clone();
                }

                do
                {
                    counter++;

                    (similarity, location) = FindMatchTemplate(currentTooltip, currentItemAspectLocationImage);

                    //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ({currentItemAspectLocation}) Similarity: {String.Format("{0:0.0000000000}", similarity)}");

                    if (similarity < _settingsManager.Settings.ThresholdSimilarityAspectLocation)
                    {
                        itemAspectLocations.Add(new ItemAspectLocationDescriptor
                        {
                            Similarity = similarity,
                            Location = new Rectangle(location, currentItemAspectLocationImage.Size),
                            Name = currentItemAspectLocation
                        });
                    }

                    // Mark location so that it's only detected once.
                    var rectangle = new Rectangle(location, currentItemAspectLocationImage.Size);
                    CvInvoke.Rectangle(currentTooltip, rectangle, new MCvScalar(255, 255, 255), -1);

                } while (similarity < _settingsManager.Settings.ThresholdSimilarityAspectLocation && counter < 20);

                if (counter >= 20)
                {
                    WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                    {
                        Message = $"Too many aspect locations found in tooltip. Aborted! Check images in debug view."
                    }));
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }

            finally
            {
                currentTooltip?.Dispose();
                currentItemAspectLocationImage?.Dispose();
            }

            return itemAspectLocations;
        }

        private void FindItemAspectAreas()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            // The width of the image to detect the aspect-location is used to set the offset for the x-axis.
            int offsetAffixMarker = 0;
            if (_imageListItemAspectLocations.Keys.Any())
            {
                var affixMarkerImageName = _imageListItemAspectLocations.Keys.ToList()[0];
                offsetAffixMarker = (int)(_imageListItemAspectLocations[affixMarkerImageName].Width * 1.2);
            }

            List<Rectangle> areaSplitPoints = new List<Rectangle>();
            // Affix locations
            areaSplitPoints.AddRange(_currentTooltip.ItemAffixLocations.Select(loc => loc.Location));
            // Aspect location
            if (!_currentTooltip.ItemAspectLocation.IsEmpty) areaSplitPoints.Add(_currentTooltip.ItemAspectLocation);
            // Socket location
            if (_currentTooltip.ItemSocketLocations.Count > 0)
            {
                // An offset for the socket location is used because the ROI to look for sockets does not start at the top of the tooltip but after the aspect location.
                int offsetY = _currentTooltip.ItemAspectLocation.IsEmpty ? 0 : _currentTooltip.ItemAspectLocation.Y;
                if (_currentTooltip.ItemAspectLocation.IsEmpty && _currentTooltip.ItemAffixLocations.Any())
                {
                    offsetY = _currentTooltip.ItemAffixLocations.Last().Location.Y;
                }

                areaSplitPoints.Add(new Rectangle(
                    _currentTooltip.ItemSocketLocations[0].X,
                    _currentTooltip.ItemSocketLocations[0].Y + offsetY,
                    _currentTooltip.ItemSocketLocations[0].Width,
                    _currentTooltip.ItemSocketLocations[0].Height));
            }
            // Splitter locations
            areaSplitPoints.AddRange(_currentTooltip.ItemSplitterLocations.Select(s => s.Location));

            // Sort all point on their y-coordinates.
            areaSplitPoints.Sort((x, y) =>
            {
                return x.Top < y.Top ? -1 : x.Top > y.Top ? 1 : 0;
            });

            // Create aspect area
            var splitterLocation = areaSplitPoints.FirstOrDefault(loc => loc.Y > _currentTooltip.ItemAspectLocation.Y);
            int yCoordsNextPoint = (splitterLocation.IsEmpty) ? _currentTooltip.Location.Height : splitterLocation.Y - _settingsManager.Settings.AffixAreaHeightOffsetBottom;

            int x = _currentTooltip.ItemAspectLocation.X + offsetAffixMarker;
            int y = _currentTooltip.ItemAspectLocation.Y - _settingsManager.Settings.AspectAreaHeightOffsetTop;
            int width = _currentTooltip.Location.Width - _currentTooltip.ItemAspectLocation.X - offsetAffixMarker - _settingsManager.Settings.AffixAspectAreaWidthOffset;
            int height = yCoordsNextPoint - (_currentTooltip.ItemAspectLocation.Y - _settingsManager.Settings.AspectAreaHeightOffsetTop);
            height = int.Min(_settingsManager.Settings.AspectAreaMaxHeight, height);

            _currentTooltip.ItemAspectArea = new Rectangle(x, y, width, height);

            if (IsDebugInfoEnabled)
            {
                using var currentScreenTooltip = _currentScreenTooltipFilter!.Convert<Bgr, byte>();
                CvInvoke.Rectangle(currentScreenTooltip, _currentTooltip.ItemAspectArea, new MCvScalar(0, 0, 255), 2);

                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAspectAreaReadyMessage(new ScreenProcessItemAspectAreaReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["AspectAreas"] = (int)elapsedMs;
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");
        }
        
        /// <summary>
        /// Search the current item tooltip for the aspect.
        /// </summary>
        /// <returns>True when item aspect is found.</returns>
        private bool FindItemAspects()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            //var area = _currentScreenTooltipFilter!.Copy(_currentTooltip.ItemAspectArea);
            using var area = _currentScreenTooltipFilter!.GetSubRect(_currentTooltip.ItemAspectArea);

            var itemAspectResult = FindItemAspect(area, _currentTooltip.ItemType);
            _currentTooltip.ItemAspect = itemAspectResult.ItemAspect;

            // OCR results
            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAspectOcrReadyMessage(new ScreenProcessItemAspectOcrReadyMessageParams
                {
                    OcrResult = _currentTooltip.OcrResultAspect
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["Aspects"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return !string.IsNullOrEmpty(_currentTooltip.ItemAspect.Id);
        }

        private ItemAspectDescriptor FindItemAspect(Image<Gray, byte> areaImageSource, string itemType)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            ItemAspectDescriptor itemAspectResult = new ItemAspectDescriptor();
            using var bitmap = areaImageSource.ToBitmap();
            string rawText = _ocrHandler.ConvertToText(bitmap);
            OcrResultAffix ocrResult = _ocrHandler.ConvertToAspect(rawText);
            itemAspectResult.ItemAspect = _affixManager.GetAspect(ocrResult.AffixId, itemType);

            _currentTooltip.OcrResultAspect = ocrResult;

            return itemAspectResult;
        }

        /// <summary>
        /// Search the current item tooltip for the unique aspect.
        /// </summary>
        /// <returns>True when item aspect is found.</returns>
        private bool FindItemUniqueAspects()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            //var area = _currentScreenTooltipFilter!.Copy(_currentTooltip.ItemAspectArea);
            using var area = _currentScreenTooltipFilter!.GetSubRect(_currentTooltip.ItemAspectArea);

            var itemAspectResult = FindItemUniqueAspect(area, _currentTooltip.ItemType);
            _currentTooltip.ItemAspect = itemAspectResult.ItemAspect;

            // OCR results
            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemAspectOcrReadyMessage(new ScreenProcessItemAspectOcrReadyMessageParams
                {
                    OcrResult = _currentTooltip.OcrResultAspect
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["Aspects"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return !string.IsNullOrEmpty(_currentTooltip.ItemAspect.Id);
        }

        private ItemAspectDescriptor FindItemUniqueAspect(Image<Gray, byte> areaImageSource, string itemType)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            ItemAspectDescriptor itemUniqueAspectResult = new ItemAspectDescriptor();
            using var bitmap = areaImageSource.ToBitmap();
            string rawText = _ocrHandler.ConvertToText(bitmap);
            OcrResultAffix ocrResult = _ocrHandler.ConvertToUnique(rawText);
            itemUniqueAspectResult.ItemAspect = _affixManager.GetUnique(ocrResult.AffixId, itemType);

            _currentTooltip.OcrResultAspect = ocrResult;

            return itemUniqueAspectResult;
        }

        /// <summary>
        /// Search the current item tooltip for the socket location.
        /// </summary>
        /// <returns>True when item aspect is found.</returns>
        private bool FindItemSocketLocations()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            // Reduce search area
            int offsetY = _currentTooltip.ItemAspectLocation.IsEmpty ? 0 : _currentTooltip.ItemAspectLocation.Y;
            if(_currentTooltip.ItemAspectLocation.IsEmpty && _currentTooltip.ItemAffixLocations.Any())
            {
                offsetY = _currentTooltip.ItemAffixLocations.Last().Location.Y;
            }

            using var currentScreenTooltipFilter = _currentScreenTooltipFilter!.Copy(new Rectangle(0, offsetY, _currentScreenTooltip!.Width / 5, _currentScreenTooltip.Height - offsetY));
            using Image<Bgr, byte>? currentScreenTooltip = IsDebugInfoEnabled ? currentScreenTooltipFilter.Convert<Bgr, byte>() : null;

            ConcurrentBag<ItemSocketLocationDescriptor> itemSocketLocationBag = new ConcurrentBag<ItemSocketLocationDescriptor>();
            Parallel.ForEach(_imageListItemSocketLocations.Keys.Where(image => !image.Contains("mask")), itemSocketLocation =>
            {
                var itemSocketLocations = FindItemSocketLocation(currentScreenTooltipFilter, itemSocketLocation);
                itemSocketLocations.ForEach(itemSocketLocationBag.Add);
            });

            // Sort results by Y-Pos
            var itemSocketLocations = itemSocketLocationBag.ToList();
            itemSocketLocations.Sort((x, y) =>
            {
                return x.Location.Top < y.Location.Top ? -1 : x.Location.Top > y.Location.Top ? 1 : 0;
            });

            foreach (var itemSocketLocation in itemSocketLocations)
            {
                _currentTooltip.ItemSocketLocations.Add(itemSocketLocation.Location);

                if (IsDebugInfoEnabled)
                {
                    CvInvoke.Rectangle(currentScreenTooltip, itemSocketLocation.Location, new MCvScalar(0, 0, 255), 2);
                }
            }

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemSocketLocationsReadyMessage(new ScreenProcessItemSocketLocationsReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["SocketLocations"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return _currentTooltip.ItemSocketLocations.Any();
        }

        private List<ItemSocketLocationDescriptor> FindItemSocketLocation(Image<Gray, byte> currentTooltipSource, string currentItemSocketLocation)
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            List<ItemSocketLocationDescriptor> itemSocketLocations = new List<ItemSocketLocationDescriptor>();
            Image<Gray, byte>? currentTooltip = null;
            Image<Gray, byte>? currentItemSocketLocationImage = null;
            Image<Gray, byte>? currentItemSocketLocationImageMasked = null;
            int counter = 0;
            double similarity = 0.0;
            Point location = Point.Empty;

            try
            {
                lock (_lockCloneImage)
                {
                    currentTooltip = currentTooltipSource.Clone();
                    currentItemSocketLocationImage = _imageListItemSocketLocations[currentItemSocketLocation].Clone();

                    var maskKey = $"{Path.GetFileNameWithoutExtension(currentItemSocketLocation)}_mask.png";
                    if (!_imageListItemSocketLocations.ContainsKey(maskKey))
                    {
                        return itemSocketLocations;
                    }

                    currentItemSocketLocationImageMasked = _imageListItemSocketLocations[maskKey].Clone();
                }

                do
                {
                    counter++;

                    (similarity, location) = FindMatchTemplateMasked(currentTooltip, currentItemSocketLocationImage, currentItemSocketLocationImageMasked);

                    //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ({currentItemSocketLocation}) Similarity: {String.Format("{0:0.0000000000}", similarity)}");

                    if (similarity < _settingsManager.Settings.ThresholdSimilaritySocketLocation)
                    {
                        itemSocketLocations.Add(new ItemSocketLocationDescriptor
                        {
                            Similarity = similarity,
                            Location = new Rectangle(location, currentItemSocketLocationImage.Size)
                        });
                    }

                    // Mark location so that it's only detected once.
                    var rectangle = new Rectangle(location, currentItemSocketLocationImage.Size);
                    CvInvoke.Rectangle(currentTooltip, rectangle, new MCvScalar(255, 255, 255), -1);

                } while (similarity < _settingsManager.Settings.ThresholdSimilaritySocketLocation && counter < 2);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }

            finally
            {
                currentTooltip?.Dispose();
                currentItemSocketLocationImage?.Dispose();
                currentItemSocketLocationImageMasked?.Dispose();
            }

            return itemSocketLocations;
        }

        /// <summary>
        /// Search the current item tooltip for the splitter locations.
        /// </summary>
        /// <returns>True when splitter is found.</returns>
        private bool FindItemSplitterLocations()
        {
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            var watch = System.Diagnostics.Stopwatch.StartNew();

            bool IsDebugInfoEnabled = _settingsManager.Settings.IsDebugInfoEnabled;

            int roiWidth = _currentScreenTooltip!.Width / 7;
            int roiStartX = (_currentScreenTooltip.Width / 2) - (roiWidth / 2);
            using var currentScreenTooltipFilter = _currentScreenTooltipFilter!.Copy(new Rectangle(roiStartX, 0, roiWidth, _currentScreenTooltip.Height));
            using Image<Bgr, byte>? currentScreenTooltip = IsDebugInfoEnabled ? currentScreenTooltipFilter.Convert<Bgr, byte>() : null;

            ConcurrentBag<ItemSplitterLocationDescriptor> itemSplitterLocationBag = new ConcurrentBag<ItemSplitterLocationDescriptor>();
            Parallel.ForEach(_imageListItemSplitterLocations.Keys, itemSplitterLocation =>
            {
                var itemSplitterLocations = FindItemSplitterLocation(currentScreenTooltipFilter, itemSplitterLocation);
                itemSplitterLocations.ForEach(itemSplitterLocationBag.Add);
            });

            // Sort results by Y-Pos
            var itemSplitterLocations = itemSplitterLocationBag.ToList();
            itemSplitterLocations.Sort((x, y) =>
            {
                return x.Location.Top < y.Location.Top ? -1 : x.Location.Top > y.Location.Top ? 1 : 0;
            });

            // Clean item splitter locations
            // This removes dot-splitter locations that matched at the same location as the first dot-splitter_top
            var splittersTop = itemSplitterLocations.FindAll(s => s.Name.Contains("dot-splitter_top"));
            if (splittersTop.Count > 0)
            {
                int splitterTopY = splittersTop[0].Location.Y;
                itemSplitterLocations.RemoveAll(s => !s.Name.Contains("dot-splitter_top") && s.Location.Y - 2 <= splitterTopY && splitterTopY <= s.Location.Y + 2);
            }

            foreach (var itemSplitterLocation in itemSplitterLocations)
            {
                _currentTooltip.ItemSplitterLocations.Add(itemSplitterLocation);
                if (itemSplitterLocation.Name.Contains("dot-splitter_top", StringComparison.OrdinalIgnoreCase))
                {
                    _currentTooltip.HasTooltipTopSplitter = true;
                }

                if (IsDebugInfoEnabled)
                {
                    CvInvoke.Rectangle(currentScreenTooltip, itemSplitterLocation.Location, new MCvScalar(0, 0, 255), 2);
                }
            }

            if (IsDebugInfoEnabled)
            {
                WeakReferenceMessenger.Default.Send(new ScreenProcessItemSplitterLocationsReadyMessage(new ScreenProcessItemSplitterLocationsReadyMessageParams
                {
                    ProcessedScreen = currentScreenTooltip.ToBitmap()
                }));
            }

            watch.Stop();
            var elapsedMs = watch.ElapsedMilliseconds;
            _currentTooltip.PerformanceResults["SplitterLocations"] = (int)elapsedMs;
            _logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: Elapsed time: {elapsedMs}");

            return _currentTooltip.ItemSplitterLocations.Any();
        }

        private List<ItemSplitterLocationDescriptor> FindItemSplitterLocation(Image<Gray, byte> currentTooltipSource, string currentItemSplitterLocation)
        {
            //_logger.LogDebug(string.Empty);
            //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}");

            List<ItemSplitterLocationDescriptor> itemSplitterLocations = new List<ItemSplitterLocationDescriptor>();
            Image<Gray, byte>? currentTooltip = null;
            Image<Gray, byte>? currentItemSplitterLocationImage = null;
            int counter = 0;
            double similarity = 0.0;
            Point location = Point.Empty;

            try
            {
                lock (_lockCloneImage)
                {
                    currentTooltip = currentTooltipSource.Clone();
                    currentItemSplitterLocationImage = _imageListItemSplitterLocations[currentItemSplitterLocation].Clone();
                }

                do
                {
                    counter++;

                    (similarity, location) = FindMatchTemplate(currentTooltip, currentItemSplitterLocationImage);

                    //_logger.LogDebug($"{MethodBase.GetCurrentMethod()?.Name}: ({currentItemSplitterLocation}) Similarity: {String.Format("{0:0.0000000000}", similarity)}");

                    if (similarity < _settingsManager.Settings.ThresholdSimilaritySplitterLocation)
                    {
                        itemSplitterLocations.Add(new ItemSplitterLocationDescriptor
                        {
                            Similarity = similarity,
                            Location = new Rectangle(location, currentItemSplitterLocationImage.Size),
                            Name = currentItemSplitterLocation
                        });
                    }

                    // Mark location so that it's only detected once.
                    var rectangle = new Rectangle(location, currentItemSplitterLocationImage.Size);
                    CvInvoke.Rectangle(currentTooltip, rectangle, new MCvScalar(255, 255, 255), -1);

                } while (similarity < _settingsManager.Settings.ThresholdSimilaritySplitterLocation && counter < 20);

                if (counter >= 20)
                {
                    WeakReferenceMessenger.Default.Send(new ErrorOccurredMessage(new ErrorOccurredMessageParams
                    {
                        Message = $"Too many splitter locations found in tooltip. Aborted! Check images in debug view."
                    }));
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, MethodBase.GetCurrentMethod()?.Name);
            }

            finally
            {
                currentTooltip?.Dispose();
                currentItemSplitterLocationImage?.Dispose();
            }

            return itemSplitterLocations;
        }

        private void SetMultiBuildMode()
        {
            foreach (MultiBuild multiBuild in _settingsManager.Settings.MultiBuildList)
            {
                _currentTooltip.ItemAffixesBuildList.Add(new List<Tuple<int, ItemAffix>>());
                _currentTooltip.ItemAspectBuildList.Add(new ItemAffix());
                SetMultiBuildMode(_currentTooltip.ItemAffixesBuildList[multiBuild.Index], _currentTooltip.ItemAspectBuildList[multiBuild.Index], multiBuild.Name, multiBuild.Color);
            }
        }

        private void SetMultiBuildMode(List<Tuple<int, ItemAffix>> buildAffixes, ItemAffix buildAspect, string buildName, System.Windows.Media.Color buildColor)
        {
            if (!string.IsNullOrWhiteSpace(buildName))
            {
                var preset = _affixManager.AffixPresets.FirstOrDefault(preset => preset.Name.Equals(buildName));
                if (preset == null) return;

                // Affixes
                System.Windows.Media.Color color = Colors.Red;
                foreach (var currentItemAffix in _currentTooltip.ItemAffixes)
                {
                    color = Colors.Red;
                    bool isAnyType = false;
                    bool isGreater = false;
                    bool isImplicit = false;
                    bool isTempered = false;
                    if (currentItemAffix.Item2.Type.Equals(ItemTypeConstants.Sigil))
                    {
                        var affix = preset.ItemSigils.FirstOrDefault(a => a.Id.Equals(currentItemAffix.Item2.Id) && a.Type.Equals(currentItemAffix.Item2.Type));
                        if (affix != null)
                        {
                            color = buildColor;
                        }
                    }
                    else if(currentItemAffix.Item2.Type.Equals(ItemTypeConstants.Rune))
                    {
                        var rune = preset.ItemRunes.FirstOrDefault(a => a.Id.Equals(currentItemAffix.Item2.Id));
                        if (rune != null)
                        {
                            color = buildColor;
                        }
                    }
                    else
                    {
                        bool isImplicitArea = _currentTooltip.ItemAffixAreas[currentItemAffix.Item1].AffixType.Equals(Constants.AffixTypeConstants.Implicit);
                        bool isTemperedArea = _currentTooltip.ItemAffixAreas[currentItemAffix.Item1].AffixType.Equals(Constants.AffixTypeConstants.Tempered);
                        var affix = preset.ItemAffixes.FirstOrDefault(a => a.Id.Equals(currentItemAffix.Item2.Id) && a.Type.Equals(_currentTooltip.ItemType) && a.IsImplicit == isImplicitArea && a.IsTempered == isTemperedArea);
                        if (affix == null)
                        {
                            // Check if the affix is set to accept any item type.
                            affix = preset.ItemAffixes.FirstOrDefault(a => a.Id.Equals(currentItemAffix.Item2.Id));
                            affix = affix?.IsAnyType ?? false ? affix : null;
                        }

                        if (affix != null)
                        {
                            color = buildColor;
                            isAnyType = affix.IsAnyType;
                            isGreater = affix.IsGreater;
                            isImplicit = affix.IsImplicit;
                            isTempered = affix.IsTempered;
                        }
                    }

                    buildAffixes.Add(new Tuple<int, ItemAffix>(currentItemAffix.Item1, new ItemAffix
                    {
                        Id = currentItemAffix.Item2.Id.Substring(0),
                        Type = _currentTooltip.ItemType,
                        Color = color,
                        IsAnyType = isAnyType,
                        IsGreater = isGreater,
                        IsImplicit = isImplicit,
                        IsTempered = isTempered,
                        TuningPrisms = currentItemAffix.Item2.TuningPrisms.ToList()
                    }));
                }

                // Aspect
                if (!string.IsNullOrWhiteSpace(_currentTooltip.ItemAspect.Id))
                {
                    color = Colors.Red;

                    if (_settingsManager.Settings.IsAspectDetectionEnabled && !_currentTooltip.IsUniqueItem)
                    {
                        var aspect = preset.ItemAspects.FirstOrDefault(a => a.Id.Equals(_currentTooltip.ItemAspect.Id) && a.Type.Equals(_currentTooltip.ItemAspect.Type));
                        if (aspect != null)
                        {
                            color = buildColor;
                        }
                    }
                    else if (_settingsManager.Settings.IsUniqueDetectionEnabled && _currentTooltip.IsUniqueItem)
                    {
                        var unique = preset.ItemUniques.FirstOrDefault(a => a.Id.Equals(_currentTooltip.ItemAspect.Id));
                        if (unique != null)
                        {
                            color = buildColor;
                        }
                    }

                    buildAspect.Id = _currentTooltip.ItemAspect.Id.Substring(0);
                    buildAspect.Type = _currentTooltip.ItemAspect.Type.Substring(0);
                    buildAspect.Color = color;
                }
            }
        }

        #endregion
    }
}
