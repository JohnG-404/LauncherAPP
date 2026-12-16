using System.Windows.Controls;
using System.Windows.Input;
using LauncherApp.App.ViewModels;

namespace LauncherApp.App.Views;

public partial class LibraryPage : Page
{
    protected LibraryPage(LibraryFilter filter)
    {
        InitializeComponent();
        var viewModel = new LibraryViewModel(filter);
        DataContext = viewModel;
        TitleText.SetResourceReference(TextBlock.TextProperty, viewModel.TitleKey);

        // Ctrl+F leva à busca, como no protótipo.
        InputBindings.Add(new KeyBinding(new FocusCommand(SearchBox), Key.F, ModifierKeys.Control));
    }

    private sealed class FocusCommand(System.Windows.IInputElement target) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Keyboard.Focus(target);
    }
}

public sealed class AllAppsPage() : LibraryPage(LibraryFilter.All);

public sealed class GamesPage() : LibraryPage(LibraryFilter.Games);

public sealed class ProgramsPage() : LibraryPage(LibraryFilter.Apps);
