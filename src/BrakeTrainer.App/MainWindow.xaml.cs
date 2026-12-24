using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using BrakeTrainer.App.Pages;
using BrakeTrainer.App.ViewModels;

namespace BrakeTrainer.App;

/// <summary>Janela principal: menu lateral, rodapé de status e troca de páginas. O estado vem do MainViewModel.</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Dictionary<string, UserControl> _pages = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.PropertyChanged += OnViewModelChanged;
        _timer.Tick += (_, _) => _vm.Tick();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.Initialize(hwnd);
        _timer.Start();
        ShowPage(_vm.CurrentPage);
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _vm.Dispose();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.CurrentPage))
        {
            ShowPage(_vm.CurrentPage);
        }
    }

    /// <summary>Cria cada página na primeira visita e reutiliza depois.</summary>
    private void ShowPage(string key)
    {
        if (!_pages.TryGetValue(key, out UserControl? page))
        {
            page = key switch
            {
                "library" => new LibraryPage(),
                "training" => new TrainingPage(),
                "results" => new ResultsPage(),
                "history" => new HistoryPage(),
                "devices" => new DevicesPage(),
                "settings" => new SettingsPage(),
                _ => new DashboardPage(),
            };
            _pages[key] = page;
        }

        PageHost.Content = page;
    }

    private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        // Abre no navegador padrão do usuário.
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
