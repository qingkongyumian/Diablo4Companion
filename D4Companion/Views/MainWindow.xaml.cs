using D4Companion.Helpers;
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
