using D4Companion.Constants;
using D4Companion.Interfaces;
using D4Companion.Localization;
using D4Companion.Services;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace D4Companion.Views
{
    public partial class EnchantPoolWindow
    {
        private readonly IAffixManager _affixManager;
        private readonly bool _isChinese;
        private bool _ready;

        public EnchantPoolWindow(IAffixManager affixManager, string? initialSlotKey = null)
        {
            _affixManager = affixManager;
            _isChinese = TranslationSource.Instance.CurrentCulture?.TwoLetterISOLanguageName == "zh";

            InitializeComponent();
            InitChoices(initialSlotKey);
            _ready = true;
            RefreshPools();
        }

        private static string Text(string key) => TranslationSource.Instance[key];

        private void InitChoices(string? initialSlotKey)
        {
            var slots = new List<ChoiceItem<string>>
            {
                new(ItemTypeConstants.Helm, Text("rsCapHelm")),
                new(ItemTypeConstants.Chest, Text("rsCapChest")),
                new(ItemTypeConstants.Gloves, Text("rsCapGloves")),
                new(ItemTypeConstants.Pants, Text("rsCapPants")),
                new(ItemTypeConstants.Boots, Text("rsCapBoots")),
                new(ItemTypeConstants.Amulet, Text("rsCapAmulet")),
                new(ItemTypeConstants.Ring, Text("rsCapRing")),
                new(ItemTypeConstants.Weapon, Text("rsCapWeapon")),
                new(ItemTypeConstants.Offhand, Text("rsCapOffhand"))
            };
            SlotCombo.ItemsSource = slots;
            int idx = !string.IsNullOrWhiteSpace(initialSlotKey)
                ? slots.FindIndex(s => string.Equals(s.Value, initialSlotKey, StringComparison.OrdinalIgnoreCase))
                : -1;
            SlotCombo.SelectedIndex = idx >= 0 ? idx : 5; // Amulet by default (highest enchant complexity)

            ClassCombo.ItemsSource = new List<ChoiceItem<int>>
            {
                new(-1, Text("rsAffixAllClasses")),
                new(0, Text("rsCapSorcerer")),
                new(2, Text("rsCapBarbarian")),
                new(1, Text("rsCapDruid")),
                new(4, Text("rsCapNecromancer")),
                new(3, Text("rsCapRogue")),
                new(5, Text("rsCapSpiritborn")),
                new(6, Text("rsCapPaladin")),
                new(7, Text("rsCapWarlock"))
            };
            ClassCombo.SelectedIndex = 0;
        }

        private void FilterChanged(object sender, RoutedEventArgs e)
        {
            if (_ready)
                RefreshPools();
        }

        private void RefreshPools()
        {
            string slot = (SlotCombo.SelectedItem as ChoiceItem<string>)?.Value ?? ItemTypeConstants.Amulet;
            int classIdx = (ClassCombo.SelectedItem as ChoiceItem<int>)?.Value ?? -1;

            var result = EnchantPoolService.QueryPool(_affixManager.Affixes, slot, classIdx, SearchBox.Text, _isChinese);
            EnchantList.ItemsSource = result.EnchantableAffixes;
            TemperList.ItemsSource = result.TemperingAffixes;

            EnchantCountText.Text = string.Format(Text("rsEnchantPoolCount"), result.EnchantableAffixes.Count);
            TemperCountText.Text = string.Format(Text("rsEnchantPoolCount"), result.TemperingAffixes.Count);
            OddsBadge.Text = string.Format(Text("rsEnchantPoolOdds"), result.EnchantableAffixes.Count, result.ApproximatePerRollChancePercent);
        }

        private void WindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
        }

        private sealed record ChoiceItem<T>(T Value, string Label);
    }
}
