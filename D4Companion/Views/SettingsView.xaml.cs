using D4Companion.Interfaces;
using D4Companion.Services;
using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace D4Companion.Views
{
    /// <summary>
    /// Interaction logic for SettingsView.xaml
    /// </summary>
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            DataContext = App.Current.Services.GetRequiredService<SettingsViewModel>();

            InitializeComponent();
        }

        private void BuildMediumFontPresetClick(object sender, RoutedEventArgs e) => BuildCustomFontPreset("MF");
        private void BuildLargeFontPresetClick(object sender, RoutedEventArgs e) => BuildCustomFontPreset("LF");

        private void BuildCustomFontPreset(string fontTag)
        {
            var builder = App.Current.Services.GetRequiredService<CustomFontPresetBuilder>();
            var settings = App.Current.Services.GetRequiredService<ISettingsManager>();
            var feedback = App.Current.Services.GetRequiredService<OcrFeedbackRecorder>();

            string imagesDir = Path.Combine(AppContext.BaseDirectory, "Images");
            if (!Directory.Exists(imagesDir)) imagesDir = "Images";

            var res = builder.BuildFromFeedbackSamples(
                imagesDir,
                settings.Settings.SelectedSystemPreset,
                feedback.RootDirectory,
                fontTag);

            CustomFontPresetStatusText.Text = res.SummaryMessage;
            CustomFontPresetStatusText.Visibility = Visibility.Visible;

            if (res.Success && DataContext is SettingsViewModel vm)
            {
                if (!vm.SystemPresets.Contains(res.PresetName))
                    vm.SystemPresets.Add(res.PresetName);
                vm.SelectedSystemPreset = res.PresetName;
            }
        }

        private void InspectSetting(object sender, RoutedEventArgs args)
        {
            if (sender is HeaderedContentControl row && SettingDescription != null && PresetsCategory?.IsSelected != true)
            {
                SettingDescription.DataContext = row;
                SettingDescription.Visibility = Visibility.Visible;
                EmptyDescription.Visibility = Visibility.Collapsed;
            }
        }

        private void SettingsCategoryChanged(object sender, SelectionChangedEventArgs args)
        {
            if (!ReferenceEquals(sender, args.OriginalSource) || PresetDetails == null)
                return;

            bool isPresets = PresetsCategory.IsSelected;
            SettingDescription.DataContext = null;
            SettingDescription.Visibility = Visibility.Collapsed;
            EmptyDescription.Visibility = isPresets ? Visibility.Collapsed : Visibility.Visible;
            PresetDetails.Visibility = isPresets ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
