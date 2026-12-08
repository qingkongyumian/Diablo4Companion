using MahApps.Metro.Controls.Dialogs;
using MahApps.Metro.Controls;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace D4Companion.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for SetAffixView.xaml
    /// </summary>
    public partial class SetAffixView : UserControl
    {
        private bool _closing;

        public SetAffixView()
        {
            InitializeComponent();
        }

        private void FocusEditor(object sender, RoutedEventArgs e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (IsVisible && !IsKeyboardFocusWithin)
                    Keyboard.Focus(ButtonDone.IsEnabled ? ButtonDone : this);
            }, DispatcherPriority.Input);
        }

        private async void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (ButtonDone.IsEnabled)
                    await CloseEditorAsync();
            }
        }

        private async void ButtonDone_Click(object sender, RoutedEventArgs e)
        {
            await CloseEditorAsync();
        }

        private async Task CloseEditorAsync()
        {
            if (_closing || this.TryFindParent<BaseMetroDialog>() is not { } dialog
                || Application.Current.MainWindow is not MetroWindow window)
                return;

            _closing = true;
            await window.HideMetroDialogAsync(dialog);
        }
    }
}
