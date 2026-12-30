using System.Linq;
using System.Windows;
using System.Windows.Input;
using Trainer.UI.ViewModels;

namespace Trainer.UI.Views;

public partial class TrainerWindow : Window
{
    private const int RowsInDesign = 6;
    private const double NameHeight = 94; // the name, platform and version, with their space above

    public TrainerWindow(MainViewModel viewModel, double? availableHeight = null)
    {
        InitializeComponent();
        DataContext = viewModel;
        // The design has six mods per card; each extra one adds a row, up to the height of the screen.
        var extraRows = Math.Max(0, viewModel.Categories.Max(c => c.Features.Count) - RowsInDesign);
        var wanted = (double)FindResource("Size.WindowHeight") + extraRows * (double)FindResource("Size.RowHeight")
            + (viewModel.Cover is null ? 0 : (double)FindResource("Size.Cover") - NameHeight);
        Height = Math.Min(wanted, availableHeight ?? SystemParameters.WorkArea.Height);
        if (Height < wanted) ModsScroll.Margin = new Thickness(0, -16, 0, -8); // the cards scroll, so they must end above the buttons
        Title = $"{viewModel.GameName} Trainer";
    }

    private void OnDrag(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();
    private void OnLanguage(object sender, RoutedEventArgs e) => LanguageMenu.IsOpen = true;
    private void OnLanguageChosen(object sender, RoutedEventArgs e) => LanguageMenu.IsOpen = false;
}
