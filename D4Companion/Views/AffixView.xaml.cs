using D4Companion.Interfaces;
using D4Companion.Services;
using D4Companion.ViewModels;
using D4Companion.ViewModels.Entities;
using MahApps.Metro.Controls;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace D4Companion.Views
{
    public partial class AffixView : UserControl
    {
        private EnchantPoolWindow? _enchantPoolWindow;
        private CharacterSnapshotWindow? _snapshotWindow;

        public AffixView()
        {
            DataContext = App.Current.Services.GetRequiredService<AffixViewModel>();
            InitializeComponent();
        }

        private void OpenCharacterSnapshotClick(object sender, RoutedEventArgs e)
        {
            if (_snapshotWindow == null || !_snapshotWindow.IsLoaded)
            {
                var snapshotService = App.Current.Services.GetRequiredService<CharacterSnapshotService>();
                var affixManager = App.Current.Services.GetRequiredService<IAffixManager>();
                var settingsManager = App.Current.Services.GetRequiredService<ISettingsManager>();
                _snapshotWindow = new CharacterSnapshotWindow(snapshotService, affixManager, settingsManager)
                {
                    Owner = Window.GetWindow(this)
                };
                _snapshotWindow.Closed += (_, _) => _snapshotWindow = null;
                _snapshotWindow.Show();
            }
            else
            {
                if (_snapshotWindow.WindowState == WindowState.Minimized)
                    _snapshotWindow.WindowState = WindowState.Normal;
                _snapshotWindow.Activate();
            }
        }

        private void OpenEnchantPoolClick(object sender, RoutedEventArgs e)
        {
            if (_enchantPoolWindow == null || !_enchantPoolWindow.IsLoaded)
            {
                var affixManager = App.Current.Services.GetRequiredService<IAffixManager>();
                _enchantPoolWindow = new EnchantPoolWindow(affixManager)
                {
                    Owner = Window.GetWindow(this)
                };
                _enchantPoolWindow.Closed += (_, _) => _enchantPoolWindow = null;
                _enchantPoolWindow.Show();
            }
            else
            {
                if (_enchantPoolWindow.WindowState == WindowState.Minimized)
                    _enchantPoolWindow.WindowState = WindowState.Normal;
                _enchantPoolWindow.Activate();
            }
        }

        private void UpdateWorkbenchSize(object sender, SizeChangedEventArgs e)
        {
            bool compact = e.NewSize.Height < 440;
            WorkbenchHeader.Height = compact ? 50 : 78;
            WorkbenchShortcuts.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactClassDisclosure.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CanFindCatalog(object sender, CanExecuteRoutedEventArgs e)
        {
            e.CanExecute = TextBoxFilterAffix.IsVisible;
            e.Handled = true;
        }

        private void FindCatalog(object sender, ExecutedRoutedEventArgs e)
        {
            TextBoxFilterAffix.Focus();
            TextBoxFilterAffix.SelectAll();
            e.Handled = true;
        }

        private void ClassFilterKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Space || Keyboard.FocusedElement is not ToggleButton button)
                return;

            Dispatcher.InvokeAsync(() =>
            {
                if (button.IsVisible && button.IsEnabled && Window.GetWindow(this)?.IsActive == true)
                    Keyboard.Focus(button);
            }, DispatcherPriority.Input);
        }

        private void CatalogKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && e.OriginalSource is ListBox or ListBoxItem
                && sender is ListBox { SelectedItem: { } item } && OpenTerm(item))
                e.Handled = true;
        }

        private void CatalogDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && sender is ListBox list
                && e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(list, source) is ListBoxItem item
                && source is not ButtonBase && source.TryFindParent<ButtonBase>() == null
                && OpenTerm(item.Content))
            {
                e.Handled = true;
            }
        }

        private bool OpenTerm(object term)
        {
            var model = (AffixViewModel)DataContext;
            var command = term switch
            {
                AffixInfoWanted => model.SetAffixCommand,
                AspectInfoWanted => model.SetAspectCommand,
                SigilInfoWanted => model.SetSigilCommand,
                UniqueInfoWanted => model.SetUniqueCommand,
                RuneInfoWanted => model.SetRuneCommand,
                _ => null
            };
            if (command?.CanExecute(term) != true)
                return false;

            command.Execute(term);
            return true;
        }
    }
}
