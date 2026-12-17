using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BrakeTrainer.App.ViewModels;

namespace BrakeTrainer.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
        _vm.PropertyChanged += OnViewModelChanged;
        SizeChanged += (_, _) => UpdateBar();
        _timer.Tick += (_, _) => _vm.Tick();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.Initialize(hwnd);
        _timer.Start();
        UpdateBar();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _vm.Dispose();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.BrakePercent))
        {
            UpdateBar();
        }
        else if (e.PropertyName == nameof(MainViewModel.Chart))
        {
            ChartView.SetData(_vm.Chart);
        }
    }

    /// <summary>Largura da barra de pressão proporcional ao percentual atual.</summary>
    private void UpdateBar()
    {
        double inner = BarHost.ActualWidth;
        if (inner <= 0)
        {
            return;
        }

        BarFill.Width = inner * Math.Clamp(_vm.BrakePercent, 0, 100) / 100.0;
    }
}
