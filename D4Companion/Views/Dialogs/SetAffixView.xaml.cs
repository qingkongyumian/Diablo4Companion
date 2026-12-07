using MahApps.Metro.Controls.Dialogs;
using MahApps.Metro.Controls;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace D4Companion.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for SetAffixView.xaml
    /// </summary>
    public partial class SetAffixView : UserControl
    {
        public SetAffixView()
        {
            InitializeComponent();
            Loaded += ShowCard;
        }

        private void ShowCard(object sender, RoutedEventArgs e)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                return;
            }

            var duration = TimeSpan.FromMilliseconds(150);
            Card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
            var offset = new TranslateTransform();
            Card.RenderTransform = offset;
            offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private async void ButtonDone_Click(object sender, RoutedEventArgs e)
        {
            var dialog = (sender as DependencyObject).TryFindParent<BaseMetroDialog>();
            await (Application.Current.MainWindow as MetroWindow).HideMetroDialogAsync(dialog);
        }
    }
}
