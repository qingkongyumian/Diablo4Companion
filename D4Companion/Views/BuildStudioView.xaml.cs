using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Constants;
using D4Companion.Entities;
using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Services;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace D4Companion.Views
{
    public partial class BuildStudioView : UserControl
    {
        private enum ItemRarityTier { Empty, Legendary, Unique, Mythic }

        private sealed record RarityPalette(
            string TierLabel,
            Brush FrameBrush,
            Brush BorderBrush,
            Brush TitleBrush);

        private sealed record TargetSectionCard(
            string Title,
            string Badge,
            string Body,
            Brush AccentBrush,
            Brush TitleBrush)
        {
            public bool HasBadge => !string.IsNullOrWhiteSpace(Badge);
            public bool HasBody => !string.IsNullOrWhiteSpace(Body);
        }

        private sealed class SectionEditor(
            string hint,
            string current,
            string emptyTargetMessage,
            IReadOnlyList<TargetSectionCard> cards,
            string summaryBadge = "")
        {
            public string Hint => hint;
            public string Current { get; set; } = current;
            public string EmptyTargetMessage => emptyTargetMessage;
            public IReadOnlyList<TargetSectionCard> TargetCards => cards;
            public string SummaryBadge => summaryBadge;
            public bool HasSummaryBadge => !string.IsNullOrWhiteSpace(summaryBadge);
            public bool HasTargetCards => cards.Count > 0;
            public bool IsTargetEmpty => cards.Count == 0;
        }

        private sealed record TooltipAffixLine(
            string Text,
            bool IsGreater,
            bool IsTempered,
            int CritLevel,
            string CritBadge,
            Brush TextBrush)
        {
            public bool IsNormal => !IsGreater && !IsTempered;
            public bool HasCrit => CritLevel > 0;
            public Brush CritBorderBrush => CritLevel >= 3 ? Crit3Brush : (CritLevel == 2 ? Crit2Brush : Crit1Brush);
            public Brush CritTextBrush => CritBorderBrush;
            public Brush CritBgBrush => CritLevel >= 3 ? Crit3BgBrush : (CritLevel == 2 ? Crit2BgBrush : Crit1BgBrush);
        }

        private sealed record ChecklistSocketBadge(string IconUri, string Label, Brush LabelBrush);

        private sealed class StudioSlotRow(
            SlotDiagnosticReport report,
            D2CoreBuildVariantGearJson? d2Gear,
            int gridRow,
            int gridColumn,
            bool isRightColumn,
            string displayItemTitle,
            string compactStatusLine,
            Brush statusBrush,
            Brush rarityFrameBrush,
            Brush rarityBorderBrush,
            Brush rarityTitleBrush,
            Brush iconTintBrush,
            double iconOpacity,
            IReadOnlyList<Brush> socketDots,
            string tooltipSubtitle,
            IReadOnlyList<TooltipAffixLine> tooltipAffixes,
            string tooltipPowerText,
            string tooltipExtrasText,
            string tooltipLiveDiff) : INotifyPropertyChanged
        {
            private BitmapImage? _itemArtSource;
            public SlotDiagnosticReport Report => report;
            public D2CoreBuildVariantGearJson? D2Gear => d2Gear;
            public int GridRow => gridRow;
            public int GridColumn => gridColumn;
            public bool IsRightColumn => isRightColumn;
            public string DisplayItemTitle => displayItemTitle;
            public string CompactStatusLine => compactStatusLine;
            public string SlotDisplayName => report.SlotDisplayName;
            public bool IsLocked => report.EquippedItem?.IsLocked == true;
            public Brush StatusBrush => statusBrush;
            public Brush RarityFrameBrush => rarityFrameBrush;
            public Brush RarityBorderBrush => rarityBorderBrush;
            public Brush RarityTitleBrush => rarityTitleBrush;
            public Brush IconTintBrush => iconTintBrush;
            public double IconOpacity => iconOpacity;
            public string Icon => GetSlotIconUri(report.SlotKey);
            public IReadOnlyList<Brush> SocketDots => socketDots;
            public string TooltipSubtitle => tooltipSubtitle;
            public IReadOnlyList<TooltipAffixLine> TooltipAffixes => tooltipAffixes;
            public string TooltipPowerText => tooltipPowerText;
            public bool HasTooltipPower => !string.IsNullOrWhiteSpace(tooltipPowerText);
            public string TooltipExtrasText => tooltipExtrasText;
            public bool HasTooltipExtras => !string.IsNullOrWhiteSpace(tooltipExtrasText);
            public string TooltipLiveDiff => tooltipLiveDiff;

            public BitmapImage? ItemArtSource
            {
                get => _itemArtSource;
                set
                {
                    if (ReferenceEquals(_itemArtSource, value)) return;
                    _itemArtSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ItemArtSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoItemArt)));
                }
            }

            public bool HasNoItemArt => _itemArtSource == null;
            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed class CharmOrbitNode(
            double canvasLeft,
            double canvasTop,
            string fullName,
            string shortLabel,
            string qualityLabel,
            Brush qualityBrush,
            string modsText) : INotifyPropertyChanged
        {
            private BitmapImage? _iconSource;
            public double CanvasLeft => canvasLeft;
            public double CanvasTop => canvasTop;
            public string FullName => fullName;
            public string ShortLabel => shortLabel;
            public string QualityLabel => qualityLabel;
            public Brush QualityBrush => qualityBrush;
            public string ModsText => modsText;
            public bool HasMods => !string.IsNullOrWhiteSpace(modsText);
            public bool HasNoIcon => _iconSource == null;

            public BitmapImage? IconSource
            {
                get => _iconSource;
                set
                {
                    if (ReferenceEquals(_iconSource, value)) return;
                    _iconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed record CharmSetBonusRow(string SetName, string Summary);

        private sealed class RunePairItem(
            string conditionName,
            string conditionDesc,
            string effectName,
            string effectDesc) : INotifyPropertyChanged
        {
            private BitmapImage? _conditionIcon;
            private BitmapImage? _effectIcon;
            public string ConditionName => conditionName;
            public string ConditionDesc => conditionDesc;
            public string EffectName => effectName;
            public string EffectDesc => effectDesc;
            public bool ConditionMissingIcon => _conditionIcon == null;
            public bool EffectMissingIcon => _effectIcon == null;

            public BitmapImage? ConditionIcon
            {
                get => _conditionIcon;
                set
                {
                    if (ReferenceEquals(_conditionIcon, value)) return;
                    _conditionIcon = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ConditionIcon)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ConditionMissingIcon)));
                }
            }

            public BitmapImage? EffectIcon
            {
                get => _effectIcon;
                set
                {
                    if (ReferenceEquals(_effectIcon, value)) return;
                    _effectIcon = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EffectIcon)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EffectMissingIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed class ParagonBoardRow(
            string boardName,
            string glyphName,
            string tooltipLevelBanner,
            string boardOrderTag,
            string nodeCountTag,
            string tooltipDesc,
            int rotate) : INotifyPropertyChanged
        {
            private BitmapImage? _glyphIconSource;
            public string BoardName => boardName;
            public string GlyphName => glyphName;
            public string TooltipLevelBanner => tooltipLevelBanner;
            public string BoardOrderTag => boardOrderTag;
            public string NodeCountTag => nodeCountTag;
            public string TooltipDesc => tooltipDesc;
            public bool HasRotateTag => (rotate % 4) != 0;
            public string ShortRotateTag => (rotate % 4) switch
            {
                1 => "↻90°",
                2 => "↻180°",
                3 => "↻270°",
                _ => string.Empty
            };
            public bool HasNoGlyphIcon => _glyphIconSource == null;

            public BitmapImage? GlyphIconSource
            {
                get => _glyphIconSource;
                set
                {
                    if (ReferenceEquals(_glyphIconSource, value)) return;
                    _glyphIconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlyphIconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoGlyphIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed class ParagonWorkspaceBoardItem(
            string boardKey,
            string displayHeader,
            string glyphName,
            string glyphShortLabel,
            string nodeCountTag,
            int glyphRank,
            string glyphKey,
            int rotate,
            IReadOnlyList<string> activeData,
            string glyphDetailBody) : INotifyPropertyChanged
        {
            private BitmapImage? _glyphIconSource;
            public string BoardKey => boardKey;
            public string DisplayHeader => displayHeader;
            public string GlyphName => glyphName;
            public string GlyphShortLabel => glyphShortLabel;
            public string NodeCountTag => nodeCountTag;
            public int GlyphRank => glyphRank;
            public string GlyphKey => glyphKey;
            public int Rotate => rotate;
            public IReadOnlyList<string> ActiveData => activeData;
            public string GlyphDetailBody => glyphDetailBody;
            public bool HasNoGlyphIcon => _glyphIconSource == null;

            public string RotateInstruction => (rotate % 4) switch
            {
                1 => "↻ 转 1 次 (90°)",
                2 => "↻ 转 2 次 (180°)",
                3 => "↻ 转 3 次 (270°)",
                _ => "不旋转 (0°)"
            };
            public Brush RotateBgBrush => (rotate % 4) != 0 ? Crit2BgBrush : NeutralBadgeBgBrush;
            public Brush RotateBorderBrush => (rotate % 4) != 0 ? GoldAccentBrush : NeutralBadgeBorderBrush;
            public Brush RotateTextBrush => (rotate % 4) != 0 ? Crit2Brush : MutedTintBrush;

            public BitmapImage? GlyphIconSource
            {
                get => _glyphIconSource;
                set
                {
                    if (ReferenceEquals(_glyphIconSource, value)) return;
                    _glyphIconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GlyphIconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoGlyphIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed record ParagonKeyNodeItem(
            int Row,
            int Col,
            string Name,
            string Tag,
            string Summary,
            string Desc,
            Brush RarityBrush);

        private sealed record GuideCardItem(string Title, string HtmlContent);

        private sealed class WarPlanTreeNavItem(
            CatalogWarPlanTreeInfo tree,
            int allocatedPoints,
            Dictionary<int, int> allocatedNodes) : INotifyPropertyChanged
        {
            private BitmapImage? _iconSource;
            public CatalogWarPlanTreeInfo Tree => tree;
            public string Name => tree.Name;
            public int AllocatedPoints => allocatedPoints;
            public Dictionary<int, int> AllocatedNodes => allocatedNodes;
            public string PointsLabel => tree.MaxPoints > 0 ? $"{allocatedPoints}/{tree.MaxPoints}" : $"{allocatedPoints}";
            public bool HasNoIcon => _iconSource == null;

            public Brush PointsBgBrush => allocatedPoints >= tree.MaxPoints && tree.MaxPoints > 0
                ? Crit2BgBrush
                : (allocatedPoints > 0 ? ActiveGreenBgBrush : NeutralBadgeBgBrush);
            public Brush PointsBorderBrush => allocatedPoints >= tree.MaxPoints && tree.MaxPoints > 0
                ? GoldAccentBrush
                : (allocatedPoints > 0 ? ActiveGreenBorderBrush : NeutralBadgeBorderBrush);
            public Brush PointsTextBrush => allocatedPoints >= tree.MaxPoints && tree.MaxPoints > 0
                ? Crit2Brush
                : (allocatedPoints > 0 ? ActiveGreenTextBrush : MutedTintBrush);

            public BitmapImage? IconSource
            {
                get => _iconSource;
                set
                {
                    if (ReferenceEquals(_iconSource, value)) return;
                    _iconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed record WarPlanPeerSourceItem(string Name, D2CoreBuildDataVariantJson Variant);

        private sealed record VariantDirectoryItem(
            string DisplayName,
            string VariantOriginalName,
            string PresetName,
            bool IsActive);

        private sealed class SkillBarItem(
            string displayName,
            string rankNumber,
            string rankTag,
            string primaryVariantText,
            string tooltipBody) : INotifyPropertyChanged
        {
            private BitmapImage? _iconSource;
            public string DisplayName => displayName;
            public string RankNumber => rankNumber;
            public string RankTag => rankTag;
            public string PrimaryVariantText => primaryVariantText;
            public string TooltipBody => tooltipBody;
            public bool HasNoIcon => _iconSource == null;

            public BitmapImage? IconSource
            {
                get => _iconSource;
                set
                {
                    if (ReferenceEquals(_iconSource, value)) return;
                    _iconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed record SkillModPillItem(
            string Name,
            string Label,
            string Desc,
            Brush BgBrush,
            Brush BorderBrush,
            Brush TextBrush);

        private sealed class SkillMatrixCard(
            string name,
            string rankTag,
            string roleTag,
            Brush roleBrush,
            Brush cardBorderBrush,
            string shortSummary,
            string fullTooltipBody,
            IReadOnlyList<SkillModPillItem> modPills) : INotifyPropertyChanged
        {
            private BitmapImage? _iconSource;
            public string Name => name;
            public string RankTag => rankTag;
            public string RoleTag => roleTag;
            public Brush RoleBrush => roleBrush;
            public Brush CardBorderBrush => cardBorderBrush;
            public string ShortSummary => shortSummary;
            public string FullTooltipBody => fullTooltipBody;
            public IReadOnlyList<SkillModPillItem> ModPills => modPills;
            public bool HasNoIcon => _iconSource == null;

            public BitmapImage? IconSource
            {
                get => _iconSource;
                set
                {
                    if (ReferenceEquals(_iconSource, value)) return;
                    _iconSource = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconSource)));
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoIcon)));
                }
            }

            public event PropertyChangedEventHandler? PropertyChanged;
        }

        private sealed record EquippedAffixChip(
            int Index,
            string GlyphText,
            Brush GlyphBrush,
            string Label,
            string ValueText,
            Visibility ValueVisibility);

        private sealed record ChecklistSlotRow(
            StudioSlotRow SlotRow,
            string SlotName,
            string ItemTitle,
            string MetaTag,
            Brush FrameBrush,
            Brush BorderBrush,
            Brush TitleBrush,
            IReadOnlyList<TooltipAffixLine> AffixLines,
            string PowerText,
            string PowerIconUri,
            IReadOnlyList<ChecklistSocketBadge> SocketBadges,
            string StatusSummary,
            Brush StatusBrush,
            string MissingSummary)
        {
            public bool HasMissing => !string.IsNullOrWhiteSpace(MissingSummary);
            public bool HasPower => !string.IsNullOrWhiteSpace(PowerText);
            public bool HasExtras => SocketBadges.Count > 0;
        }

        private static readonly string[] GearOrder =
        [
            "helm", "chest", "gloves", "pants", "boots", "weapon",
            "amulet", "ring1", "ring2", "offhand", "ranged", "weapon2"
        ];

        private static readonly Dictionary<string, (int Row, int Col, bool IsRight)> PreferredPlacements =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["helm"] = (0, 0, false),
                ["chest"] = (1, 0, false),
                ["gloves"] = (2, 0, false),
                ["pants"] = (3, 0, false),
                ["boots"] = (4, 0, false),
                ["weapon"] = (5, 0, false),
                ["amulet"] = (1, 2, true),
                ["ring1"] = (2, 2, true),
                ["ring2"] = (3, 2, true),
                ["ranged"] = (4, 2, true),
                ["weapon2"] = (4, 2, true),
                ["offhand"] = (5, 2, true)
            };

        // Six-point hex orbit positions inside 244x214 Canvas: index 0 = center seal, 1..6 = outer hexagon
        private static readonly (double Left, double Top)[] HexOrbitCoords =
        [
            (90, 78),   // 0: Center Seal
            (90, 2),    // 1: Top
            (156, 40),  // 2: Top-Right
            (156, 116), // 3: Bottom-Right
            (90, 154),  // 4: Bottom
            (24, 116),  // 5: Bottom-Left
            (24, 40)    // 6: Top-Left
        ];

        private static readonly RarityPalette MythicPalette = CreatePalette("神话暗金", "#CDA1D8", "#B573F2", "#3B2054", "#21132E", "#140D1A");
        private static readonly RarityPalette UniquePalette = CreatePalette("暗金装备", "#F7C99C", "#BD9B4E", "#422E17", "#241A0F", "#15110C");
        private static readonly RarityPalette LegendaryPalette = CreatePalette("传奇威能", "#F8930A", "#D97A0C", "#452408", "#251509", "#150F0A");
        private static readonly RarityPalette EmptyPalette = CreatePalette("待录入", "#C8C2B8", "#3B3634", "#1C1A1E", "#141316", "#0F0E10");

        private static readonly Brush CapturedTintBrush = FreezeBrush("#F2E8D5");
        private static readonly Brush TargetTintBrush = FreezeBrush("#D4BA8B");
        private static readonly Brush MutedTintBrush = FreezeBrush("#8F887F");
        private static readonly Brush GoldAccentBrush = FreezeBrush("#BD9B4E");
        private static readonly Brush InfoAccentBrush = FreezeBrush("#6EA8D9");
        private static readonly Brush MythicAccentBrush = FreezeBrush("#CDA1D8");
        private static readonly Brush LegendaryAccentBrush = FreezeBrush("#F8930A");
        private static readonly Brush SetAccentBrush = FreezeBrush("#43D630");
        private static readonly Brush WarPlanAccentBrush = FreezeBrush("#E5B254");
        private static readonly Brush TitleInkBrush = FreezeBrush("#F2ECE1");
        private static readonly Brush GreaterGlyphBrush = FreezeBrush("#E8483C");
        private static readonly Brush TemperedGlyphBrush = FreezeBrush("#5DC4FF");
        private static readonly Brush NormalGlyphBrush = FreezeBrush("#E3E0D9");
        private static readonly Brush Crit1Brush = FreezeBrush("#68CAFF");
        private static readonly Brush Crit2Brush = FreezeBrush("#FFD452");
        private static readonly Brush Crit3Brush = FreezeBrush("#FF9333");
        private static readonly Brush Crit1BgBrush = FreezeBrush("#122B3E");
        private static readonly Brush Crit2BgBrush = FreezeBrush("#342810");
        private static readonly Brush Crit3BgBrush = FreezeBrush("#3B1E0B");
        private static readonly Brush NeutralBadgeBgBrush = FreezeBrush("#1F1D23");
        private static readonly Brush NeutralBadgeBorderBrush = FreezeBrush("#37333D");
        private static readonly Brush ActiveGreenBgBrush = FreezeBrush("#16281A");
        private static readonly Brush ActiveGreenBorderBrush = FreezeBrush("#3D7A47");
        private static readonly Brush ActiveGreenTextBrush = FreezeBrush("#8BE695");
        private static readonly Brush MajorModBgBrush = FreezeBrush("#2F2312");
        private static readonly Brush MajorModBorderBrush = FreezeBrush("#B88B38");
        private static readonly Brush MajorModTextBrush = FreezeBrush("#FFD372");
        private static readonly Brush MinorModBgBrush = FreezeBrush("#19222C");
        private static readonly Brush MinorModBorderBrush = FreezeBrush("#37506C");
        private static readonly Brush MinorModTextBrush = FreezeBrush("#92C5F7");
        private static readonly Brush RuneSocketBrush = FreezeBrush("#B573F2");
        private static readonly Brush GemSocketBrush = FreezeBrush("#6EA8D9");

        public static readonly DependencyProperty GuideHtmlProperty = DependencyProperty.RegisterAttached(
            "GuideHtml",
            typeof(string),
            typeof(BuildStudioView),
            new PropertyMetadata(string.Empty, OnGuideHtmlChanged));

        public static void SetGuideHtml(DependencyObject obj, string value) => obj.SetValue(GuideHtmlProperty, value);
        public static string GetGuideHtml(DependencyObject obj) => (string)obj.GetValue(GuideHtmlProperty);

        private static void OnGuideHtmlChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is RichTextBox rtb)
                rtb.Document = D2CoreGuideRenderer.BuildFlowDocument(e.NewValue as string);
        }

        private readonly IAffixManager? _affixManager;
        private readonly ISettingsManager? _settingsManager;
        private readonly CharacterSnapshotService? _snapshotService;
        private readonly IBuildsManagerD2Core? _buildsManagerD2Core;

        private bool IsChineseUi =>
            string.Equals(TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase)
            || (_settingsManager?.Settings.SelectedAppLanguage?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false)
            || (_settingsManager?.Settings.SelectedAffixLanguage?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ?? false);

        private CharacterDiagnosticReport? _currentReport;
        private D2CoreBuild? _activeD2CoreBuild;
        private D2CoreBuildDataVariantJson? _activeD2CoreVariant;
        private ClassVisualInfo _currentClassInfo = PaperdollArtCache.DetectClass(null);
        private CancellationTokenSource? _artCts;
        private bool _suppressPresetEvent;
        private bool _suppressProfileEvent;
        private bool _suppressVariantEvent;
        private bool _suppressParagonBoardEvent;
        private bool _suppressParagonKeyNodeEvent;
        private bool _suppressWarPlanTreeEvent;
        private bool _suppressWarPlanPeerEvent;
        private (int Row, int Col)? _focusedParagonCoord;
        private ParagonWorkspaceBoardItem? _selectedParagonBoard;
        private bool _initialized;

        public BuildStudioView()
        {
            InitializeComponent();
            InitWebDefaults();

            if (DesignerProperties.GetIsInDesignMode(this))
                return;

            var services = App.Current.Services;
            _affixManager = services.GetRequiredService<IAffixManager>();
            _settingsManager = services.GetRequiredService<ISettingsManager>();
            _snapshotService = services.GetRequiredService<CharacterSnapshotService>();
            _buildsManagerD2Core = services.GetRequiredService<IBuildsManagerD2Core>();

            HookEvents();
        }

        public BuildStudioView(
            IAffixManager affixManager,
            ISettingsManager settingsManager,
            CharacterSnapshotService snapshotService,
            IBuildsManagerD2Core buildsManagerD2Core)
        {
            InitializeComponent();
            InitWebDefaults();
            _affixManager = affixManager;
            _settingsManager = settingsManager;
            _snapshotService = snapshotService;
            _buildsManagerD2Core = buildsManagerD2Core;

            HookEvents();
        }

        private void HookEvents()
        {
            D2CoreCatalogCache.EnsureInitialized();
            D2CoreCatalogCache.CatalogLoaded += OnCatalogLoaded;

            if (_snapshotService != null)
            {
                _snapshotService.SectionsChanged += OnSectionsChanged;
                _snapshotService.SnapshotChanged += OnSnapshotChanged;
                _snapshotService.CaptureStateChanged += OnCaptureStateChanged;
            }

            WeakReferenceMessenger.Default.Register<ApplicationLoadedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshAll));
            WeakReferenceMessenger.Default.Register<AffixPresetAddedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshAll));
            WeakReferenceMessenger.Default.Register<AffixPresetRemovedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshAll));
            WeakReferenceMessenger.Default.Register<AffixPresetChangedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshAll));
            WeakReferenceMessenger.Default.Register<D2CoreBuildsLoadedMessage>(this, (_, _) => Dispatcher.InvokeAsync(RefreshAll));

            Loaded += (_, _) =>
            {
                if (!_initialized)
                {
                    _initialized = true;
                    RefreshAll();
                }
                else
                {
                    UpdateCaptureUi();
                }
            };
            Unloaded += (_, _) =>
            {
                SaveSections();
                _artCts?.Cancel();
            };
        }

        private void OnCatalogLoaded() => Dispatcher.InvokeAsync(RenderStudio);

        private void RefreshAll()
        {
            if (_affixManager == null || _settingsManager == null || _snapshotService == null)
                return;

            BindProfiles();
            BindPresets();
            RenderStudio();
        }

        private void BindProfiles()
        {
            if (_snapshotService == null) return;
            _suppressProfileEvent = true;
            try
            {
                var profiles = _snapshotService.ListProfiles().ToList();
                ProfileCombo.ItemsSource = profiles;
                ProfileCombo.SelectedItem = profiles.FirstOrDefault(p =>
                    string.Equals(p, _snapshotService.ActiveProfileName, StringComparison.OrdinalIgnoreCase))
                    ?? profiles.FirstOrDefault();
                DeleteProfileButton.IsEnabled = !string.Equals(
                    _snapshotService.ActiveProfileName,
                    CharacterSnapshotService.DefaultProfileName,
                    StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                _suppressProfileEvent = false;
            }
        }

        private void BindPresets()
        {
            if (_affixManager == null || _settingsManager == null || _snapshotService == null) return;
            _suppressPresetEvent = true;
            try
            {
                var presets = _affixManager.AffixPresets.ToList();
                BuildPresetCombo.ItemsSource = presets;

                string preferred = !string.IsNullOrWhiteSpace(_settingsManager.Settings.SelectedAffixPreset)
                    ? _settingsManager.Settings.SelectedAffixPreset
                    : _snapshotService.Snapshot.TargetPresetName;

                var selected = presets.FirstOrDefault(p => string.Equals(p.Name, preferred, StringComparison.OrdinalIgnoreCase))
                    ?? presets.FirstOrDefault();

                BuildPresetCombo.SelectedItem = selected;
            }
            finally
            {
                _suppressPresetEvent = false;
            }
        }

        private void RenderStudio()
        {
            if (_affixManager == null || _settingsManager == null || _snapshotService == null)
                return;

            _artCts?.Cancel();
            _artCts?.Dispose();
            _artCts = new CancellationTokenSource();
            var ct = _artCts.Token;

            var preset = BuildPresetCombo.SelectedItem as AffixPreset;
            ResolveD2CoreContext(preset);

            string titleText = _activeD2CoreBuild != null && !string.IsNullOrWhiteSpace(_activeD2CoreBuild.Name)
                ? _activeD2CoreBuild.Name
                : (preset?.Name ?? "尚未选择构筑方案");
            BuildPresetCombo.ToolTip = titleText;

            UpdateClassAndBackdrop(preset, ct);
            UpdateCaptureUi();
            RenderPaperdollAndDiagnostics(preset, ct);
            RenderCharmsOrbit(preset, ct);
            RenderRunePairs(preset, ct);
            RenderParagonSummary(preset);
            RenderVariantDirectory(preset);
            RenderSkillsAndSecondaryTabs(preset, ct);
            RenderGuideTab();
            UpdateSyncFilterUi(preset);
            UpdateDrawerUiState();
            SyncBuildStudioPresentation();
        }

        private void ResolveD2CoreContext(AffixPreset? preset)
        {
            _activeD2CoreBuild = null;
            _activeD2CoreVariant = null;

            if (preset == null || _buildsManagerD2Core == null || _buildsManagerD2Core.D2CoreBuilds.Count == 0)
                return;

            D2CoreBuild? build = null;
            if (!string.IsNullOrWhiteSpace(preset.SourceBuildId))
            {
                build = _buildsManagerD2Core.D2CoreBuilds.FirstOrDefault(b =>
                    string.Equals(b.Id, preset.SourceBuildId, StringComparison.OrdinalIgnoreCase));
            }
            if (build == null && !string.IsNullOrWhiteSpace(preset.Name))
            {
                build = _buildsManagerD2Core.D2CoreBuilds.FirstOrDefault(b =>
                    !string.IsNullOrWhiteSpace(b.Name) &&
                    preset.Name.StartsWith(b.Name + " - ", StringComparison.OrdinalIgnoreCase));
            }
            if (build == null)
                return;

            _activeD2CoreBuild = build;
            string variantName = preset.SourceVariantName ?? string.Empty;
            if (string.IsNullOrWhiteSpace(variantName) && !string.IsNullOrWhiteSpace(build.Name) &&
                preset.Name.StartsWith(build.Name + " - ", StringComparison.OrdinalIgnoreCase))
            {
                variantName = preset.Name[(build.Name.Length + 3)..];
            }

            _activeD2CoreVariant = build.Data.Variants.FirstOrDefault(v =>
                string.Equals(v.Name, variantName, StringComparison.OrdinalIgnoreCase))
                ?? build.Data.Variants.LastOrDefault(v => v.Gear.Count > 0)
                ?? build.Data.Variants.FirstOrDefault();
        }

        private void UpdateClassAndBackdrop(AffixPreset? preset, CancellationToken ct)
        {
            var info = !string.IsNullOrWhiteSpace(_activeD2CoreBuild?.Data.Char)
                ? DetectClassFromCharKey(_activeD2CoreBuild.Data.Char)
                : PaperdollArtCache.DetectClass(preset);

            _currentClassInfo = info;
            ClassBadgeText.Text = info.ChineseName;

            try
            {
                PaperdollFallbackEmblem.Source = new BitmapImage(new Uri(PaperdollArtCache.GetFallbackEmblemUri(info.ShortCode)));
            }
            catch
            {
                PaperdollFallbackEmblem.Source = null;
            }

            var cached = PaperdollArtCache.TryLoadCached(info.D2CoreKey);
            PaperdollBackdropImage.Source = cached;
            if (cached == null)
                _ = LoadPaperdollAsync(info.D2CoreKey, ct);
        }

        private async Task LoadPaperdollAsync(string d2CoreKey, CancellationToken ct)
        {
            var img = await PaperdollArtCache.LoadAsync(d2CoreKey, ct);
            if (ct.IsCancellationRequested || img == null)
                return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (!ct.IsCancellationRequested && string.Equals(_currentClassInfo.D2CoreKey, d2CoreKey, StringComparison.Ordinal))
                    PaperdollBackdropImage.Source = img;
            });
        }

        private void RenderPaperdollAndDiagnostics(AffixPreset? preset, CancellationToken ct)
        {
            if (_snapshotService == null || _affixManager == null) return;

            var report = CharacterUpgradeDiagnostics.Analyze(
                _snapshotService.GetSnapshotCopy(),
                preset,
                _affixManager,
                IsChineseUi);

            _currentReport = report;

            ReadinessScoreText.Text = $"{report.OverallReadinessPercent}%";
            ReadinessProgressBar.Value = report.OverallReadinessPercent;
            PaperdollCornerBadge.Text = $"已采 {report.CapturedSlotCount}/{report.ActiveSlotCount}";

            WorstGapText.Text = report.WorstGapSlot != null
                ? $"短板：{report.WorstGapSlot.SlotDisplayName}（{report.WorstGapSlot.StatusLabel}）"
                : "短板：全部目标部位已成型！";

            BestEnchantText.Text = report.BestEnchantSlot != null
                ? $"洗词缀：{report.BestEnchantSlot.SlotDisplayName} · {report.BestEnchantSlot.RecommendedAction}"
                : "洗词缀：暂无单条待洗词缀";

            PriorityBossText.Text = report.PriorityBoss != null
                ? $"首领：{report.PriorityBoss.BossName}（{report.PriorityBoss.Materials}）→ 缺 {string.Join("、", report.PriorityBoss.MissingUniqueNames)}"
                : "首领：无缺失定向首领暗金";

            var d2GearBySlot = BuildD2CoreGearSlotMap(_activeD2CoreVariant);
            string? selectedKey = (SlotList.SelectedItem as StudioSlotRow)?.Report.SlotKey;

            var orderedSlots = report.Slots
                .OrderBy(slot => Array.IndexOf(GearOrder, slot.SlotKey) switch { -1 => int.MaxValue, var index => index })
                .ToList();

            var occupied = new bool[6, 3];
            var rows = new List<StudioSlotRow>(orderedSlots.Count);
            var checklistRows = new List<ChecklistSlotRow>(orderedSlots.Count);

            foreach (var slot in orderedSlots)
            {
                var (gridRow, gridCol, isRight) = AllocateGridCell(slot.SlotKey, occupied);
                d2GearBySlot.TryGetValue(slot.SlotKey, out var d2Gear);

                var tier = ResolveSlotRarity(slot, d2Gear);
                var palette = GetRarityPalette(tier);
                string title = ResolveSlotDisplayTitle(slot, d2Gear);
                string compactStatus = ResolveCompactStatusLine(slot, d2Gear);

                Brush iconTint = slot.EquippedItem != null
                    ? CapturedTintBrush
                    : (tier != ItemRarityTier.Empty ? TargetTintBrush : MutedTintBrush);
                double iconOpacity = slot.EquippedItem != null ? 0.95 : (tier != ItemRarityTier.Empty ? 0.78 : 0.46);

                var socketDots = BuildSocketDots(d2Gear);
                var (sub, affixes, powerText, extrasText, liveDiff) = BuildSlotTooltip(slot, d2Gear, palette);

                var row = new StudioSlotRow(
                    slot, d2Gear, gridRow, gridCol, isRight, title, compactStatus,
                    ResolveStatusBrush(slot.Status),
                    palette.FrameBrush, palette.BorderBrush, palette.TitleBrush,
                    iconTint, iconOpacity, socketDots,
                    sub, affixes, powerText, extrasText, liveDiff);

                // Attach real 3D D2Core gear art (Unique artwork OR base item 3D art for Legendary/Rare)
                if (d2Gear != null && d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(d2Gear.Key))
                {
                    var cachedArt = D2CoreAssetCache.TryLoadCached("uniqueItem", d2Gear.Key);
                    if (cachedArt != null)
                        row.ItemArtSource = cachedArt;
                    else
                        _ = AttachAssetAsync("uniqueItem", d2Gear.Key, D2CoreAssetCache.GetUniqueItemUrl(d2Gear.Key),
                            img => row.ItemArtSource = img, ct);
                }
                else
                {
                    string artType = !string.IsNullOrWhiteSpace(d2Gear?.ItemType) ? d2Gear.ItemType : MapSlotKeyToItemType(slot.SlotKey);
                    string baseUrl = D2CoreAssetCache.GetBaseItemUrl(artType);
                    if (!string.IsNullOrWhiteSpace(baseUrl))
                    {
                        string cacheKey = artType.ToLowerInvariant();
                        var cachedBase = D2CoreAssetCache.TryLoadCached("baseitem", cacheKey);
                        if (cachedBase != null)
                            row.ItemArtSource = cachedBase;
                        else
                            _ = AttachAssetAsync("baseitem", cacheKey, baseUrl, img => row.ItemArtSource = img, ct);
                    }
                }

                rows.Add(row);

                var socketBadges = new List<ChecklistSocketBadge>();
                if (!string.IsNullOrWhiteSpace(d2Gear?.TransfiguredAspectName))
                    socketBadges.Add(new ChecklistSocketBadge("pack://application:,,,/D4Companion;component/Images/aspect_seasonal.png", $"嬗变：{d2Gear.TransfiguredAspectName}", MythicAccentBrush));
                if (d2Gear != null)
                {
                    foreach (var s in d2Gear.Sockets)
                    {
                        if (s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase))
                        {
                            string rId = s.Key.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? s.Key : $"Item_{s.Key}";
                            bool isCond = s.Key.Contains("Condition", StringComparison.OrdinalIgnoreCase);
                            string rIcon = isCond ? "pack://application:,,,/D4Companion;component/Images/rune_condition.png" : "pack://application:,,,/D4Companion;component/Images/rune_effect.png";
                            socketBadges.Add(new ChecklistSocketBadge(rIcon, ResolveRuneTitle(rId, s.Key), RuneSocketBrush));
                        }
                        else
                        {
                            socketBadges.Add(new ChecklistSocketBadge("pack://application:,,,/D4Companion;component/Images/aspect_drop.png", FormatGemName(s.Key), GemSocketBrush));
                        }
                    }
                }

                string powerIconUri = tier is ItemRarityTier.Unique or ItemRarityTier.Mythic
                    ? "pack://application:,,,/D4Companion;component/Images/unique_icon.png"
                    : "pack://application:,,,/D4Companion;component/Images/aspect_icon.png";

                string missingSummary = slot.MissingAffixNames.Count > 0
                    ? "缺：" + string.Join(" · ", slot.MissingAffixNames.Select(n => Regex.Replace(n, @"^[+x#%\s]+", string.Empty)))
                    : string.Empty;

                string metaTag = d2Gear is { ItemPower: > 0 }
                    ? $"{palette.TierLabel} · IP {d2Gear.ItemPower}"
                    : palette.TierLabel;

                checklistRows.Add(new ChecklistSlotRow(
                    row, slot.SlotDisplayName, title, metaTag,
                    palette.FrameBrush, palette.BorderBrush, palette.TitleBrush,
                    affixes, powerText, powerIconUri, socketBadges,
                    $"{slot.StatusLabel} ({slot.MatchFractionText})",
                    ResolveStatusBrush(slot.Status), missingSummary));
            }

            SlotList.ItemsSource = rows;
            DrawerSlotList.ItemsSource = rows;
            ChecklistSlotsControl.ItemsSource = checklistRows;

            var toSelect = rows.FirstOrDefault(r => string.Equals(r.Report.SlotKey, selectedKey, StringComparison.OrdinalIgnoreCase))
                ?? (report.WorstGapSlot != null
                    ? rows.FirstOrDefault(r => string.Equals(r.Report.SlotKey, report.WorstGapSlot.SlotKey, StringComparison.OrdinalIgnoreCase))
                    : null)
                ?? rows.FirstOrDefault();
            SlotList.SelectedItem = toSelect;
            _suppressDrawerSlotEvent = true;
            try
            {
                DrawerSlotList.SelectedItem = toSelect;
            }
            finally
            {
                _suppressDrawerSlotEvent = false;
            }
            RenderInlineSlotBar(toSelect);
            UpdateDrawerUiState();
        }

        private Dictionary<string, D2CoreBuildVariantGearJson> BuildD2CoreGearSlotMap(D2CoreBuildDataVariantJson? variant)
        {
            var map = new Dictionary<string, D2CoreBuildVariantGearJson>(StringComparer.OrdinalIgnoreCase);
            if (variant == null)
                return map;

            bool ring1Used = false;
            foreach (var g in variant.Gear.Values)
            {
                string? slotKey = MapD2CoreItemType(g.ItemType);
                if (slotKey == null) continue;

                if (slotKey == "ring1")
                {
                    if (!ring1Used)
                    {
                        ring1Used = true;
                        map["ring1"] = g;
                    }
                    else
                    {
                        map["ring2"] = g;
                    }
                }
                else
                {
                    map.TryAdd(slotKey, g);
                }
            }
            return map;
        }

        private (string Subtitle, List<TooltipAffixLine> Affixes, string PowerText, string ExtrasText, string LiveDiff)
            BuildSlotTooltip(SlotDiagnosticReport slot, D2CoreBuildVariantGearJson? d2Gear, RarityPalette palette)
        {
            string ip = slot.EquippedItem is { ItemPower: > 0 }
                ? $" · 实机 IP {slot.EquippedItem.ItemPower}"
                : (d2Gear is { ItemPower: > 0 } ? $" · 方案 IP {d2Gear.ItemPower}" : string.Empty);
            string coreTag = d2Gear?.Core == true ? " · 核心必带" : string.Empty;
            string subtitle = $"{slot.SlotDisplayName} · {palette.TierLabel}{coreTag}{ip}";

            var lines = new List<TooltipAffixLine>();
            if (d2Gear != null && d2Gear.Mods.Count > 0 && _affixManager != null)
            {
                foreach (var m in d2Gear.Mods)
                {
                    string text = FormatAuthorMod(m);
                    bool isTempered = m.Name.Contains("Tempered", StringComparison.OrdinalIgnoreCase);
                    string critBadge = m.CritLevel > 1 ? $"精造×{m.CritLevel}" : (m.CritLevel == 1 ? "精造" : string.Empty);
                    Brush textBrush = m.CritLevel >= 3 ? Crit3Brush : (m.CritLevel == 2 ? Crit2Brush : (m.CritLevel == 1 ? Crit1Brush : NormalGlyphBrush));
                    lines.Add(new TooltipAffixLine(text, m.Greater, isTempered, m.CritLevel, critBadge, textBrush));
                }
            }
            else
            {
                Brush okBrush = ResolveBrush("UiStatusSuccess", Brushes.LightGreen);
                foreach (var n in slot.MatchedAffixNames)
                    lines.Add(new TooltipAffixLine(n, false, false, 0, string.Empty, okBrush));
                foreach (var n in slot.MissingAffixNames)
                    lines.Add(new TooltipAffixLine(n, false, false, 0, string.Empty, NormalGlyphBrush));
            }

            string powerText = string.Empty;
            if (_affixManager != null)
            {
                if (d2Gear != null && d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase))
                {
                    var u = _affixManager.Uniques.FirstOrDefault(x =>
                        x.IdNameItem.Contains(d2Gear.Key, StringComparison.OrdinalIgnoreCase) ||
                        x.IdNameItemActor.Equals(d2Gear.Key, StringComparison.OrdinalIgnoreCase));
                    powerText = u?.DescriptionClean ?? string.Empty;
                }
                else if (d2Gear != null && !string.IsNullOrWhiteSpace(d2Gear.Key))
                {
                    string cleanKey = d2Gear.Key.StartsWith("Affix_", StringComparison.OrdinalIgnoreCase)
                        ? d2Gear.Key["Affix_".Length..]
                        : d2Gear.Key;
                    var a = _affixManager.Aspects.FirstOrDefault(x =>
                        x.IdName.Equals(cleanKey, StringComparison.OrdinalIgnoreCase));
                    powerText = a?.DescriptionClean ?? string.Empty;
                }
            }

            var extras = new List<string>();
            if (!string.IsNullOrWhiteSpace(d2Gear?.TransfiguredAspectName))
                extras.Add($"✨ 嬗变威能：{d2Gear.TransfiguredAspectName}");

            if (d2Gear != null && d2Gear.Sockets.Count > 0)
            {
                var sockNames = d2Gear.Sockets.Select(s =>
                {
                    if (s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase))
                    {
                        string rId = s.Key.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? s.Key : $"Item_{s.Key}";
                        return ResolveRuneTitle(rId, s.Key);
                    }
                    return FormatGemName(s.Key);
                }).ToList();
                extras.Add("镶嵌：" + string.Join(" + ", sockNames));
            }

            string liveDiff = slot.EquippedItem != null
                ? $"实机状态：{slot.StatusLabel}（命中 {slot.MatchFractionText}）· {slot.RecommendedAction}"
                : $"尚未录入 · {slot.RecommendedAction}";

            return (subtitle, lines, powerText, string.Join("  |  ", extras), liveDiff);
        }

        private string FormatAuthorMod(D2CoreBuildVariantGearModJson mod)
        {
            var info = _affixManager?.GetAffixInfoByIdName(mod.Name);
            string template = !string.IsNullOrWhiteSpace(info?.Description)
                ? info.Description
                : (!string.IsNullOrWhiteSpace(info?.DescriptionClean) ? info.DescriptionClean : BuildSectionFormatter.FormatCharms(mod.Name));

            if (mod.Value.HasValue && template.Contains('#', StringComparison.Ordinal))
            {
                double v = mod.Value.Value;
                if (template.Contains('%', StringComparison.Ordinal) && Math.Abs(v) <= 5.0)
                    v *= 100.0;
                string numText = Math.Abs(v - Math.Round(v)) < 0.005
                    ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture)
                    : v.ToString("0.##", CultureInfo.InvariantCulture);
                template = template.Replace("#", numText, StringComparison.Ordinal);
            }
            return template;
        }

        private static string FormatGemName(string key)
        {
            string k = key.ToLowerInvariant();
            if (k.Contains("topaz")) return "黄宝石(智力)";
            if (k.Contains("ruby")) return "红宝石(力量)";
            if (k.Contains("emerald")) return "绿宝石(敏捷)";
            if (k.Contains("sapphire")) return "蓝宝石(意力)";
            if (k.Contains("diamond")) return "钻石(全抗)";
            if (k.Contains("skull")) return "骷髅(护甲)";
            if (k.Contains("amethyst")) return "紫宝石(屏障)";
            return key.Replace("Item_Gem_", string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        private static string MapSlotKeyToItemType(string slotKey) => slotKey.ToLowerInvariant() switch
        {
            "helm" => "Helm",
            "chest" => "ChestArmor",
            "gloves" => "Gloves",
            "pants" => "Legs",
            "boots" => "Boots",
            "amulet" => "Amulet",
            "ring1" or "ring2" => "Ring",
            "offhand" => "Focus",
            "ranged" => "Bow",
            "weapon2" => "Sword",
            _ => "Wand"
        };

        private static List<Brush> BuildSocketDots(D2CoreBuildVariantGearJson? d2Gear)
        {
            if (d2Gear == null || d2Gear.Sockets.Count == 0)
                return [];

            var dots = new List<Brush>(d2Gear.Sockets.Count);
            foreach (var s in d2Gear.Sockets)
                dots.Add(s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase) ? RuneSocketBrush : GemSocketBrush);
            return dots;
        }

        private void RenderInlineSlotBar(StudioSlotRow? row)
        {
            var slot = row?.Report;
            if (slot == null)
            {
                InlineSlotTitle.Text = "部位详情";
                InlineSlotMeta.Text = string.Empty;
                InlineAuthorAffixes.ItemsSource = null;
                InlineAuthorPowerText.Visibility = Visibility.Collapsed;
                InlineAuthorExtrasText.Visibility = Visibility.Collapsed;
                InlineRecommendationText.Text = "点击上方纸娃娃任意部位查看作者完整词缀、威能与实机升级建议。";
                InlineCapturedAffixes.ItemsSource = null;
                SwapRingsButton.Visibility = Visibility.Collapsed;
                LockSlotButton.IsEnabled = false;
                RemoveSlotButton.IsEnabled = false;
                return;
            }

            InlineSlotTitle.Text = row!.DisplayItemTitle;
            InlineSlotTitle.Foreground = row.RarityTitleBrush;
            InlineSlotMeta.Text = row.TooltipSubtitle +
                (slot.EquippedItem != null ? $" · 实机 {slot.StatusLabel} ({slot.MatchFractionText})" : string.Empty);

            InlineAuthorAffixes.ItemsSource = row.TooltipAffixes;

            if (!string.IsNullOrWhiteSpace(row.TooltipPowerText))
            {
                InlineAuthorPowerText.Text = $"★ 特效：{row.TooltipPowerText}";
                InlineAuthorPowerText.Visibility = Visibility.Visible;
            }
            else
            {
                InlineAuthorPowerText.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrWhiteSpace(row.TooltipExtrasText))
            {
                InlineAuthorExtrasText.Text = row.TooltipExtrasText;
                InlineAuthorExtrasText.Visibility = Visibility.Visible;
            }
            else
            {
                InlineAuthorExtrasText.Visibility = Visibility.Collapsed;
            }

            string bossSuffix = !string.IsNullOrWhiteSpace(slot.TargetBossName)
                ? $"  [首领：{slot.TargetBossName} · {slot.TargetBossMaterials}]"
                : string.Empty;
            InlineRecommendationText.Text = slot.RecommendedAction + bossSuffix;

            RemoveSlotButton.IsEnabled = slot.EquippedItem != null;
            LockSlotButton.IsEnabled = slot.EquippedItem != null;
            bool isLocked = slot.EquippedItem?.IsLocked == true;
            LockSlotIcon.Kind = isLocked
                ? MahApps.Metro.IconPacks.PackIconMaterialKind.Lock
                : MahApps.Metro.IconPacks.PackIconMaterialKind.LockOpenOutline;
            LockSlotIcon.Foreground = isLocked ? GoldAccentBrush : TitleInkBrush;
            SwapRingsButton.Visibility = slot.SlotKey is "ring1" or "ring2" ? Visibility.Visible : Visibility.Collapsed;

            if (slot.EquippedItem != null && slot.EquippedItem.Affixes.Count > 0)
            {
                InlineCapturedAffixes.ItemsSource = slot.EquippedItem.Affixes.Select((a, idx) =>
                {
                    string glyph = a.IsGreater ? "✦" : (a.IsTempered ? "⚒" : "◆");
                    Brush brush = a.IsGreater ? GreaterGlyphBrush : (a.IsTempered ? TemperedGlyphBrush : NormalGlyphBrush);
                    string label = !string.IsNullOrWhiteSpace(a.DisplayName) ? a.DisplayName : a.RawText;
                    return new EquippedAffixChip(idx, glyph, brush, label, a.Value.ToString("0.###", CultureInfo.InvariantCulture), Visibility.Visible);
                }).ToList();
            }
            else
            {
                InlineCapturedAffixes.ItemsSource = null;
            }
        }

        private void RenderCharmsOrbit(AffixPreset? preset, CancellationToken ct)
        {
            var nodes = new List<CharmOrbitNode>();
            var setCounts = new Dictionary<string, (string SetName, int Count, CatalogCharmSetInfo? Info)>(StringComparer.OrdinalIgnoreCase);

            if (_activeD2CoreVariant != null && _activeD2CoreVariant.Charms.ValueKind == JsonValueKind.Array)
            {
                int idx = 0;
                foreach (var el in _activeD2CoreVariant.Charms.EnumerateArray())
                {
                    if (idx >= HexOrbitCoords.Length) break;

                    string key = el.TryGetProperty("key", out var kp) ? kp.GetString() ?? string.Empty : string.Empty;
                    string quality = el.TryGetProperty("itemQuality", out var qp) ? qp.GetString() ?? string.Empty : string.Empty;
                    bool isMythic = el.TryGetProperty("mythic", out var mp) && mp.ValueKind == JsonValueKind.True;
                    if (isMythic) quality = "Mythic";

                    var catalogCharm = D2CoreCatalogCache.TryGetCharmOrSeal(key);
                    if (catalogCharm != null && string.IsNullOrWhiteSpace(quality))
                        quality = catalogCharm.Quality;

                    string iconId = ExtractJsonStringOrNumber(el, "icon");
                    string fullName = !string.IsNullOrWhiteSpace(catalogCharm?.Name) ? catalogCharm.Name : FormatCharmName(key);
                    string shortLabel = ShortenLabel(fullName, 7);
                    var (qLabel, qBrush) = GetCharmQualityVisual(quality);

                    var mods = new List<string>();
                    if (catalogCharm != null && catalogCharm.AffixDescs.Count > 0)
                        mods.AddRange(catalogCharm.AffixDescs);

                    if (el.TryGetProperty("mods", out var modsEl) && modsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in modsEl.EnumerateArray())
                        {
                            string mName = m.TryGetProperty("name", out var mn) ? mn.GetString() ?? string.Empty : string.Empty;
                            double? val = m.TryGetProperty("value", out var mv) && mv.ValueKind == JsonValueKind.Number ? mv.GetDouble() : null;
                            if (!string.IsNullOrWhiteSpace(mName))
                            {
                                string localizedMod = D2CoreCatalogCache.FormatCharmAffix(mName, val);
                                if (!string.IsNullOrWhiteSpace(localizedMod))
                                    mods.Add(localizedMod);
                                else
                                    mods.Add(val > 0 ? $"{BuildSectionFormatter.FormatCharms(mName)} ({val:0.##})" : BuildSectionFormatter.FormatCharms(mName));
                            }
                        }
                    }

                    string setKey = catalogCharm?.SetKey ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(setKey))
                    {
                        var setInfo = D2CoreCatalogCache.TryGetCharmSet(setKey);
                        string setName = !string.IsNullOrWhiteSpace(setInfo?.Name) ? setInfo.Name : ExtractSetGroupLabel(key);
                        setCounts[setKey] = setCounts.TryGetValue(setKey, out var cur)
                            ? (setName, cur.Count + 1, setInfo)
                            : (setName, 1, setInfo);
                    }
                    else if (key.Contains("_Set_", StringComparison.OrdinalIgnoreCase))
                    {
                        string setGroup = ExtractSetGroupLabel(key);
                        setCounts[setGroup] = setCounts.TryGetValue(setGroup, out var cur)
                            ? (setGroup, cur.Count + 1, null)
                            : (setGroup, 1, null);
                    }

                    var (left, top) = HexOrbitCoords[idx];
                    var node = new CharmOrbitNode(left, top, fullName, shortLabel, qLabel, qBrush, string.Join("\n", mods));

                    if (!string.IsNullOrWhiteSpace(iconId))
                    {
                        var cached = D2CoreAssetCache.TryLoadCached("talisman", iconId);
                        if (cached != null)
                            node.IconSource = cached;
                        else
                            _ = AttachAssetAsync("talisman", iconId, D2CoreAssetCache.GetTalismanUrl(iconId), img => node.IconSource = img, ct);
                    }

                    nodes.Add(node);
                    idx++;
                }
            }

            CharmOrbitList.ItemsSource = nodes;
            CharmsEmptyHint.Visibility = nodes.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CharmsSummaryText.Text = nodes.Count > 0 ? $"已配 {nodes.Count} 槽位" : string.Empty;
            CharmSetBonusesList.ItemsSource = setCounts.Values.Select(entry =>
            {
                string activeTier = entry.Info != null
                    ? string.Join("；", entry.Info.Bonuses.Where(b => b.Required <= entry.Count)
                        .Select(b => $"[{b.Required}件] {string.Join(" ", b.AffixDescs)}"))
                    : string.Empty;
                string summary = string.IsNullOrWhiteSpace(activeTier)
                    ? $"已配 {entry.Count} 件"
                    : $"({entry.Count}件) {ShortenLabel(activeTier, 42)}";
                return new CharmSetBonusRow(entry.SetName, summary);
            }).ToList();
        }

        private void RenderRunePairs(AffixPreset? preset, CancellationToken ct)
        {
            var pairs = new List<RunePairItem>();
            if (_affixManager == null)
            {
                RunePairList.ItemsSource = pairs;
                return;
            }

            if (_activeD2CoreVariant != null)
            {
                foreach (var g in _activeD2CoreVariant.Gear.Values)
                {
                    var runes = g.Sockets.Where(s => s.Type.Equals("rune", StringComparison.OrdinalIgnoreCase)).ToList();
                    for (int i = 0; i + 1 < runes.Count; i += 2)
                    {
                        pairs.Add(CreateRunePairItem(runes[i].Key, ExtractJsonStringOrNumber(runes[i].Icon),
                            runes[i + 1].Key, ExtractJsonStringOrNumber(runes[i + 1].Icon), ct));
                    }
                }
            }
            else if (preset != null && preset.ItemRunes.Count > 0)
            {
                var conds = preset.ItemRunes.Where(r => r.Id.Contains("Condition", StringComparison.OrdinalIgnoreCase)).ToList();
                var effs = preset.ItemRunes.Where(r => r.Id.Contains("Effect", StringComparison.OrdinalIgnoreCase)).ToList();
                int count = Math.Min(conds.Count, effs.Count);
                for (int i = 0; i < count; i++)
                {
                    pairs.Add(CreateRunePairItem(conds[i].Id, string.Empty, effs[i].Id, string.Empty, ct));
                }
            }

            RunePairList.ItemsSource = pairs;
            RunesEmptyHint.Visibility = pairs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RuneCountText.Text = pairs.Count > 0 ? $"{pairs.Count} 组符文之语" : string.Empty;
        }

        private RunePairItem CreateRunePairItem(string condKey, string condIconId, string effKey, string effIconId, CancellationToken ct)
        {
            string cId = condKey.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? condKey : $"Item_{condKey}";
            string eId = effKey.StartsWith("Item_", StringComparison.OrdinalIgnoreCase) ? effKey : $"Item_{effKey}";

            string cName = ResolveRuneTitle(cId, condKey);
            string eName = ResolveRuneTitle(eId, effKey);
            string cDesc = _affixManager?.GetRuneDescription(cId) ?? string.Empty;
            string eDesc = _affixManager?.GetRuneDescription(eId) ?? string.Empty;

            var item = new RunePairItem(cName, cDesc, eName, eDesc);

            if (!string.IsNullOrWhiteSpace(condIconId))
            {
                var cached = D2CoreAssetCache.TryLoadCached("rune", condIconId);
                if (cached != null) item.ConditionIcon = cached;
                else _ = AttachAssetAsync("rune", condIconId, D2CoreAssetCache.GetRuneUrl(condIconId), img => item.ConditionIcon = img, ct);
            }
            if (!string.IsNullOrWhiteSpace(effIconId))
            {
                var cached = D2CoreAssetCache.TryLoadCached("rune", effIconId);
                if (cached != null) item.EffectIcon = cached;
                else _ = AttachAssetAsync("rune", effIconId, D2CoreAssetCache.GetRuneUrl(effIconId), img => item.EffectIcon = img, ct);
            }

            return item;
        }

        private void RenderParagonSummary(AffixPreset? preset)
        {
            if (_affixManager == null)
                return;

            var ct = _artCts?.Token ?? CancellationToken.None;
            var rows = new List<ParagonBoardRow>();
            if (_activeD2CoreVariant != null && _activeD2CoreVariant.Paragon.Count > 0)
            {
                var ordered = _activeD2CoreVariant.Paragon
                    .OrderBy(kv => kv.Value.Index)
                    .ToList();

                foreach (var (boardKey, boardData) in ordered)
                {
                    var catBoard = D2CoreCatalogCache.TryGetParagonBoard(_currentClassInfo.D2CoreKey, boardKey);
                    string boardName = !string.IsNullOrWhiteSpace(catBoard?.Name)
                        ? catBoard.Name
                        : _affixManager.GetParagonBoardLocalisation(boardKey);

                    string glyphRaw = boardData.Glyph?.Values.FirstOrDefault() ?? string.Empty;
                    int rank = boardData.GlyphRank?.Values.FirstOrDefault() ?? 0;
                    var catGlyph = D2CoreCatalogCache.TryGetParagonGlyph(_currentClassInfo.D2CoreKey, glyphRaw);
                    string glyphName = !string.IsNullOrWhiteSpace(catGlyph?.Name)
                        ? catGlyph.Name
                        : ResolveGlyphName(glyphRaw);

                    string rankBanner = rank > 0
                        ? $"等级 {rank}/{(catGlyph?.MaxRank > 0 ? catGlyph.MaxRank : 150)}"
                        : $"已分配 {boardData.Data.Count} 个节点";
                    string desc = BuildGlyphFullDescription(catGlyph, boardName, boardData.Data.Count, rank);

                    var row = new ParagonBoardRow(
                        boardName,
                        glyphName,
                        rankBanner,
                        $"第 {boardData.Index + 1} 盘",
                        $"{boardData.Data.Count} 节点",
                        desc,
                        boardData.Rotate);

                    if (!string.IsNullOrWhiteSpace(catGlyph?.Icon))
                    {
                        var cached = D2CoreAssetCache.TryLoadCached("glyph", catGlyph.Icon);
                        if (cached != null) row.GlyphIconSource = cached;
                        else _ = AttachAssetAsync("glyph", catGlyph.Icon, D2CoreAssetCache.GetGlyphIconUrl(catGlyph.Icon), img => row.GlyphIconSource = img, ct);
                    }

                    rows.Add(row);
                }
            }
            else if (preset != null && preset.ParagonBoardsList.Count > 0)
            {
                var boards = preset.ParagonBoardsList.SelectMany(g => g).ToList();
                for (int i = 0; i < boards.Count; i++)
                {
                    var b = boards[i];
                    int active = b.Nodes.Count(n => n);
                    string glyph = string.IsNullOrWhiteSpace(b.Glyph) ? "雕文" : b.Glyph;
                    rows.Add(new ParagonBoardRow(
                        b.Name, glyph, $"已分配 {active} 个节点",
                        $"第 {i + 1} 盘", $"{active} 节点",
                        $"属于「{b.Name}」巅峰盘，已配置 {active} 个激活节点。",
                        0));
                }
            }

            ParagonRowList.ItemsSource = rows;
            ParagonEmptyHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string BuildGlyphFullDescription(CatalogParagonGlyphDef? glyph, string boardName, int nodeCount, int rank)
        {
            if (glyph == null)
            {
                return $"属于「{boardName}」巅峰盘。\n当前方案该盘共点亮 {nodeCount} 个节点" +
                       (rank > 0 ? $"，推荐雕文升级至 {rank} 级。" : "。");
            }

            var lines = new List<string>();
            string eff = glyph.FormatEffectDesc(rank);
            if (!string.IsNullOrWhiteSpace(eff))
                lines.Add(eff);
            if (!string.IsNullOrWhiteSpace(glyph.BonusDesc))
                lines.Add($"额外加成：{glyph.BonusDesc}");
            if (!string.IsNullOrWhiteSpace(glyph.LegendaryBonusDesc))
                lines.Add($"传奇加成：{glyph.LegendaryBonusDesc}");
            if (lines.Count == 0)
                lines.Add($"属于「{boardName}」巅峰盘（已点 {nodeCount} 节点）。");
            return string.Join("\n", lines);
        }

        private void RenderVariantDirectory(AffixPreset? preset)
        {
            _suppressVariantEvent = true;
            try
            {
                if (_activeD2CoreBuild != null && _activeD2CoreBuild.Data.Variants.Count > 0)
                {
                    string buildTitle = string.IsNullOrWhiteSpace(_activeD2CoreBuild.Name) ? _activeD2CoreBuild.Id : _activeD2CoreBuild.Name;
                    var items = _activeD2CoreBuild.Data.Variants.Select(v =>
                    {
                        bool active = ReferenceEquals(v, _activeD2CoreVariant);
                        return new VariantDirectoryItem(v.Name, v.Name, $"{buildTitle} - {v.Name}", active);
                    }).ToList();

                    VariantHeaderText.Text = "变体 · 阶段目录";
                    VariantCountBadge.Text = $"{items.Count} 阶段";
                    VariantList.ItemsSource = items;
                    VariantList.SelectedItem = items.FirstOrDefault(i => i.IsActive);
                }
                else if (_affixManager != null)
                {
                    string activeName = preset?.Name ?? string.Empty;
                    var items = _affixManager.AffixPresets.Select(p =>
                        new VariantDirectoryItem(p.Name, p.Name, p.Name,
                            string.Equals(p.Name, activeName, StringComparison.OrdinalIgnoreCase))).ToList();

                    VariantHeaderText.Text = "已保存构筑切换";
                    VariantCountBadge.Text = $"{items.Count} 方案";
                    VariantList.ItemsSource = items;
                    VariantList.SelectedItem = items.FirstOrDefault(i => i.IsActive);
                }
            }
            finally
            {
                _suppressVariantEvent = false;
            }
        }

        private void RenderSkillsAndSecondaryTabs(AffixPreset? preset, CancellationToken ct)
        {
            if (_snapshotService == null) return;

            var equippedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skills = new List<SkillBarItem>();
            if (_activeD2CoreVariant != null && _activeD2CoreVariant.EquipSkills.ValueKind == JsonValueKind.Array)
            {
                foreach (var sk in _activeD2CoreVariant.EquipSkills.EnumerateArray())
                {
                    string key = sk.TryGetProperty("key", out var kp) ? kp.GetString() ?? string.Empty : string.Empty;
                    int rank = sk.TryGetProperty("rank", out var rp) && rp.ValueKind == JsonValueKind.Number ? rp.GetInt32() : 1;
                    string iconId = ExtractJsonStringOrNumber(sk, "icon");
                    var rawMods = new List<string>();
                    if (sk.TryGetProperty("mods", out var mp) && mp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var m in mp.EnumerateArray())
                            if (m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString()))
                                rawMods.Add(m.GetString()!);
                    }

                    var catSkill = D2CoreCatalogCache.TryGetSkillByKeyOrIcon(key, iconId);
                    if (catSkill != null && !string.IsNullOrWhiteSpace(catSkill.Id))
                        equippedIds.Add(catSkill.Id);

                    string display = !string.IsNullOrWhiteSpace(catSkill?.Name) ? catSkill.Name : FormatSkillKey(key);

                    var resolvedModLines = new List<string>();
                    string majorVariantName = string.Empty;
                    foreach (string rm in rawMods)
                    {
                        if (catSkill != null && catSkill.ModsByIdOrEngName.TryGetValue(rm, out var modInfo) && !string.IsNullOrWhiteSpace(modInfo.Name))
                        {
                            if (modInfo.IsMajorVariant || string.IsNullOrWhiteSpace(majorVariantName))
                                majorVariantName = modInfo.Name;
                            resolvedModLines.Add(!string.IsNullOrWhiteSpace(modInfo.Desc) ? $"• 【{modInfo.Name}】：{modInfo.Desc}" : $"• 【{modInfo.Name}】");
                        }
                        else
                        {
                            if (string.IsNullOrWhiteSpace(majorVariantName))
                                majorVariantName = rm;
                            resolvedModLines.Add($"• {rm}");
                        }
                    }

                    var tipParts = new List<string>();
                    if (catSkill != null)
                    {
                        string skillDesc = catSkill.GetRankedDescription(rank);
                        if (!string.IsNullOrWhiteSpace(skillDesc))
                            tipParts.Add(skillDesc);
                    }
                    if (resolvedModLines.Count > 0)
                        tipParts.Add("已选分支：\n" + string.Join("\n", resolvedModLines));
                    else if (tipParts.Count == 0)
                        tipParts.Add("主动技能");

                    string primaryVarText = string.IsNullOrWhiteSpace(majorVariantName) ? "基础主动" : majorVariantName;
                    var tile = new SkillBarItem(display, rank.ToString(CultureInfo.InvariantCulture), $"等级 ×{rank}", primaryVarText, string.Join("\n\n", tipParts));

                    if (!string.IsNullOrWhiteSpace(iconId))
                    {
                        var cached = D2CoreAssetCache.TryLoadCached("skill", iconId);
                        if (cached != null) tile.IconSource = cached;
                        else _ = AttachAssetAsync("skill", iconId, D2CoreAssetCache.GetSkillUrl(iconId), img => tile.IconSource = img, ct);
                    }

                    skills.Add(tile);
                }
            }
            SkillBarList.ItemsSource = skills;
            SkillBarStatusText.Text = skills.Count > 0 ? $"共 {skills.Count} 个主动技能" : "导入暗黑核构筑后自动显示 6 格技能图标栏";

            var actual = _snapshotService.GetSnapshotCopy().ManualSections;

            var matrixCards = BuildD2CoreSkillMatrixCards(_activeD2CoreVariant, equippedIds, ct);
            SkillMatrixList.ItemsSource = matrixCards;
            SkillsMatrixEmptyText.Visibility = matrixCards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            SkillsMatrixCountBadge.Text = matrixCards.Count > 0 ? $"{matrixCards.Count} 项技能" : "0 项";

            RenderParagonWorkspace(preset, actual.Paragon, ct);
            RenderWarPlanWorkspace(actual.WarPlans, ct);
        }

        private async Task AttachAssetAsync(string category, string key, string url, Action<BitmapImage> onReady, CancellationToken ct)
        {
            var img = await D2CoreAssetCache.LoadAsync(category, key, url, ct);
            if (ct.IsCancellationRequested || img == null)
                return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (!ct.IsCancellationRequested)
                    onReady(img);
            });
        }

        private void VariantSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressVariantEvent || VariantList.SelectedItem is not VariantDirectoryItem item)
                return;
            if (_affixManager == null || _settingsManager == null || _snapshotService == null)
                return;

            SaveSections();
            if (_activeD2CoreBuild != null && _buildsManagerD2Core != null)
            {
                bool exists = _affixManager.AffixPresets.Any(p =>
                    string.Equals(p.Name, item.PresetName, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                    _buildsManagerD2Core.CreatePresetFromD2CoreBuild(_activeD2CoreBuild, item.VariantOriginalName, item.PresetName);
            }

            _settingsManager.Settings.SelectedAffixPreset = item.PresetName;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(item.PresetName);
            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = item.PresetName
            }));
            RefreshAll();
            ShowFeedback($"已切换阶段：{item.DisplayName}");
        }

        private void PresetSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressPresetEvent || BuildPresetCombo.SelectedItem is not AffixPreset preset)
                return;
            if (_settingsManager == null || _snapshotService == null)
                return;

            SaveSections();
            _settingsManager.Settings.SelectedAffixPreset = preset.Name;
            _settingsManager.SaveSettings();
            _snapshotService.SetTargetPreset(preset.Name);
            WeakReferenceMessenger.Default.Send(new AffixPresetChangedMessage(new AffixPresetChangedMessageParams
            {
                PresetName = preset.Name
            }));
            RenderStudio();
        }

        private void ProfileSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressProfileEvent || _snapshotService == null || ProfileCombo.SelectedItem is not string profile)
                return;
            SaveSections();
            _snapshotService.SwitchProfile(profile);
            BindProfiles();
            BindPresets();
            RenderStudio();
            ShowFeedback($"已切换角色档案：{profile}");
        }

        private async void NewProfileClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService == null) return;
            var owner = Window.GetWindow(this) as MetroWindow;
            if (owner == null) return;

            string? name = await owner.ShowInputAsync("新建角色档案", "请输入角色名称（如：S16 跳跳狼 / 电球巫师）：");
            if (string.IsNullOrWhiteSpace(name))
                return;

            SaveSections();
            string created = _snapshotService.CreateProfile(name);
            BindProfiles();
            BindPresets();
            RenderStudio();
            ShowFeedback($"已新建角色档案：{created}");
        }

        private async void DeleteProfileClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService == null) return;
            string current = _snapshotService.ActiveProfileName;
            if (string.Equals(current, CharacterSnapshotService.DefaultProfileName, StringComparison.OrdinalIgnoreCase))
                return;

            var owner = Window.GetWindow(this) as MetroWindow;
            if (owner != null)
            {
                var confirm = await owner.ShowMessageAsync("删除角色档案？",
                    $"将删除档案「{current}」及其保存的装备记录并切回默认角色。",
                    MessageDialogStyle.AffirmativeAndNegative, UiMotion.CreateDestructiveConfirmation("删除", "取消"));
                if (confirm != MessageDialogResult.Affirmative)
                    return;
            }

            _snapshotService.DeleteProfile(current);
            BindProfiles();
            BindPresets();
            RenderStudio();
            ShowFeedback($"已删除角色档案：{current}");
        }

        private void SlotSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = SlotList.SelectedItem as StudioSlotRow;
            RenderInlineSlotBar(selected);
            _suppressDrawerSlotEvent = true;
            try
            {
                if (!ReferenceEquals(DrawerSlotList.SelectedItem, selected))
                    DrawerSlotList.SelectedItem = selected;
            }
            finally
            {
                _suppressDrawerSlotEvent = false;
            }
        }

        private void ToggleCaptureClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService == null) return;
            if (!_snapshotService.IsCapturing)
                WeakReferenceMessenger.Default.Send(new ToggleOverlayMessage(new ToggleOverlayMessageParams { IsEnabled = true }));
            _snapshotService.IsCapturing = !_snapshotService.IsCapturing;
            UpdateCaptureUi();
        }

        private void OnCaptureStateChanged(object? sender, bool capturing) => Dispatcher.InvokeAsync(UpdateCaptureUi);

        private void OnSectionsChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => RenderSkillsAndSecondaryTabs(BuildPresetCombo.SelectedItem as AffixPreset, CancellationToken.None));

        private void OnSnapshotChanged(object? sender, EquippedItemSnapshot? updatedItem)
        {
            Dispatcher.InvokeAsync(() =>
            {
                UpdateCaptureUi();
                RenderPaperdollAndDiagnostics(BuildPresetCombo.SelectedItem as AffixPreset, _artCts?.Token ?? CancellationToken.None);
                if (updatedItem != null)
                {
                    string slotName = CharacterSnapshotService.GetSlotDisplayName(updatedItem.SlotKey, IsChineseUi);
                    ShowFeedback($"已自动录入：{slotName}（{updatedItem.Affixes.Count} 条词缀）");
                }
            });
        }

        private void UpdateCaptureUi()
        {
            if (_snapshotService == null) return;
            int count = _snapshotService.Snapshot.Slots.Count;
            if (_snapshotService.IsCapturing)
            {
                CaptureToggleButton.Content = "停止录制";
                CaptureStatusBadge.Text = $"● 录制中 · 已采 {count} 件（按 C 悬停）";
                CaptureStatusBadge.Foreground = ResolveBrush("UiStatusSuccess", Brushes.LightGreen);
            }
            else
            {
                CaptureToggleButton.Content = "录制装备";
                CaptureStatusBadge.Text = $"离线就绪 · 已存 {count} 件装备";
                CaptureStatusBadge.Foreground = GoldAccentBrush;
            }
        }

        private void SaveSection(object sender, KeyboardFocusChangedEventArgs e) => SaveSections();

        private void SaveSections()
        {
        }

        private void OpenAdvisorClick(object sender, RoutedEventArgs e)
        {
            SaveSections();
            if (Application.Current.MainWindow?.DataContext is ViewModels.MainWindowViewModel main)
                main.ToggleQuickHud(BuildPresetCombo.SelectedItem as AffixPreset);
        }

        private void CopyReportClick(object sender, RoutedEventArgs e)
        {
            if (_currentReport == null) return;
            try
            {
                Clipboard.SetText(_currentReport.FormatTextReport(IsChineseUi));
                ShowFeedback("已复制装备诊断报告到剪贴板");
            }
            catch
            {
                // Ignore clipboard contention
            }
        }

        private void OpenSnapshotFileClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService == null) return;
            try
            {
                _snapshotService.Save();
                string fullPath = Path.GetFullPath(_snapshotService.SnapshotFilePath);
                if (File.Exists(fullPath))
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{fullPath}\"") { UseShellExecute = true });
            }
            catch
            {
                // Ignore explorer launch errors
            }
        }

        private async void ClearSnapshotClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService == null) return;
            if (Window.GetWindow(this) is MetroWindow owner)
            {
                var result = await owner.ShowMessageAsync("清空当前角色快照？", "将移除全部已录装备与手填备注，目标构筑方案保留。",
                    MessageDialogStyle.AffirmativeAndNegative, UiMotion.CreateDestructiveConfirmation("清空", "取消"));
                if (result != MessageDialogResult.Affirmative) return;
            }

            _snapshotService.Clear();
            RenderStudio();
            ShowFeedback("已清空当前角色装备快照");
        }

        private void RemoveSelectedSlotClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService != null && SlotList.SelectedItem is StudioSlotRow row)
                _snapshotService.RemoveSlot(row.Report.SlotKey);
        }

        private void LockSlotClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService != null && SlotList.SelectedItem is StudioSlotRow row && _snapshotService.ToggleSlotLock(row.Report.SlotKey))
            {
                bool locked = _snapshotService.GetSnapshotCopy().Slots.TryGetValue(row.Report.SlotKey, out var s) && s.IsLocked;
                ShowFeedback(locked ? $"已锁定 {row.SlotDisplayName}（自动录制不会覆盖）" : $"已解锁 {row.SlotDisplayName}");
            }
        }

        private void SwapRingsClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotService != null && _snapshotService.SwapRingSlots())
                ShowFeedback("已互换戒指 1 与戒指 2 槽位");
        }

        private void OpenSlotEnchantClick(object sender, RoutedEventArgs e)
        {
            if (_affixManager == null) return;
            string? slotType = (SlotList.SelectedItem as StudioSlotRow)?.Report.BaseItemType;
            var win = new EnchantPoolWindow(_affixManager, slotType) { Owner = Window.GetWindow(this) };
            win.Show();
        }

        private void AffixValueKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && sender is TextBox tb)
            {
                CommitAffixValue(tb);
                e.Handled = true;
            }
        }

        private void AffixValueLostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb) CommitAffixValue(tb);
        }

        private void CommitAffixValue(TextBox tb)
        {
            if (_snapshotService == null || SlotList.SelectedItem is not StudioSlotRow row || tb.Tag is not int index)
                return;
            if (!double.TryParse(tb.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                return;
            if (_snapshotService.UpdateAffixValue(row.Report.SlotKey, index, val))
                ShowFeedback($"已手动修正 {row.SlotDisplayName} 词缀数值为 {val:0.###}");
        }

        private void OpenChecklistSubTabClick(object sender, RoutedEventArgs e) => StudioTabs.SelectedItem = ChecklistTab;
        private void OpenParagonSubTabClick(object sender, RoutedEventArgs e) => StudioTabs.SelectedItem = ParagonTab;

        private void ShowFeedback(string message)
        {
            ActionFeedbackText.Text = message;
            ActionFeedbackText.Visibility = Visibility.Visible;
        }

        private ItemRarityTier ResolveSlotRarity(SlotDiagnosticReport slot, D2CoreBuildVariantGearJson? d2Gear)
        {
            if (slot.EquippedItem != null)
            {
                string raw = slot.EquippedItem.ItemRarity ?? string.Empty;
                if (raw.Contains("mythic", StringComparison.OrdinalIgnoreCase) || raw.Contains("神话", StringComparison.OrdinalIgnoreCase)
                    || IsMythicUnique(slot.EquippedItem.AspectOrUniqueId, slot.EquippedItem.AspectOrUniqueName))
                    return ItemRarityTier.Mythic;
                if (slot.EquippedItem.IsUnique || raw.Contains("unique", StringComparison.OrdinalIgnoreCase))
                    return ItemRarityTier.Unique;
                return ItemRarityTier.Legendary;
            }

            if (d2Gear != null)
            {
                if (d2Gear.Mythic == true) return ItemRarityTier.Mythic;
                if (d2Gear.Type.Equals("uniqueItem", StringComparison.OrdinalIgnoreCase))
                    return IsMythicUnique(d2Gear.Key, d2Gear.Name) ? ItemRarityTier.Mythic : ItemRarityTier.Unique;
                if (d2Gear.Type.Equals("legendary", StringComparison.OrdinalIgnoreCase))
                    return ItemRarityTier.Legendary;
            }

            if (!string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName))
            {
                if (IsMythicUnique(null, slot.ExpectedAspectOrUniqueName)) return ItemRarityTier.Mythic;
                bool isUnique = !string.IsNullOrWhiteSpace(slot.TargetBossName)
                    || (_affixManager?.Uniques.Any(u =>
                        string.Equals(u.Name, slot.ExpectedAspectOrUniqueName, StringComparison.OrdinalIgnoreCase)) ?? false);
                return isUnique ? ItemRarityTier.Unique : ItemRarityTier.Legendary;
            }

            return !string.IsNullOrWhiteSpace(slot.TargetBossName) ? ItemRarityTier.Unique : ItemRarityTier.Empty;
        }

        private bool IsMythicUnique(string? id, string? name) =>
            _affixManager?.Uniques.Any(u => u.MagicType == 4 &&
                ((!string.IsNullOrWhiteSpace(id) && (string.Equals(u.IdName, id, StringComparison.OrdinalIgnoreCase) || string.Equals(u.IdNameItem, id, StringComparison.OrdinalIgnoreCase)))
                 || (!string.IsNullOrWhiteSpace(name) && string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)))) ?? false;

        private string ResolveSlotDisplayTitle(SlotDiagnosticReport slot, D2CoreBuildVariantGearJson? d2Gear)
        {
            if (slot.EquippedItem != null)
            {
                if (!string.IsNullOrWhiteSpace(slot.EquippedItem.AspectOrUniqueName))
                    return slot.EquippedItem.AspectOrUniqueName;
                string? first = slot.EquippedItem.Affixes.FirstOrDefault()?.DisplayName;
                return !string.IsNullOrWhiteSpace(first) ? first : slot.SlotDisplayName;
            }
            if (d2Gear != null && !string.IsNullOrWhiteSpace(d2Gear.Name))
                return d2Gear.Name;
            return !string.IsNullOrWhiteSpace(slot.ExpectedAspectOrUniqueName)
                ? slot.ExpectedAspectOrUniqueName
                : "未录入";
        }

        private static string ResolveCompactStatusLine(SlotDiagnosticReport slot, D2CoreBuildVariantGearJson? d2Gear)
        {
            if (slot.EquippedItem != null)
            {
                string st = slot.EquippedItem.IsPartial ? "部分·待核对" : slot.StatusLabel;
                return slot.EquippedItem.ItemPower > 0 ? $"{st} · IP {slot.EquippedItem.ItemPower}" : $"{st} · {slot.MatchFractionText}";
            }
            if (d2Gear?.Core == true)
                return slot.TargetAffixCount > 0 ? $"核心 · 缺 {slot.TargetAffixCount} 词缀" : "核心";
            return slot.TargetAffixCount > 0 ? $"缺 {slot.TargetAffixCount} 词缀" : "待录入";
        }

        private string ResolveRuneTitle(string fullId, string rawKey)
        {
            string? name = _affixManager?.GetRuneName(fullId);
            if (!string.IsNullOrWhiteSpace(name)) return name;
            return rawKey.Replace("Item_Rune_Condition_", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("Item_Rune_Effect_", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("Rune_Condition_", "", StringComparison.OrdinalIgnoreCase)
                         .Replace("Rune_Effect_", "", StringComparison.OrdinalIgnoreCase)
                         .Replace('_', ' ');
        }

        private string ResolveGlyphName(string rawGlyph)
        {
            if (string.IsNullOrWhiteSpace(rawGlyph) || _affixManager == null) return "未嵌雕文";
            string localized = rawGlyph.Contains("ParagonGlyph_", StringComparison.OrdinalIgnoreCase)
                ? _affixManager.GetParagonGlyphLocalisationByNumber(rawGlyph)
                : _affixManager.GetParagonGlyphLocalisation(rawGlyph);
            return string.IsNullOrWhiteSpace(localized) ? rawGlyph : localized;
        }

        private string FormatCharmName(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "空槽";
            if (key.Contains("HellfireTorch", StringComparison.OrdinalIgnoreCase)) return "地狱火炬";
            if (key.StartsWith("Talisman_Charm_Unique_", StringComparison.OrdinalIgnoreCase) && _affixManager != null)
            {
                string uid = key["Talisman_Charm_Unique_".Length..];
                var u = _affixManager.Uniques.FirstOrDefault(x =>
                    x.IdNameItem.Contains(uid, StringComparison.OrdinalIgnoreCase) || x.IdNameItemActor.Equals(uid, StringComparison.OrdinalIgnoreCase));
                if (u != null && !string.IsNullOrWhiteSpace(u.Name)) return u.Name;
            }
            if (key.Contains("Talisman_Seal_Mythic", StringComparison.OrdinalIgnoreCase))
            {
                var num = Regex.Match(key, @"(\d+)$");
                return num.Success ? $"神话封印 {num.Groups[1].Value}" : "神话封印";
            }
            var setMatch = Regex.Match(key, @"Talisman_Charm_Set_[A-Za-z]+_(\d+)_(\d+)", RegexOptions.IgnoreCase);
            if (setMatch.Success)
                return $"套装 {setMatch.Groups[1].Value}·{int.Parse(setMatch.Groups[2].Value, CultureInfo.InvariantCulture)}";

            return BuildSectionFormatter.FormatCharms(key);
        }

        private static string ExtractSetGroupLabel(string key)
        {
            var m = Regex.Match(key, @"Set_([A-Za-z0-9]+_\d+)", RegexOptions.IgnoreCase);
            return m.Success ? $"套装 {m.Groups[1].Value}" : "护身符套装";
        }

        private static string FormatSkillKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "技能";
            string stripped = BuildSectionFormatter.FormatSkills(key);
            return Regex.Replace(stripped, @"^\[[^\]]+\]\s*", "");
        }

        private static string ExtractJsonStringOrNumber(JsonElement el, string prop)
        {
            if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(prop, out var val))
                return string.Empty;
            return ExtractJsonStringOrNumber(val);
        }

        private static string ExtractJsonStringOrNumber(JsonElement val) => val.ValueKind switch
        {
            JsonValueKind.String => val.GetString() ?? string.Empty,
            JsonValueKind.Number => val.GetRawText(),
            _ => string.Empty
        };

        private static string ShortenLabel(string text, int maxChars) =>
            text.Length <= maxChars ? text : text[..(maxChars - 1)] + "…";

        private static (string Label, Brush Brush) GetCharmQualityVisual(string quality) => quality.ToUpperInvariant() switch
        {
            "MYTHIC" => ("神话暗金", MythicAccentBrush),
            "UNIQUE" => ("暗金", GoldAccentBrush),
            "SET" => ("套装神符", SetAccentBrush),
            "LEGENDARY" => ("传奇", LegendaryAccentBrush),
            _ => ("稀有", InfoAccentBrush)
        };

        private static ClassVisualInfo DetectClassFromCharKey(string charKey) => charKey.ToLowerInvariant() switch
        {
            "barbarian" or "barb" => new("Barbarian", "barb", "野蛮人"),
            "druid" => new("Druid", "druid", "德鲁伊"),
            "necromancer" or "necro" => new("Necromancer", "necro", "死灵"),
            "rogue" => new("Rogue", "rogue", "游侠"),
            "spiritborn" => new("Spiritborn", "spiritborn", "灵巫"),
            "paladin" or "paladin2" => new("Paladin2", "paladin", "圣骑士"),
            "warlock" => new("Warlock", "warlock", "术士"),
            _ => new("Sorcerer", "sorc", "巫师")
        };

        private static string? MapD2CoreItemType(string itemType) => itemType switch
        {
            "Helm" => "helm",
            "ChestArmor" => "chest",
            "Gloves" => "gloves",
            "Legs" => "pants",
            "Boots" => "boots",
            "Amulet" => "amulet",
            "Ring" => "ring1",
            "DruidOffhand" or "Focus" or "Shield" => "offhand",
            "Bow" or "Crossbow2H" => "ranged",
            _ when !string.IsNullOrWhiteSpace(itemType) => "weapon",
            _ => null
        };

        private static (int Row, int Col, bool IsRight) AllocateGridCell(string slotKey, bool[,] occupied)
        {
            if (PreferredPlacements.TryGetValue(slotKey, out var pref) && !occupied[pref.Row, pref.Col])
            {
                occupied[pref.Row, pref.Col] = true;
                return pref;
            }

            foreach (int col in new[] { 2, 0 })
            {
                for (int row = 0; row < 6; row++)
                {
                    if (!occupied[row, col])
                    {
                        occupied[row, col] = true;
                        return (row, col, col == 2);
                    }
                }
            }
            return (0, 2, true);
        }

        private static string GetSlotIconUri(string slotKey)
        {
            string name = slotKey switch
            {
                "helm" => "head", "chest" => "torso", "gloves" => "hands", "pants" => "legs",
                "boots" => "feet", "amulet" => "neck", "ring1" or "ring2" => "ring",
                "ranged" => "ranged", "offhand" => "offhand", _ => "mainhand"
            };
            return $"pack://application:,,,/D4Companion;component/Images/{name}_icon.png";
        }

        private List<SkillMatrixCard> BuildD2CoreSkillMatrixCards(
            D2CoreBuildDataVariantJson? variant,
            HashSet<string> equippedIds,
            CancellationToken ct)
        {
            var cards = new List<SkillMatrixCard>();
            if (variant == null || variant.Skill.ValueKind != JsonValueKind.Object)
                return cards;

            var groups = new Dictionary<string, (int MainRank, List<(string ModId, int Rank)> Mods)>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in variant.Skill.EnumerateObject())
            {
                int rank = prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetInt32() : 1;
                if (rank <= 0) continue;

                string[] parts = prop.Name.Split('_', 2);
                string skillId = parts[0];
                if (!groups.TryGetValue(skillId, out var entry))
                {
                    entry = (0, new List<(string, int)>());
                    groups[skillId] = entry;
                }

                if (parts.Length == 1)
                    groups[skillId] = (rank, entry.Mods);
                else
                    entry.Mods.Add((parts[1], rank));
            }

            var ordered = groups
                .Select(kv => new
                {
                    Id = kv.Key,
                    kv.Value.MainRank,
                    kv.Value.Mods,
                    Info = D2CoreCatalogCache.TryGetSkillById(kv.Key),
                    IsEquipped = equippedIds.Contains(kv.Key)
                })
                .OrderByDescending(x => x.IsEquipped)
                .ThenByDescending(x => x.Info?.IsActive == true)
                .ThenByDescending(x => x.MainRank)
                .ThenByDescending(x => x.Mods.Count)
                .ToList();

            foreach (var item in ordered)
            {
                string name = !string.IsNullOrWhiteSpace(item.Info?.Name) ? item.Info.Name : $"技能 #{item.Id}";
                bool isActive = item.Info?.IsActive == true;
                int displayRank = item.MainRank > 0 ? item.MainRank : Math.Max(1, item.Mods.FirstOrDefault().Rank);
                string catText = !string.IsNullOrWhiteSpace(item.Info?.PrimaryCategory) ? item.Info.PrimaryCategory : (isActive ? "主动" : "被动");

                string roleTag = item.IsEquipped ? $"装备中 · {catText}" : (isActive ? $"触发/附魔 · {catText}" : $"被动 · {catText}");
                Brush roleBrush = item.IsEquipped ? Crit2Brush : (isActive ? InfoAccentBrush : ActiveGreenTextBrush);
                Brush cardBorderBrush = item.IsEquipped ? GoldAccentBrush : NeutralBadgeBorderBrush;

                string fullDesc = item.Info != null ? item.Info.GetRankedDescription(displayRank) : string.Empty;
                string shortSummary = string.IsNullOrWhiteSpace(fullDesc)
                    ? $"已配置 {item.Mods.Count} 个分支"
                    : fullDesc.Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? fullDesc;

                var pills = new List<SkillModPillItem>();
                var fullTipMods = new List<string>();
                foreach (var (modId, mRank) in item.Mods)
                {
                    if (item.Info != null && item.Info.ModsByIdOrEngName.TryGetValue(modId, out var mInfo))
                    {
                        bool major = mInfo.IsMajorVariant;
                        pills.Add(new SkillModPillItem(
                            mInfo.Name,
                            major ? $"★ {mInfo.Name}" : mInfo.Name,
                            string.IsNullOrWhiteSpace(mInfo.Desc) ? $"等级 ×{mRank}" : mInfo.Desc,
                            major ? MajorModBgBrush : MinorModBgBrush,
                            major ? MajorModBorderBrush : MinorModBorderBrush,
                            major ? MajorModTextBrush : MinorModTextBrush));
                        fullTipMods.Add(string.IsNullOrWhiteSpace(mInfo.Desc)
                            ? $"• 【{mInfo.Name}】×{mRank}"
                            : $"• 【{mInfo.Name}】×{mRank}：{mInfo.Desc}");
                    }
                    else
                    {
                        pills.Add(new SkillModPillItem(
                            $"分支 #{modId}", $"#{modId}", $"等级 ×{mRank}",
                            MinorModBgBrush, MinorModBorderBrush, MinorModTextBrush));
                    }
                }

                string tooltipBody = string.Join("\n\n", new[]
                {
                    fullDesc,
                    fullTipMods.Count > 0 ? "已选分支：\n" + string.Join("\n", fullTipMods) : string.Empty
                }.Where(s => !string.IsNullOrWhiteSpace(s)));

                var card = new SkillMatrixCard(
                    name, $"×{displayRank}", roleTag, roleBrush, cardBorderBrush,
                    shortSummary, tooltipBody, pills);

                string? iconId = item.Info?.Icon;
                if (!string.IsNullOrWhiteSpace(iconId))
                {
                    var cached = D2CoreAssetCache.TryLoadCached("skill", iconId);
                    if (cached != null) card.IconSource = cached;
                    else _ = AttachAssetAsync("skill", iconId, D2CoreAssetCache.GetSkillUrl(iconId), img => card.IconSource = img, ct);
                }

                cards.Add(card);
            }

            return cards;
        }

        private void RenderParagonWorkspace(AffixPreset? preset, string manualNotes, CancellationToken ct)
        {
            var items = new List<ParagonWorkspaceBoardItem>();
            int totalNodes = 0;

            if (_activeD2CoreVariant != null && _activeD2CoreVariant.Paragon.Count > 0)
            {
                foreach (var (boardKey, boardData) in _activeD2CoreVariant.Paragon.OrderBy(kv => kv.Value.Index))
                {
                    var catBoard = D2CoreCatalogCache.TryGetParagonBoard(_currentClassInfo.D2CoreKey, boardKey);
                    string boardName = !string.IsNullOrWhiteSpace(catBoard?.Name)
                        ? catBoard.Name
                        : (_affixManager?.GetParagonBoardLocalisation(boardKey) ?? boardKey);

                    string glyphKey = boardData.Glyph?.Values.FirstOrDefault() ?? string.Empty;
                    int rank = boardData.GlyphRank?.Values.FirstOrDefault() ?? 0;
                    var catGlyph = D2CoreCatalogCache.TryGetParagonGlyph(_currentClassInfo.D2CoreKey, glyphKey);
                    string glyphName = !string.IsNullOrWhiteSpace(catGlyph?.Name) ? catGlyph.Name : ResolveGlyphName(glyphKey);

                    int cnt = boardData.Data.Count;
                    totalNodes += cnt;
                    string glyphShort = string.IsNullOrWhiteSpace(glyphKey)
                        ? "无雕文"
                        : (rank > 0 ? $"{glyphName} Lv.{rank}" : glyphName);
                    string detailBody = BuildGlyphFullDescription(catGlyph, boardName, cnt, rank);

                    var item = new ParagonWorkspaceBoardItem(
                        boardKey,
                        $"#{boardData.Index + 1} {boardName}",
                        glyphName,
                        glyphShort,
                        $"{cnt} 点",
                        rank,
                        glyphKey,
                        boardData.Rotate,
                        boardData.Data,
                        detailBody);

                    if (!string.IsNullOrWhiteSpace(catGlyph?.Icon))
                    {
                        var cached = D2CoreAssetCache.TryLoadCached("glyph", catGlyph.Icon);
                        if (cached != null) item.GlyphIconSource = cached;
                        else _ = AttachAssetAsync("glyph", catGlyph.Icon, D2CoreAssetCache.GetGlyphIconUrl(catGlyph.Icon), img => item.GlyphIconSource = img, ct);
                    }

                    items.Add(item);
                }
            }
            else if (preset != null && preset.ParagonBoardsList.Count > 0)
            {
                var boards = preset.ParagonBoardsList.SelectMany(g => g).ToList();
                for (int i = 0; i < boards.Count; i++)
                {
                    var b = boards[i];
                    int cnt = b.Nodes.Count(n => n);
                    totalNodes += cnt;
                    string glyphName = string.IsNullOrWhiteSpace(b.Glyph) ? "未嵌雕文" : b.Glyph;
                    items.Add(new ParagonWorkspaceBoardItem(
                        b.Name, $"#{i + 1} {b.Name}", glyphName, glyphName,
                        $"{cnt} 点", 0, string.Empty, 0, Array.Empty<string>(),
                        $"属于「{b.Name}」巅峰盘，已配置 {cnt} 个激活节点。"));
                }
            }

            ParagonTotalPointsBadge.Text = $"总计 {totalNodes} 点";
            _suppressParagonBoardEvent = true;
            try
            {
                ParagonVisualBoardList.ItemsSource = items;
                ParagonVisualBoardList.SelectedItem = items.FirstOrDefault();
            }
            finally
            {
                _suppressParagonBoardEvent = false;
            }

            _focusedParagonCoord = null;
            DisplaySelectedParagonBoard(ParagonVisualBoardList.SelectedItem as ParagonWorkspaceBoardItem);
        }

        private void ParagonVisualBoardSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressParagonBoardEvent) return;
            _focusedParagonCoord = null;
            DisplaySelectedParagonBoard(ParagonVisualBoardList.SelectedItem as ParagonWorkspaceBoardItem);
        }

        private void ParagonKeyNodeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressParagonKeyNodeEvent || _selectedParagonBoard == null) return;
            if (ParagonKeyNodesList.SelectedItem is ParagonKeyNodeItem kn)
            {
                _focusedParagonCoord = (kn.Row, kn.Col);
                DrawParagonBoardCanvas(_selectedParagonBoard);
            }
        }

        private void DisplaySelectedParagonBoard(ParagonWorkspaceBoardItem? board)
        {
            _selectedParagonBoard = board;
            ParagonBoardCanvas.Children.Clear();
            if (board == null)
            {
                ParagonCanvasEmptyHint.Visibility = Visibility.Visible;
                ParagonCanvasTitle.Text = "21×21 巅峰路线星盘";
                ParagonRotationHighlightPill.Text = "无数据";
                ParagonGlyphDetailTitle.Text = "雕文详情";
                ParagonGlyphDetailRank.Text = string.Empty;
                ParagonGlyphDetailBody.Text = "导入或选择巅峰盘后在此查看雕文详细加成。";
                ParagonEntranceSummary.Text = string.Empty;
                ParagonKeyNodesList.ItemsSource = null;
                ParagonDetailGlyphImage.Source = null;
                ParagonDetailGlyphFallback.Visibility = Visibility.Visible;
                return;
            }

            ParagonCanvasEmptyHint.Visibility = Visibility.Collapsed;
            ParagonRotationHighlightPill.Text = board.RotateInstruction;
            ParagonCanvasTitle.Text = $"{board.DisplayHeader}（{board.NodeCountTag}）";
            ParagonGlyphDetailTitle.Text = string.IsNullOrWhiteSpace(board.GlyphKey) ? "未镶嵌雕文" : board.GlyphName;
            ParagonGlyphDetailRank.Text = board.GlyphRank > 0 ? $"Lv.{board.GlyphRank}/150" : string.Empty;
            ParagonGlyphDetailBody.Text = board.GlyphDetailBody;

            ParagonDetailGlyphImage.Source = board.GlyphIconSource;
            ParagonDetailGlyphFallback.Visibility = board.GlyphIconSource == null ? Visibility.Visible : Visibility.Collapsed;

            DrawParagonBoardCanvas(board);
        }

        private void DrawParagonBoardCanvas(ParagonWorkspaceBoardItem board)
        {
            ParagonBoardCanvas.Children.Clear();
            const int gridSize = 21;
            const double step = 22.0; // 21 * 22 = 462
            var boardDef = D2CoreCatalogCache.TryGetParagonBoard(_currentClassInfo.D2CoreKey, board.BoardKey);
            int rot = ((board.Rotate % 4) + 4) % 4;

            static (int R, int C) RotateCoord(int r, int c, int size, int steps) => steps switch
            {
                1 => (c, size - 1 - r),
                2 => (size - 1 - r, size - 1 - c),
                3 => (size - 1 - c, r),
                _ => (r, c)
            };

            // Layer 1: Clean 21x21 Diablo IV board gridlines
            var gridLineBrush = FreezeBrush("#1A1820");
            for (int i = 0; i <= gridSize; i++)
            {
                double p = i * step;
                ParagonBoardCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = p, Y1 = 0, X2 = p, Y2 = gridSize * step, Stroke = gridLineBrush, StrokeThickness = 0.7 });
                ParagonBoardCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = 0, Y1 = p, X2 = gridSize * step, Y2 = p, Stroke = gridLineBrush, StrokeThickness = 0.7 });
            }

            // Parse active node entries ("row_col_nodeKey") and determine whether coords need rotation
            var rawActive = new List<(int R, int C, string Key)>();
            foreach (string entry in board.ActiveData)
            {
                string[] parts = entry.Split('_', 3);
                if (parts.Length >= 3 && int.TryParse(parts[0], out int r) && int.TryParse(parts[1], out int c))
                    rawActive.Add((r, c, parts[2]));
            }

            bool rotateActiveCoords = false;
            if (rot != 0 && boardDef != null && boardDef.Rows.Count >= gridSize && rawActive.Count > 0)
            {
                int matchRaw = 0;
                foreach (var (r, c, key) in rawActive.Take(12))
                {
                    if (r >= 0 && r < boardDef.Rows.Count && c >= 0 && c < boardDef.Rows[r].Length
                        && string.Equals(boardDef.Rows[r][c], key, StringComparison.OrdinalIgnoreCase))
                        matchRaw++;
                }
                rotateActiveCoords = matchRaw > 0;
            }

            var activeMap = new Dictionary<(int R, int C), string>();
            foreach (var (r, c, key) in rawActive)
            {
                var (fr, fc) = rotateActiveCoords ? RotateCoord(r, c, gridSize, rot) : (r, c);
                if (fr >= 0 && fr < gridSize && fc >= 0 && fc < gridSize)
                    activeMap[(fr, fc)] = key;
            }

            var cellKeyMap = new Dictionary<(int R, int C), string>();
            if (boardDef != null)
            {
                for (int r = 0; r < boardDef.Rows.Count && r < gridSize; r++)
                {
                    string[] cols = boardDef.Rows[r];
                    for (int c = 0; c < cols.Length && c < gridSize; c++)
                    {
                        string nk = cols[c];
                        if (string.IsNullOrWhiteSpace(nk)) continue;
                        var (fr, fc) = RotateCoord(r, c, gridSize, rot);
                        cellKeyMap[(fr, fc)] = nk;
                    }
                }
            }
            foreach (var kv in activeMap)
                cellKeyMap.TryAdd(kv.Key, kv.Value);

            // Locate Glyph Socket for D4 4-tile rounded radius overlay
            (int R, int C)? socketCoord = null;
            foreach (var kv in cellKeyMap)
            {
                if (kv.Value.Contains("Socket", StringComparison.OrdinalIgnoreCase))
                {
                    socketCoord = kv.Key;
                    break;
                }
            }

            // Layer 2: Glyph Radiation Zone Highlight (Diablo IV Rank 46+ radius = max(|dr|,|dc|) <= 4 && |dr|+|dc| <= 6)
            if (socketCoord.HasValue && !string.IsNullOrWhiteSpace(board.GlyphKey))
            {
                var (sr, sc) = socketCoord.Value;
                var zoneFill = FreezeBrush("#1BE04F5F");
                var zoneBorder = FreezeBrush("#55E04F5F");
                for (int dr = -4; dr <= 4; dr++)
                {
                    for (int dc = -4; dc <= 4; dc++)
                    {
                        if (Math.Abs(dr) + Math.Abs(dc) > 6) continue;
                        int nr = sr + dr;
                        int nc = sc + dc;
                        if (nr < 0 || nr >= gridSize || nc < 0 || nc >= gridSize) continue;

                        var cellHighlight = new Border
                        {
                            Width = step,
                            Height = step,
                            Background = zoneFill,
                            BorderBrush = zoneBorder,
                            BorderThickness = new Thickness(0.35),
                            IsHitTestVisible = false
                        };
                        Canvas.SetLeft(cellHighlight, nc * step);
                        Canvas.SetTop(cellHighlight, nr * step);
                        ParagonBoardCanvas.Children.Add(cellHighlight);
                    }
                }
            }

            // Layer 3: Golden connected path lines between active nodes
            var linkBrush = FreezeBrush("#DFB054");
            foreach (var (r, c) in activeMap.Keys)
            {
                double x1 = c * step + step * 0.5;
                double y1 = r * step + step * 0.5;
                foreach (var (nr, nc) in new[] { (r, c + 1), (r + 1, c) })
                {
                    if (!activeMap.ContainsKey((nr, nc))) continue;
                    ParagonBoardCanvas.Children.Add(new System.Windows.Shapes.Line
                    {
                        X1 = x1, Y1 = y1,
                        X2 = nc * step + step * 0.5, Y2 = nr * step + step * 0.5,
                        Stroke = linkBrush,
                        StrokeThickness = 2.4,
                        Opacity = 0.92
                    });
                }
            }

            // Layer 4: Draw all 21x21 nodes + collect Key Nodes checklist & direct callouts
            var keyNodes = new List<ParagonKeyNodeItem>();
            var callouts = new List<(int R, int C, string Text, Brush Color)>();
            var gateDirections = new List<string>();

            foreach (var ((r, c), nodeKey) in cellKeyMap)
            {
                bool isActive = activeMap.ContainsKey((r, c));
                bool isSocket = nodeKey.Contains("Socket", StringComparison.OrdinalIgnoreCase);
                bool isStart = nodeKey.StartsWith("StartNode", StringComparison.OrdinalIgnoreCase);
                bool isGate = nodeKey.Contains("Gate", StringComparison.OrdinalIgnoreCase);

                var nodeDef = D2CoreCatalogCache.TryGetParagonNode(_currentClassInfo.D2CoreKey, nodeKey);
                int rarity = nodeDef?.Rarity ?? 0;

                Brush fillBrush;
                double radius;
                if (isSocket) { fillBrush = FreezeBrush("#E04F5F"); radius = 19; }
                else if (isStart) { fillBrush = FreezeBrush("#F4EFE6"); radius = 15; }
                else if (rarity >= 4) { fillBrush = FreezeBrush("#FF7B1A"); radius = 17; }
                else if (rarity == 3) { fillBrush = FreezeBrush("#FFCA3A"); radius = 13.5; }
                else if (rarity == 2) { fillBrush = FreezeBrush("#4DA3FF"); radius = 11.5; }
                else if (isGate) { fillBrush = FreezeBrush("#7FE378"); radius = 13.5; }
                else { fillBrush = FreezeBrush("#B8B2A6"); radius = 9.8; }

                Brush strokeBrush = isSocket
                    ? FreezeBrush("#FFCC33")
                    : (isActive ? FreezeBrush("#FFF2C2") : FreezeBrush("#2F2B34"));
                double strokeThickness = isSocket ? 2.0 : (isActive ? 1.7 : 0.8);
                double opacity = isActive ? 1.0 : (isSocket || rarity >= 3 || isGate ? 0.58 : 0.22);

                UIElement nodeVisual;
                if (isSocket && board.GlyphIconSource != null)
                {
                    var gBorder = new Border
                    {
                        Width = 21, Height = 21, CornerRadius = new CornerRadius(10.5),
                        Background = FreezeBrush("#3B1418"), BorderBrush = FreezeBrush("#FFCC33"),
                        BorderThickness = new Thickness(1.8), Opacity = opacity, Cursor = Cursors.Hand,
                        ClipToBounds = true,
                        Child = new Image { Source = board.GlyphIconSource, Stretch = Stretch.UniformToFill, Margin = new Thickness(1) }
                    };
                    nodeVisual = gBorder;
                    radius = 21;
                }
                else
                {
                    nodeVisual = new Border
                    {
                        Width = radius, Height = radius,
                        CornerRadius = new CornerRadius(isSocket || rarity >= 3 || isStart ? radius * 0.5 : (isGate ? 3 : 2.5)),
                        Background = fillBrush, BorderBrush = strokeBrush,
                        BorderThickness = new Thickness(strokeThickness), Opacity = opacity, Cursor = Cursors.Hand
                    };
                }

                string title = FormatParagonNodeTitle(nodeKey, nodeDef, isSocket, isStart, isGate, board.GlyphName);
                string desc = !string.IsNullOrWhiteSpace(nodeDef?.Desc) ? nodeDef.Desc : (isSocket ? board.GlyphDetailBody : nodeKey);
                string statusText = isActive ? "✓ 本方案已点亮" : "未点亮节点";

                var tipPanel = new StackPanel();
                tipPanel.Children.Add(new TextBlock { Text = title, Foreground = fillBrush, FontSize = 13, FontWeight = FontWeights.Bold });
                tipPanel.Children.Add(new TextBlock { Text = statusText, Foreground = isActive ? FreezeBrush("#7CE86A") : FreezeBrush("#8E8880"), FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });
                tipPanel.Children.Add(new TextBlock { Text = desc, Foreground = FreezeBrush("#E3E0D9"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 });

                if (nodeVisual is FrameworkElement fe)
                {
                    fe.ToolTip = new ToolTip
                    {
                        Background = FreezeBrush("#121115"), BorderBrush = FreezeBrush("#BD9B4E"),
                        BorderThickness = new Thickness(1), Padding = new Thickness(10, 8, 10, 8), Content = tipPanel
                    };
                }

                Canvas.SetLeft(nodeVisual, c * step + (step - radius) * 0.5);
                Canvas.SetTop(nodeVisual, r * step + (step - radius) * 0.5);
                ParagonBoardCanvas.Children.Add(nodeVisual);

                // Track Key Nodes & Direct Canvas Callouts
                if (isActive && (rarity >= 3 || isSocket || isGate))
                {
                    string summary = desc.Replace('\n', ' ');
                    if (summary.Length > 34) summary = summary[..33] + "…";
                    string kindTag = isSocket ? "雕文" : (rarity >= 4 ? "传奇" : (rarity == 3 ? "稀有" : "关口"));
                    keyNodes.Add(new ParagonKeyNodeItem(r, c, title, kindTag, summary, desc, fillBrush));

                    if (rarity >= 4)
                        callouts.Add((r, c, $"★ {title}", FreezeBrush("#FF9D47")));
                    else if (isSocket && !string.IsNullOrWhiteSpace(board.GlyphName))
                        callouts.Add((r, c, board.GlyphName, FreezeBrush("#FFCC4D")));
                    else if (isGate)
                    {
                        string edgeDir = r <= 1 ? "上" : (r >= 19 ? "下" : (c <= 1 ? "左" : "右"));
                        gateDirections.Add(edgeDir);
                        callouts.Add((r, c, $"{edgeDir}口", FreezeBrush("#8FE889")));
                    }
                }
            }

            // Layer 5: Direct text callouts on Canvas + focused node ring
            foreach (var (r, c, label, color) in callouts)
            {
                var pill = new Border
                {
                    Background = FreezeBrush("#D9100F14"),
                    BorderBrush = color,
                    BorderThickness = new Thickness(0.8),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 0.5, 4, 0.5),
                    IsHitTestVisible = false,
                    Child = new TextBlock { Text = label, Foreground = color, FontSize = 9.5, FontWeight = FontWeights.Bold }
                };
                double lx = Math.Clamp(c * step + 14, 2, gridSize * step - 68);
                double ly = Math.Clamp(r * step - 13, 2, gridSize * step - 18);
                Canvas.SetLeft(pill, lx);
                Canvas.SetTop(pill, ly);
                ParagonBoardCanvas.Children.Add(pill);
            }

            if (_focusedParagonCoord.HasValue)
            {
                var (fr, fc) = _focusedParagonCoord.Value;
                var focusRing = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
                    BorderBrush = FreezeBrush("#52D9FF"), BorderThickness = new Thickness(2.2),
                    IsHitTestVisible = false
                };
                Canvas.SetLeft(focusRing, fc * step + (step - 24) * 0.5);
                Canvas.SetTop(focusRing, fr * step + (step - 24) * 0.5);
                ParagonBoardCanvas.Children.Add(focusRing);
            }

            ParagonEntranceSummary.Text = gateDirections.Count > 0
                ? $"连通方向：{string.Join(" ↔ ", gateDirections.Distinct())} 关口"
                : "起始基础盘";

            _suppressParagonKeyNodeEvent = true;
            try
            {
                ParagonKeyNodesList.ItemsSource = keyNodes
                    .OrderBy(k => k.Tag == "传奇" ? 0 : (k.Tag == "雕文" ? 1 : (k.Tag == "稀有" ? 2 : 3)))
                    .ToList();
            }
            finally
            {
                _suppressParagonKeyNodeEvent = false;
            }
        }

        private static string FormatParagonNodeTitle(
            string nodeKey,
            CatalogParagonNodeDef? def,
            bool isSocket,
            bool isStart,
            bool isGate,
            string glyphName)
        {
            if (isSocket) return string.IsNullOrWhiteSpace(glyphName) ? "雕文插槽" : $"雕文槽 · {glyphName}";
            if (isStart) return "起始节点";
            if (isGate) return "连接关口";
            if (def != null && !string.IsNullOrWhiteSpace(def.Name) && !def.Name.StartsWith("Generic_", StringComparison.Ordinal))
                return def.Name;
            if (nodeKey.Contains("Int", StringComparison.OrdinalIgnoreCase)) return "智力节点";
            if (nodeKey.Contains("Str", StringComparison.OrdinalIgnoreCase)) return "力量节点";
            if (nodeKey.Contains("Dex", StringComparison.OrdinalIgnoreCase)) return "敏捷节点";
            if (nodeKey.Contains("Will", StringComparison.OrdinalIgnoreCase)) return "意力节点";
            return def?.Name ?? nodeKey;
        }

        private void RenderWarPlanWorkspace(string manualNotes, CancellationToken ct)
        {
            D2CoreBuildDataVariantJson? sourceVariant = null;
            bool isFallbackPeer = false;

            if (_activeD2CoreVariant != null && HasAllocatedWarPlan(_activeD2CoreVariant.WarPlan))
            {
                sourceVariant = _activeD2CoreVariant;
            }
            else if (_activeD2CoreBuild != null)
            {
                sourceVariant = _activeD2CoreBuild.Data.Variants.FirstOrDefault(v => HasAllocatedWarPlan(v.WarPlan));
                isFallbackPeer = sourceVariant != null;
            }

            if (isFallbackPeer && _activeD2CoreBuild != null)
            {
                var peers = _activeD2CoreBuild.Data.Variants
                    .Where(v => HasAllocatedWarPlan(v.WarPlan))
                    .Select(v => new WarPlanPeerSourceItem($"参考：{v.Name}", v))
                    .ToList();
                WarPlanFallbackBanner.Visibility = Visibility.Visible;
                WarPlanSourceText.Text = "当前变体作者未填战争计划，已关联同构筑参考方案：";
                _suppressWarPlanPeerEvent = true;
                try
                {
                    WarPlanPeerVariantCombo.ItemsSource = peers;
                    WarPlanPeerVariantCombo.SelectedItem = peers.FirstOrDefault(p => ReferenceEquals(p.Variant, sourceVariant)) ?? peers.FirstOrDefault();
                }
                finally
                {
                    _suppressWarPlanPeerEvent = false;
                }
            }
            else
            {
                WarPlanFallbackBanner.Visibility = Visibility.Collapsed;
            }

            PopulateWarPlanTreeList(sourceVariant, ct);
        }

        private void WarPlanPeerVariantSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressWarPlanPeerEvent || WarPlanPeerVariantCombo.SelectedItem is not WarPlanPeerSourceItem peer)
                return;
            PopulateWarPlanTreeList(peer.Variant, _artCts?.Token ?? CancellationToken.None);
        }

        private void PopulateWarPlanTreeList(D2CoreBuildDataVariantJson? variant, CancellationToken ct)
        {
            var allTrees = D2CoreCatalogCache.GetAllWarPlanTrees();
            var navItems = new List<WarPlanTreeNavItem>(allTrees.Count);
            int totalAllocated = 0;

            foreach (var tree in allTrees)
            {
                var allocMap = new Dictionary<int, int>();
                int sum = 0;
                if (variant != null && variant.WarPlan.ValueKind == JsonValueKind.Object
                    && variant.WarPlan.TryGetProperty(tree.Key, out var treeObj) && treeObj.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in treeObj.EnumerateObject())
                    {
                        int rank = prop.Value.ValueKind == JsonValueKind.Number ? prop.Value.GetInt32() : 0;
                        if (rank > 0 && int.TryParse(prop.Name, out int nodeId))
                        {
                            allocMap[nodeId] = rank;
                            sum += rank;
                        }
                    }
                }
                totalAllocated += sum;

                var nav = new WarPlanTreeNavItem(tree, sum, allocMap);
                if (!string.IsNullOrWhiteSpace(tree.Icon))
                {
                    var cached = D2CoreAssetCache.TryLoadCached("warplan", tree.Icon);
                    if (cached != null) nav.IconSource = cached;
                    else _ = AttachAssetAsync("warplan", tree.Icon, D2CoreAssetCache.GetWarPlanIconUrl(tree.Icon), img => nav.IconSource = img, ct);
                }
                navItems.Add(nav);
            }

            WarPlanTotalBadge.Text = $"总计 {totalAllocated} 点";
            _suppressWarPlanTreeEvent = true;
            try
            {
                WarPlanTreeList.ItemsSource = navItems;
                WarPlanTreeList.SelectedItem = navItems.FirstOrDefault(n => n.AllocatedPoints > 0) ?? navItems.FirstOrDefault();
            }
            finally
            {
                _suppressWarPlanTreeEvent = false;
            }

            DisplaySelectedWarPlanTree(WarPlanTreeList.SelectedItem as WarPlanTreeNavItem, ct);
        }

        private void WarPlanTreeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressWarPlanTreeEvent) return;
            DisplaySelectedWarPlanTree(WarPlanTreeList.SelectedItem as WarPlanTreeNavItem, _artCts?.Token ?? CancellationToken.None);
        }

        private void DisplaySelectedWarPlanTree(WarPlanTreeNavItem? item, CancellationToken ct)
        {
            WarPlanTreeCanvas.Children.Clear();
            if (item == null)
            {
                WarPlanCanvasEmptyHint.Visibility = Visibility.Visible;
                WarPlanSelectedTreeTitle.Text = "战争计划天赋树";
                WarPlanSelectedPointsText.Text = "0/0 点";
                WarPlanSelectedSummaryText.Text = "尚未加载战争计划静态目录。";
                return;
            }

            WarPlanCanvasEmptyHint.Visibility = Visibility.Collapsed;
            WarPlanSelectedTreeTitle.Text = item.Name;
            WarPlanSelectedPointsText.Text = item.Tree.MaxPoints > 0
                ? $"已投入 {item.AllocatedPoints} / {item.Tree.MaxPoints} 点"
                : $"已投入 {item.AllocatedPoints} 点";

            var allocatedNames = item.Tree.Nodes
                .Where(n => !n.IsRoot && item.AllocatedNodes.TryGetValue(n.Id, out int rk) && rk > 0)
                .Select(n => $"{n.Name}×{item.AllocatedNodes[n.Id]}")
                .ToList();
            WarPlanSelectedSummaryText.Text = allocatedNames.Count > 0
                ? $"已点节点：{string.Join(" · ", allocatedNames)}"
                : "本方案在此玩法树暂未分配点数（可悬停上方任意节点预览效果）。";

            DrawWarPlanTreeCanvas(item, ct);
        }

        private void DrawWarPlanTreeCanvas(WarPlanTreeNavItem item, CancellationToken ct)
        {
            const double canvasW = 820;
            const double canvasH = 450;
            const double padX = 70;
            const double padTop = 38;
            const double padBottom = 64;

            var nodes = item.Tree.Nodes;
            if (nodes.Count == 0) return;

            double minX = nodes.Min(n => n.X);
            double maxX = nodes.Max(n => n.X);
            double minY = nodes.Min(n => n.Y);
            double maxY = nodes.Max(n => n.Y);
            double spanX = Math.Max(1.0, maxX - minX);
            double spanY = Math.Max(1.0, maxY - minY);

            Point MapPoint(CatalogWarPlanNodeInfo n)
            {
                double x = padX + (n.X - minX) / spanX * (canvasW - padX * 2);
                // Put smaller Y (root hubs sit at y = -1200) toward bottom so tree branches grow upward cleanly like D4
                double y = (canvasH - padBottom) - (n.Y - minY) / spanY * (canvasH - padTop - padBottom);
                return new Point(x, y);
            }

            var coords = nodes.Select(MapPoint).ToArray();
            bool IsAllocatedNode(CatalogWarPlanNodeInfo n) => item.AllocatedNodes.TryGetValue(n.Id, out int rk) && rk > 0;
            bool IsNodeActive(CatalogWarPlanNodeInfo n) => n.IsRoot || IsAllocatedNode(n);

            // A joint hub is active if it connects to any allocated non-root node (or transitively reaches one)
            var activeJointIndices = new HashSet<int>();
            foreach (var edge in item.Tree.Connections)
            {
                if (edge.Node1Index < 0 || edge.Node1Index >= nodes.Count || edge.Node2Index < 0 || edge.Node2Index >= nodes.Count)
                    continue;
                var n1 = nodes[edge.Node1Index];
                var n2 = nodes[edge.Node2Index];
                if (n1.IsJoint && IsAllocatedNode(n2)) activeJointIndices.Add(n1.Index);
                if (n2.IsJoint && IsAllocatedNode(n1)) activeJointIndices.Add(n2.Index);
            }

            bool IsHubOrActive(CatalogWarPlanNodeInfo n) => IsNodeActive(n) || (n.IsJoint && activeJointIndices.Contains(n.Index));

            // 1. Edges
            var activeEdgeBrush = FreezeBrush("#E2AA45");
            var dimEdgeBrush = FreezeBrush("#34313C");
            foreach (var edge in item.Tree.Connections)
            {
                if (edge.Node1Index < 0 || edge.Node1Index >= nodes.Count || edge.Node2Index < 0 || edge.Node2Index >= nodes.Count)
                    continue;
                bool activeEdge = IsHubOrActive(nodes[edge.Node1Index]) && IsHubOrActive(nodes[edge.Node2Index]);
                WarPlanTreeCanvas.Children.Add(new System.Windows.Shapes.Line
                {
                    X1 = coords[edge.Node1Index].X, Y1 = coords[edge.Node1Index].Y,
                    X2 = coords[edge.Node2Index].X, Y2 = coords[edge.Node2Index].Y,
                    Stroke = activeEdge ? activeEdgeBrush : dimEdgeBrush,
                    StrokeThickness = activeEdge ? 2.5 : 1.3,
                    Opacity = activeEdge ? 0.92 : 0.72
                });
            }

            // 2. Nodes with real cached D4 warplan icons & rich rank tooltips (render joint hubs as rotated diamonds)
            for (int i = 0; i < nodes.Count; i++)
            {
                var node = nodes[i];
                var pt = coords[i];
                if (node.IsJoint)
                {
                    bool jointActive = activeJointIndices.Contains(node.Index);
                    const double jSize = 12;
                    var diamond = new Border
                    {
                        Width = jSize,
                        Height = jSize,
                        CornerRadius = new CornerRadius(2),
                        Background = FreezeBrush(jointActive ? "#D9A84E" : "#25232B"),
                        BorderBrush = FreezeBrush(jointActive ? "#FFF0B8" : "#44404E"),
                        BorderThickness = new Thickness(1.2),
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = new RotateTransform(45),
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(diamond, pt.X - jSize * 0.5);
                    Canvas.SetTop(diamond, pt.Y - jSize * 0.5);
                    WarPlanTreeCanvas.Children.Add(diamond);
                    continue;
                }

                int rank = item.AllocatedNodes.TryGetValue(node.Id, out int rVal) ? rVal : 0;
                bool active = IsNodeActive(node);
                double size = node.IsRoot ? 44 : 36;

                var img = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(3) };
                if (!string.IsNullOrWhiteSpace(node.Icon))
                {
                    var cached = D2CoreAssetCache.TryLoadCached("warplan", node.Icon);
                    if (cached != null) img.Source = cached;
                    else _ = AttachAssetAsync("warplan", node.Icon, D2CoreAssetCache.GetWarPlanIconUrl(node.Icon), loaded => img.Source = loaded, ct);
                }

                var nodeGrid = new Grid();
                nodeGrid.Children.Add(img);
                if (!node.IsRoot)
                {
                    nodeGrid.Children.Add(new Border
                    {
                        Background = FreezeBrush(rank > 0 ? "#E61B160C" : "#CC121114"),
                        BorderBrush = FreezeBrush(rank > 0 ? "#D9A84E" : "#3E3B45"),
                        BorderThickness = new Thickness(0.9),
                        CornerRadius = new CornerRadius(2),
                        Padding = new Thickness(3.5, 0, 3.5, 0),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, -3, -3),
                        Child = new TextBlock
                        {
                            Text = $"{rank}/{node.MaxRanks}",
                            Foreground = FreezeBrush(rank > 0 ? "#FFCC4D" : "#8E8880"),
                            FontSize = 9.5,
                            FontWeight = FontWeights.Bold
                        }
                    });
                }

                var border = new Border
                {
                    Width = size,
                    Height = size,
                    CornerRadius = new CornerRadius(node.IsRoot ? size * 0.5 : 6),
                    Background = FreezeBrush(active ? "#251E12" : "#151419"),
                    BorderBrush = FreezeBrush(node.IsRoot ? "#BD9B4E" : (rank > 0 ? "#FFCC4D" : "#3D3A45")),
                    BorderThickness = new Thickness(node.IsRoot || rank > 0 ? 1.8 : 1.1),
                    Opacity = active ? 1.0 : 0.42,
                    Cursor = Cursors.Hand,
                    Child = nodeGrid
                };

                // Tooltip with rank-by-rank Chinese details
                var tipPanel = new StackPanel();
                tipPanel.Children.Add(new TextBlock
                {
                    Text = node.IsRoot ? $"{item.Name}（起点根部）" : node.Name,
                    Foreground = FreezeBrush("#FFCC4D"),
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold
                });
                if (!node.IsRoot)
                {
                    tipPanel.Children.Add(new TextBlock
                    {
                        Text = $"当前加点：{rank} / {node.MaxRanks}",
                        Foreground = FreezeBrush(rank > 0 ? "#8BE695" : "#9E978E"),
                        FontSize = 11,
                        Margin = new Thickness(0, 2, 0, 5)
                    });
                    if (node.DescByRank.Count > 0)
                    {
                        int showIdx = rank > 0 ? Math.Clamp(rank - 1, 0, node.DescByRank.Count - 1) : 0;
                        tipPanel.Children.Add(new TextBlock
                        {
                            Text = node.DescByRank[showIdx],
                            Foreground = FreezeBrush("#E6E0D6"),
                            FontSize = 11.5,
                            TextWrapping = TextWrapping.Wrap,
                            MaxWidth = 270
                        });
                        if (node.DescByRank.Count > 1 && showIdx < node.DescByRank.Count - 1)
                        {
                            tipPanel.Children.Add(new TextBlock
                            {
                                Text = $"满级 ({node.MaxRanks} 点)：{node.DescByRank[^1]}",
                                Foreground = FreezeBrush("#D9B166"),
                                FontSize = 11,
                                TextWrapping = TextWrapping.Wrap,
                                MaxWidth = 270,
                                Margin = new Thickness(0, 5, 0, 0)
                            });
                        }
                    }
                }
                border.ToolTip = new ToolTip
                {
                    Background = FreezeBrush("#121115"),
                    BorderBrush = FreezeBrush("#BD9B4E"),
                    BorderThickness = new Thickness(1.2),
                    Padding = new Thickness(11, 8, 11, 8),
                    Content = tipPanel
                };

                Canvas.SetLeft(border, pt.X - size * 0.5);
                Canvas.SetTop(border, pt.Y - size * 0.5);
                WarPlanTreeCanvas.Children.Add(border);

                string labelText = node.IsRoot ? item.Name : ShortenLabel(node.Name, 7);
                if (!string.IsNullOrWhiteSpace(labelText))
                {
                    var label = new Border
                    {
                        Background = FreezeBrush("#BF0C0B0F"),
                        CornerRadius = new CornerRadius(2),
                        Padding = new Thickness(3, 0, 3, 0),
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = labelText,
                            Foreground = FreezeBrush(active ? "#F2ECE1" : "#7F7972"),
                            FontSize = 10,
                            FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                        }
                    };
                    Canvas.SetLeft(label, pt.X - Math.Min(36, labelText.Length * 5.2));
                    Canvas.SetTop(label, pt.Y + size * 0.5 + 3);
                    WarPlanTreeCanvas.Children.Add(label);
                }
            }
        }

        private static bool HasAllocatedWarPlan(JsonElement wp) =>
            wp.ValueKind == JsonValueKind.Object && wp.EnumerateObject().Any(p => p.Value.ValueKind == JsonValueKind.Object && p.Value.EnumerateObject().Any());

        private void RenderGuideTab()
        {
            var variantGuides = new List<GuideCardItem>();
            if (_activeD2CoreVariant?.GuideSections != null)
            {
                foreach (var sec in _activeD2CoreVariant.GuideSections)
                {
                    if (string.IsNullOrWhiteSpace(sec.Content)) continue;
                    string title = !string.IsNullOrWhiteSpace(sec.Title) ? sec.Title : $"{_activeD2CoreVariant.Name} · 变体说明";
                    variantGuides.Add(new GuideCardItem(title, sec.Content));
                }
            }

            VariantGuideList.ItemsSource = variantGuides;
            VariantGuideEmptyText.Visibility = variantGuides.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            VariantGuideCountBadge.Text = variantGuides.Count > 0 ? $"{variantGuides.Count} 篇说明" : string.Empty;

            var buildGuides = new List<GuideCardItem>();
            var globalSections = _activeD2CoreBuild?.Data.PublishedGuide?.Sections
                ?? _activeD2CoreBuild?.Data.Guide?.Sections;
            if (globalSections != null)
            {
                foreach (var sec in globalSections)
                {
                    if (string.IsNullOrWhiteSpace(sec.Content)) continue;
                    string title = !string.IsNullOrWhiteSpace(sec.Title) ? sec.Title : "构筑说明";
                    buildGuides.Add(new GuideCardItem(title, sec.Content));
                }
            }
            else if (!string.IsNullOrWhiteSpace(_activeD2CoreBuild?.Data.Description))
            {
                buildGuides.Add(new GuideCardItem("构筑简介", _activeD2CoreBuild.Data.Description));
            }

            BuildGuideList.ItemsSource = buildGuides;
            BuildGuideEmptyText.Visibility = buildGuides.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            BuildGuideCountBadge.Text = buildGuides.Count > 0 ? $"{buildGuides.Count} 篇总览" : string.Empty;
        }

        private void GuideRichTextBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled || sender is not DependencyObject dep) return;
            e.Handled = true;
            var args = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = sender
            };
            var parent = VisualTreeHelper.GetParent(dep);
            while (parent != null && parent is not ScrollViewer)
                parent = VisualTreeHelper.GetParent(parent);
            if (parent is UIElement target)
                target.RaiseEvent(args);
        }

        private static List<TargetSectionCard> BuildSkillCards(string? rawSkills)
        {
            string formatted = BuildSectionFormatter.FormatSkills(rawSkills);
            if (string.IsNullOrWhiteSpace(formatted)) return [];

            var active = new List<string>();
            int numericNodeCount = 0;
            var passiveText = new List<string>();
            foreach (string line in formatted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("被动/分支：", StringComparison.Ordinal))
                {
                    var tokens = line["被动/分支：".Length..].Split(" · ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    foreach (var tok in tokens)
                    {
                        if (Regex.IsMatch(tok, @"^[\d\s×]+$"))
                            numericNodeCount++;
                        else
                            passiveText.Add(tok);
                    }
                }
                else if (Regex.IsMatch(line, @"^[\d\s×]+$"))
                {
                    numericNodeCount++;
                }
                else
                {
                    active.Add(line);
                }
            }

            var cards = new List<TargetSectionCard>();
            if (active.Count > 0)
                cards.Add(new TargetSectionCard("主动技能加点清单", $"{active.Count} 项", string.Join("\n", active), LegendaryAccentBrush, TitleInkBrush));
            if (passiveText.Count > 0 || numericNodeCount > 0)
            {
                string body = passiveText.Count > 0
                    ? string.Join(" · ", passiveText) + (numericNodeCount > 0 ? $"\n（另含 {numericNodeCount} 处天赋树连线节点）" : string.Empty)
                    : $"方案已记录 {numericNodeCount} 处技能树被动/分支节点配置。";
                cards.Add(new TargetSectionCard("关键被动与天赋树节点", $"{passiveText.Count + numericNodeCount} 项", body, InfoAccentBrush, TitleInkBrush));
            }
            return cards;
        }

        private static List<TargetSectionCard> BuildParagonCards(AffixPreset? preset)
        {
            if (preset == null || preset.ParagonBoardsList.Count == 0) return [];
            var boards = preset.ParagonBoardsList.SelectMany(group => group).ToList();
            return boards.Select((b, i) => new TargetSectionCard(
                $"#{i + 1} {b.Name}",
                string.IsNullOrWhiteSpace(b.Glyph) ? "未镶嵌雕文" : b.Glyph,
                $"已分配 {b.Nodes.Count(a => a)} 个巅峰节点",
                !string.IsNullOrWhiteSpace(b.Glyph) ? MythicAccentBrush : GoldAccentBrush,
                TitleInkBrush)).ToList();
        }

        private static List<TargetSectionCard> BuildWarPlanCards(string? rawWarPlans)
        {
            string formatted = BuildSectionFormatter.FormatWarPlans(rawWarPlans);
            if (string.IsNullOrWhiteSpace(formatted)) return [];

            var cards = new List<TargetSectionCard>();
            foreach (string line in formatted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = line.IndexOf('：');
                if (sep > 0)
                {
                    string treeTitle = line[..sep].Trim();
                    string nodes = line[(sep + 1)..].Trim();
                    int count = nodes.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Length;
                    cards.Add(new TargetSectionCard(treeTitle, $"{count} 节点", nodes, WarPlanAccentBrush, TitleInkBrush));
                }
                else
                {
                    cards.Add(new TargetSectionCard(line, "战争计划", string.Empty, WarPlanAccentBrush, TitleInkBrush));
                }
            }
            return cards;
        }

        private Brush ResolveStatusBrush(SlotUpgradeStatus status) => status switch
        {
            SlotUpgradeStatus.Solid => ResolveBrush("UiStatusSuccess", Brushes.LightGreen),
            SlotUpgradeStatus.NeedsEnchant => ResolveBrush("UiStatusInfo", Brushes.SkyBlue),
            SlotUpgradeStatus.NeedsUniqueOrAspect => ResolveBrush("UiStatusWarning", Brushes.Goldenrod),
            SlotUpgradeStatus.CriticalGap => ResolveBrush("UiError", Brushes.IndianRed),
            _ => ResolveBrush("UiMuted", Brushes.Gray)
        };

        private Brush ResolveBrush(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

        private static RarityPalette GetRarityPalette(ItemRarityTier tier) => tier switch
        {
            ItemRarityTier.Mythic => MythicPalette,
            ItemRarityTier.Unique => UniquePalette,
            ItemRarityTier.Legendary => LegendaryPalette,
            _ => EmptyPalette
        };

        private static RarityPalette CreatePalette(string tierLabel, string titleHex, string borderHex, string topHex, string midHex, string bottomHex)
        {
            var frame = new LinearGradientBrush(new GradientStopCollection
            {
                new((Color)ColorConverter.ConvertFromString(topHex), 0.0),
                new((Color)ColorConverter.ConvertFromString(midHex), 0.55),
                new((Color)ColorConverter.ConvertFromString(bottomHex), 1.0)
            }, new Point(0, 0), new Point(0, 1));
            frame.Freeze();

            return new RarityPalette(tierLabel, frame, FreezeBrush(borderHex), FreezeBrush(titleHex));
        }

        private static SolidColorBrush FreezeBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
