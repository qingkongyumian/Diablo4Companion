using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace D4Companion.Views
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow
    {
        public MainWindow()
        {
            // Only set DataContext when not in Design-mode
            if (!DesignerProperties.GetIsInDesignMode(this))
            {
                DataContext = App.Current.Services.GetRequiredService<MainWindowViewModel>();
            }

            InitializeComponent();
        }

        private void AnimateSection(object sender, SelectionChangedEventArgs args)
        {
            if (sender is not TabControl tabs || args.OriginalSource != tabs || !tabs.IsLoaded
                || !SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            if (tabs.Template.FindName("PART_SelectedContentHost", tabs) is ContentPresenter content)
            {
                content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(150)));
            }
        }

        private void OpenAppMenu(object sender, RoutedEventArgs args)
        {
            if (sender is Button { ContextMenu: { } menu } button)
            {
                menu.PlacementTarget = button;
                menu.IsOpen = true;
            }
        }

        private void OpenSettings(object sender, RoutedEventArgs args)
        {
            MainSections.SelectedItem = SettingsSection;
            SettingsSection.Focus();
        }
    }
}
