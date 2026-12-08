using MahApps.Metro.Controls;
using MahApps.Metro.Controls.Dialogs;
using System.Windows;
using System.Windows.Controls;

namespace D4Companion.Views.Dialogs
{
    public partial class HotkeysConfigView : UserControl
    {
        public HotkeysConfigView()
        {
            InitializeComponent();
        }

        private async void CloseSettings(object sender, RoutedEventArgs e)
        {
            if (this.TryFindParent<BaseMetroDialog>() is not { IsHitTestVisible: true } dialog
                || Application.Current.MainWindow is not MetroWindow window)
                return;

            dialog.IsHitTestVisible = false;
            await window.HideMetroDialogAsync(dialog);
        }
    }
}
