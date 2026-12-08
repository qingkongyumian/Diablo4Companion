using D4Companion.ViewModels.Dialogs;
using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace D4Companion.Views.Dialogs
{
    public partial class HotkeyConfigView : UserControl
    {
        public HotkeyConfigView()
        {
            InitializeComponent();
        }

        private void FocusRecorder(object sender, RoutedEventArgs e)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (Recorder.IsVisible)
                    Recorder.Focus();
            }, DispatcherPriority.Input);
        }

        private void RecordShortcut(object sender, KeyEventArgs e)
        {
            var key = e.Key switch
            {
                Key.System => e.SystemKey,
                Key.ImeProcessed => e.ImeProcessedKey,
                _ => e.Key
            };
            if (key is Key.Tab or Key.Escape)
                return;

            e.Handled = true;
            if (!e.IsRepeat && !HotkeyConfigViewModel.IsModifier(key) && DataContext is HotkeyConfigViewModel model)
                model.Record(key, Keyboard.Modifiers);
        }

        private async void CloseEditor(object sender, RoutedEventArgs e)
        {
            if (this.TryFindParent<BaseMetroDialog>() is not { IsHitTestVisible: true } dialog
                || Application.Current.MainWindow is not MetroWindow window)
                return;

            if (ReferenceEquals(sender, ButtonDone) && !((HotkeyConfigViewModel)DataContext).Apply())
                return;

            dialog.IsHitTestVisible = false;
            await window.HideMetroDialogAsync(dialog);
        }
    }
}
