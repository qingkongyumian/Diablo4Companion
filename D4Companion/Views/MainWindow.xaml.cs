using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Services;
using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace D4Companion.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow
    {
        private ItemComparisonWindow? _comparisonWindow;
        private BossPartyTrackerWindow? _partyTrackerWindow;
        private ParagonOverlayWindow? _paragonOverlayWindow;
        private RunewordCraftWindow? _runewordCraftWindow;
        private CharacterSnapshotWindow? _snapshotWindow;
        private EnchantPoolWindow? _enchantPoolWindow;
        private FarmingTelemetryWindow? _telemetryWindow;

        public MainWindow()
        {
            // Only set DataContext when not in Design-mode
            if (!DesignerProperties.GetIsInDesignMode(this))
            {
                DataContext = App.Current.Services.GetRequiredService<MainWindowViewModel>();
            }

            InitializeComponent();
            WindowIconHelper.Attach(this);
            ApplyDialogMotion();
            SystemParameters.StaticPropertyChanged += UpdateDialogMotion;
        }

        protected override void OnClosed(EventArgs e)
        {
            SystemParameters.StaticPropertyChanged -= UpdateDialogMotion;
            _partyTrackerWindow?.Close();
            _paragonOverlayWindow?.Close();
            base.OnClosed(e);
        }

        private void UpdateDialogMotion(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
                ApplyDialogMotion();
        }

        private void ApplyDialogMotion()
        {
            MetroDialogOptions.AnimateShow = SystemParameters.ClientAreaAnimation;
            MetroDialogOptions.AnimateHide = SystemParameters.ClientAreaAnimation;
        }

        private void NavRailToggleClick(object sender, RoutedEventArgs args)
        {
            bool collapse = !string.Equals(MainSections.Tag as string, "Collapsed", StringComparison.Ordinal);
            MainSections.Tag = collapse ? "Collapsed" : "Expanded";
            BottomWorldDock.Visibility = collapse ? Visibility.Collapsed : Visibility.Visible;
            NavRailToggleIcon.Kind = collapse
                ? MahApps.Metro.IconPacks.PackIconMaterialKind.Menu
                : MahApps.Metro.IconPacks.PackIconMaterialKind.MenuOpen;
        }

        private void OpenAppMenu(object sender, RoutedEventArgs args)
        {
            if (sender is Button { ContextMenu: { } menu } button)
            {
                menu.PlacementTarget = button;
                menu.IsOpen = true;
            }
        }

        public void NavigateToBuildStudio()
        {
            MainSections.SelectedItem = BuildStudioSection;
            BuildStudioSection.Focus();
        }

        public void NavigateToAffixWorkbench()
        {
            MainSections.SelectedItem = AffixWorkbenchSection;
            AffixWorkbenchSection.Focus();
        }

        private void OpenSettings(object sender, RoutedEventArgs args)
        {
            MainSections.SelectedItem = SettingsSection;
            SettingsSection.Focus();
        }

        public void OpenCharacterSnapshot(object? sender = null, RoutedEventArgs? args = null)
        {
            ShowOwnedWindow(ref _snapshotWindow, () => new CharacterSnapshotWindow(
                App.Current.Services.GetRequiredService<CharacterSnapshotService>(),
                App.Current.Services.GetRequiredService<IAffixManager>(),
                App.Current.Services.GetRequiredService<ISettingsManager>()));
        }

        private void OpenEnchantPool(object? sender = null, RoutedEventArgs? args = null)
        {
            ShowOwnedWindow(ref _enchantPoolWindow, () => new EnchantPoolWindow(
                App.Current.Services.GetRequiredService<IAffixManager>()));
        }

        private void OpenFarmingTelemetry(object? sender = null, RoutedEventArgs? args = null)
        {
            ShowOwnedWindow(ref _telemetryWindow, () => new FarmingTelemetryWindow(
                App.Current.Services.GetRequiredService<FarmingTelemetryService>(),
                App.Current.Services.GetRequiredService<PerformanceMonitorService>(),
                App.Current.Services.GetRequiredService<OcrFeedbackRecorder>(),
                App.Current.Services.GetRequiredService<ISettingsManager>()));
        }

        private void ShowOwnedWindow<T>(ref T? windowField, Func<T> factory) where T : Window
        {
            if (windowField == null || !windowField.IsLoaded)
            {
                var created = factory();
                created.Owner = this;
                windowField = created;
                // Clear reference only if the field still points to this instance.
                created.Closed += (_, _) => _snapshotWindow = ReferenceEquals(_snapshotWindow, created) ? null : _snapshotWindow;
                created.Closed += (_, _) => _enchantPoolWindow = ReferenceEquals(_enchantPoolWindow, created) ? null : _enchantPoolWindow;
                created.Closed += (_, _) => _telemetryWindow = ReferenceEquals(_telemetryWindow, created) ? null : _telemetryWindow;
                created.Show();
                return;
            }

            if (windowField.WindowState == WindowState.Minimized)
                windowField.WindowState = WindowState.Normal;
            windowField.Activate();
        }

        public void OpenItemComparison(object? sender = null, RoutedEventArgs? args = null)
        {
            if (_comparisonWindow == null || !_comparisonWindow.IsLoaded)
            {
                var svc = App.Current.Services.GetRequiredService<ItemComparisonService>();
                var am = App.Current.Services.GetRequiredService<IAffixManager>();
                var sm = App.Current.Services.GetRequiredService<ISettingsManager>();
                _comparisonWindow = new ItemComparisonWindow(svc, am, sm) { Owner = this };
                _comparisonWindow.Closed += (_, _) => _comparisonWindow = null;
                _comparisonWindow.Show();
            }
            else
            {
                if (_comparisonWindow.WindowState == WindowState.Minimized) _comparisonWindow.WindowState = WindowState.Normal;
                _comparisonWindow.Activate();
            }
        }

        public void OpenBossPartyTracker(object? sender = null, RoutedEventArgs? args = null)
        {
            if (_partyTrackerWindow == null || !_partyTrackerWindow.IsLoaded)
            {
                var svc = App.Current.Services.GetRequiredService<BossPartyTrackerService>();
                _partyTrackerWindow = new BossPartyTrackerWindow(svc);
                _partyTrackerWindow.Closed += (_, _) => _partyTrackerWindow = null;
            }
            if (!_partyTrackerWindow.IsVisible) _partyTrackerWindow.Show();
            _partyTrackerWindow.Activate();
        }

        public void OpenParagonOverlay(object? sender = null, RoutedEventArgs? args = null)
        {
            if (_paragonOverlayWindow == null || !_paragonOverlayWindow.IsLoaded)
            {
                var svc = App.Current.Services.GetRequiredService<ParagonGuideService>();
                _paragonOverlayWindow = new ParagonOverlayWindow(svc);
                _paragonOverlayWindow.Closed += (_, _) => _paragonOverlayWindow = null;
            }
            if (!_paragonOverlayWindow.IsVisible) _paragonOverlayWindow.Show();
            _paragonOverlayWindow.Activate();
        }

        public void OpenRunewordCraft(object? sender = null, RoutedEventArgs? args = null)
        {
            if (_runewordCraftWindow == null || !_runewordCraftWindow.IsLoaded)
            {
                var svc = App.Current.Services.GetRequiredService<RunewordCraftAnalyzer>();
                var am = App.Current.Services.GetRequiredService<IAffixManager>();
                var sm = App.Current.Services.GetRequiredService<ISettingsManager>();
                _runewordCraftWindow = new RunewordCraftWindow(svc, am, sm) { Owner = this };
                _runewordCraftWindow.Closed += (_, _) => _runewordCraftWindow = null;
                _runewordCraftWindow.Show();
            }
            else
            {
                if (_runewordCraftWindow.WindowState == WindowState.Minimized) _runewordCraftWindow.WindowState = WindowState.Normal;
                _runewordCraftWindow.Activate();
            }
        }
    }
}
