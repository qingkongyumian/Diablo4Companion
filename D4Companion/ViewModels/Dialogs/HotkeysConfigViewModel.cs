using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Entities;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Messages;
using D4Companion.Views;
using D4Companion.Views.Dialogs;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;

namespace D4Companion.ViewModels.Dialogs
{
    public class HotkeysConfigViewModel : ObservableObject
    {
        private readonly IDialogCoordinator _dialogCoordinator;
        private readonly ISettingsManager _settingsManager;
        private string? _notice;

        public HotkeysConfigViewModel()
        {
            _dialogCoordinator = App.Current.Services.GetRequiredService<IDialogCoordinator>();
            _settingsManager = App.Current.Services.GetRequiredService<ISettingsManager>();
            var settings = _settingsManager.Settings;

            Common =
            [
                Entry(settings.KeyBindingConfigToggleOverlay, "rsCapToggleOverlay", "rsTooltipToggleOverlay"),
                Entry(settings.KeyBindingConfigSwitchOverlay, "rsCapSwitchOverlay", "rsTooltipSwitchOverlay"),
                Entry(settings.KeyBindingConfigSwitchPreset, "rsCapSwitchPreset", "rsTooltipSwitchPreset"),
                Entry(settings.KeyBindingConfigQuickHud, "rsQuickHudTitle", "rsQuickHudHint"),
                Entry(settings.KeyBindingConfigToggleTuningPrismHints, "rsCapToggleTuningPrismHints", "rsTooltipTuningPrismHints"),
                Entry(settings.KeyBindingConfigLootGuide, "rsLootGuide", "rsHotkeyLootGuideHelp")
            ];
            Tools =
            [
                Entry(settings.KeyBindingConfigRecordOcrFeedback, "rsHotkeyRecordOcrFeedback", "rsHotkeyRecordOcrFeedbackHelp"),
                Entry(settings.KeyBindingConfigToggleController, "rsCapToggleController", "rsHotkeyControllerHelp"),
                Entry(settings.KeyBindingConfigTakeScreenshot, "rsCapTakeScreenshot", "rsTooltipTakeScreenshot"),
                Entry(settings.KeyBindingConfigToggleDebugLockScreencapture, "rsCapToggleDebugLockScreencapture", "rsTooltipToggleDebugLockScreencapture")
            ];

            EditCommand = new AsyncRelayCommand<HotkeyEntry>(EditAsync);

            HotkeyEntry Entry(KeyBindingConfig config, string title, string description) => new(config, title, description, SetEnabled);
        }

        public IReadOnlyList<HotkeyEntry> Common { get; }
        public IReadOnlyList<HotkeyEntry> Tools { get; }
        public ICommand EditCommand { get; }

        public string? Notice
        {
            get => _notice;
            private set => SetProperty(ref _notice, value);
        }

        private async Task EditAsync(HotkeyEntry? entry)
        {
            if (entry == null)
                return;

            Notice = null;
            var editor = new HotkeyConfigViewModel(entry.Config, (key, modifiers) => GetIssue(entry, key, modifiers));
            var dialog = UiMotion.CreateDialog(entry.Title, closeOnEscape: true);
            dialog.Content = new HotkeyConfigView { DataContext = editor };

            try
            {
                WeakReferenceMessenger.Default.Send(new UpdateHotkeysRequestMessage(isPaused: true));
                await _dialogCoordinator.ShowMetroDialogAsync(this, dialog);
                await dialog.WaitUntilUnloadedAsync();

                if (editor.WasApplied)
                {
                    entry.Config.KeyGestureKey = editor.SelectedKey;
                    entry.Config.KeyGestureModifier = editor.SelectedModifiers;
                    entry.Refresh();
                    _settingsManager.SaveSettings();
                }
            }
            finally
            {
                WeakReferenceMessenger.Default.Send(new UpdateHotkeysRequestMessage());
            }
        }

        private void SetEnabled(HotkeyEntry entry, bool enabled)
        {
            var config = entry.Config;
            Notice = enabled ? GetIssue(entry, config.KeyGestureKey, config.KeyGestureModifier) : null;
            if (Notice != null)
            {
                // Restore the checkmark after the two-way binding finishes writing.
                App.Current.Dispatcher.InvokeAsync(entry.Refresh, DispatcherPriority.DataBind);
                return;
            }

            config.IsEnabled = enabled;
            entry.Refresh();
            _settingsManager.SaveSettings();
            WeakReferenceMessenger.Default.Send(new UpdateHotkeysRequestMessage());
        }

        private string? GetIssue(HotkeyEntry current, Key key, ModifierKeys modifiers)
        {
            var text = TranslationSource.Instance;
            if (!HotkeyConfigViewModel.IsValidShortcut(key, modifiers))
                return text["rsHotkeyInvalid"];

            var conflict = Common.Concat(Tools).FirstOrDefault(entry =>
                entry != current && entry.IsEnabled && entry.Config.KeyGestureKey == key &&
                entry.Config.KeyGestureModifier == modifiers);
            return conflict == null ? null : string.Format(text["rsHotkeyConflict"], conflict.Title);
        }

        public sealed class HotkeyEntry(KeyBindingConfig config, string titleKey, string descriptionKey,
            System.Action<HotkeyEntry, bool> setEnabled) : ObservableObject
        {
            internal KeyBindingConfig Config { get; } = config;
            public string Title => TranslationSource.Instance[titleKey];
            public string Description => TranslationSource.Instance[descriptionKey];
            public bool IsEnabled
            {
                get => Config.IsEnabled;
                set
                {
                    if (value != Config.IsEnabled)
                        setEnabled(this, value);
                }
            }
            public string Gesture => HotkeyConfigViewModel.FormatShortcut(Config.KeyGestureKey, Config.KeyGestureModifier);

            internal void Refresh()
            {
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(Gesture));
            }
        }
    }
}
