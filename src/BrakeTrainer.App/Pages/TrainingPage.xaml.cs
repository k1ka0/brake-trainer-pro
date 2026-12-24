using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using BrakeTrainer.App.ViewModels;

namespace BrakeTrainer.App.Pages;

public partial class TrainingPage : UserControl
{
    private MainViewModel? _vm;

    public TrainingPage()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateBar();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelChanged;
        }

        _vm = e.NewValue as MainViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelChanged;
            ChartView.SetData(_vm.Chart);
            MapView.SetData(_vm.MapState);
            TrackView.SetData(_vm.Track2D);
            UpdateBar();
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.BrakePercent))
        {
            UpdateBar();
        }
        else if (e.PropertyName == nameof(MainViewModel.Chart) && _vm is not null)
        {
            ChartView.SetData(_vm.Chart);
        }
        else if (e.PropertyName == nameof(MainViewModel.MapState) && _vm is not null)
        {
            MapView.SetData(_vm.MapState);
        }
        else if (e.PropertyName == nameof(MainViewModel.Track2D) && _vm is not null)
        {
            TrackView.SetData(_vm.Track2D);
        }
    }

    /// <summary>Largura da barra de pressão proporcional ao percentual atual.</summary>
    private void UpdateBar()
    {
        if (_vm is null || BarHost is null || BarFill is null)
        {
            return;
        }

        double inner = BarHost.ActualWidth;
        if (inner <= 0)
        {
            return;
        }

        BarFill.Width = inner * Math.Clamp(_vm.BrakePercent, 0, 100) / 100.0;
    }
}
