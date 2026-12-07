using D4Companion.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace D4Companion.Views
{
    /// <summary>
    /// Interaction logic for AffixView.xaml
    /// </summary>
    public partial class AffixView : UserControl
    {
        public AffixView()
        {
            DataContext = App.Current.Services.GetRequiredService<AffixViewModel>();

            InitializeComponent();
        }

        private void ClassFilterKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || Keyboard.FocusedElement is not ToggleButton button)
                return;

            // The result list refresh can move focus while the toggle is committing its binding.
            Dispatcher.InvokeAsync(() =>
            {
                if (button.IsVisible && button.IsEnabled && Window.GetWindow(this)?.IsActive == true)
                    Keyboard.Focus(button);
            }, DispatcherPriority.Input);
        }

        private void TextBoxPresetName_GotFocus(object sender, RoutedEventArgs e)
        {
            TextBoxPresetNameWatermark.Visibility = Visibility.Collapsed;
        }

        private void TextBoxPresetName_LostFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TextBoxPresetName.Text))
            {
                TextBoxPresetNameWatermark.Visibility = Visibility.Visible;
            }
        }
    }
}
