using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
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
