using MahApps.Metro.Controls.Dialogs;
using MahApps.Metro.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace D4Companion.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for SetAffixColorView.xaml
    /// </summary>
    public partial class SetAffixColorView : UserControl
    {
        public SetAffixColorView() : this(allowsCancel: false)
        {
        }

        internal SetAffixColorView(bool allowsCancel)
        {
            InitializeComponent();
            ButtonCancel.Visibility = allowsCancel ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void ClosePicker_Click(object sender, RoutedEventArgs e)
        {
            if (this.TryFindParent<BaseMetroDialog>() is not { IsHitTestVisible: true } dialog
                || Application.Current.MainWindow is not MetroWindow window)
                return;

            dialog.IsHitTestVisible = false;
            // Button.Command runs after Click, so let it record the choice before unloading.
            await Dispatcher.Yield(DispatcherPriority.Input);
            await window.HideMetroDialogAsync(dialog);
        }
    }
}
