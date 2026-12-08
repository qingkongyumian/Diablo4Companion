using CommunityToolkit.Mvvm.ComponentModel;
using D4Companion.Entities;
using D4Companion.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace D4Companion.ViewModels.Dialogs
{
    public class HotkeyConfigViewModel : ObservableObject
    {
        private const ModifierKeys SupportedModifiers = ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Windows;
        private readonly Func<Key, ModifierKeys, string?> _validate;
        private Key _selectedKey;
        private ModifierKeys _selectedModifiers;

        public HotkeyConfigViewModel(KeyBindingConfig config, Func<Key, ModifierKeys, string?> validate)
        {
            _validate = validate;
            _selectedKey = config.KeyGestureKey;
            _selectedModifiers = config.KeyGestureModifier;
        }

        public IReadOnlyList<Key> Keys { get; } = Enum.GetValues<Key>().Distinct().ToArray();
        public IReadOnlyList<ModifierKeys> Modifiers { get; } = Enumerable.Range(0, (int)SupportedModifiers + 1)
            .Select(value => (ModifierKeys)value).ToArray();

        public Key SelectedKey
        {
            get => _selectedKey;
            set
            {
                if (SetProperty(ref _selectedKey, value))
                    RefreshPreview();
            }
        }

        public ModifierKeys SelectedModifiers
        {
            get => _selectedModifiers;
            set
            {
                if (SetProperty(ref _selectedModifiers, value))
                    RefreshPreview();
            }
        }

        public string Gesture => FormatShortcut(SelectedKey, SelectedModifiers);
        public string? ValidationMessage => _validate(SelectedKey, SelectedModifiers);
        public bool CanApply => ValidationMessage == null;
        internal bool WasApplied { get; private set; }

        internal bool Apply()
        {
            WasApplied = CanApply;
            return WasApplied;
        }

        internal void Record(Key key, ModifierKeys modifiers)
        {
            _selectedKey = key;
            _selectedModifiers = modifiers;
            OnPropertyChanged(nameof(SelectedKey));
            OnPropertyChanged(nameof(SelectedModifiers));
            RefreshPreview();
        }

        internal static bool IsModifier(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

        internal static bool IsValidShortcut(Key key, ModifierKeys modifiers)
        {
            try
            {
                if (key == Key.None || IsModifier(key) || KeyInterop.VirtualKeyFromKey(key) == 0)
                    return false;

                _ = new KeyGesture(key, modifiers);
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
            {
                return false;
            }
        }

        internal static string FormatShortcut(Key key, ModifierKeys modifiers)
        {
            if (key == Key.None || !Enum.IsDefined(key) || (modifiers & ~SupportedModifiers) != 0)
                return TranslationSource.Instance["rsHotkeyUnassigned"];

            var mainKey = new KeyConverter().ConvertToInvariantString(key);
            return modifiers == ModifierKeys.None
                ? mainKey ?? key.ToString()
                : $"{new ModifierKeysConverter().ConvertToInvariantString(modifiers)}+{mainKey}";
        }

        private void RefreshPreview()
        {
            OnPropertyChanged(nameof(Gesture));
            OnPropertyChanged(nameof(ValidationMessage));
            OnPropertyChanged(nameof(CanApply));
        }
    }
}
