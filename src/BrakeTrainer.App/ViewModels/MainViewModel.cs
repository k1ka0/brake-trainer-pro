using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Input;
using BrakeTrainer.Core.Profiles;
using BrakeTrainer.Input.DirectInput;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrakeTrainer.App.ViewModels;

/// <summary>Linha de diagnóstico com o valor bruto de um eixo.</summary>
public sealed partial class AxisRow : ObservableObject
{
    public AxisRow(string name, bool isBrake)
    {
        Name = name;
        IsBrake = isBrake;
    }

    public string Name { get; }

    public bool IsBrake { get; }

    [ObservableProperty]
    private string _rawText = "—";

    public Brush NameBrush => IsBrake
        ? (Brush)System.Windows.Application.Current.Resources["AccentBrush"]
        : (Brush)System.Windows.Application.Current.Resources["MutedBrush"];
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private IntPtr _hwnd;
    private DirectInputProvider? _directInput;
    private PedalReader? _reader;
    private readonly ProfileStore _profiles = new(ProfileStorePath());
    private Dictionary<string, DeviceProfile> _savedProfiles = new();
    private bool _suppressProfileUpdate;
    private int _axisCount = -1;
    private GuidedCalibrator? _guided;
    private CalibrationPhase? _lastGuidedPhase;

    public MainViewModel()
    {
        ApiStatus = "Carregando...";
        StatusMessage = "Inicializando.";
    }

    public ObservableCollection<DeviceInfo> Devices { get; } = new();

    public ObservableCollection<AxisInfo> Axes { get; } = new();

    public ObservableCollection<AxisRow> AxisDiagnostics { get; } = new();

    [ObservableProperty] private string _apiStatus = string.Empty;

    [ObservableProperty] private string _statusMessage = string.Empty;

    [ObservableProperty] private Brush _statusBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];

    [ObservableProperty] private DeviceInfo? _selectedDevice;

    [ObservableProperty] private AxisInfo? _selectedAxis;

    [ObservableProperty] private bool _isPotentiometer = true;

    [ObservableProperty] private bool _isLoadCell;

    [ObservableProperty] private bool _inverted;

    [ObservableProperty] private double _deadzoneLowPercent;

    [ObservableProperty] private double _deadzoneHighPercent;

    [ObservableProperty] private int? _rawMin;

    [ObservableProperty] private int? _rawMax;

    [ObservableProperty] private double _brakePercent;

    [ObservableProperty] private string _brakePercentText = "0%";

    [ObservableProperty] private string _brakeRawText = "Bruto: —";

    [ObservableProperty] private string _brakeKindText = "Aguardando dispositivo";

    [ObservableProperty] private string _selectedDeviceIdentifier = string.Empty;

    [ObservableProperty] private string _calibrationText = string.Empty;

    [ObservableProperty] private string _deadzoneLowText = string.Empty;

    [ObservableProperty] private string _deadzoneHighText = string.Empty;

    [ObservableProperty] private string _kindHelp = string.Empty;

    [ObservableProperty] private System.Windows.Visibility _noDeviceVisibility = System.Windows.Visibility.Collapsed;

    public void Initialize(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _savedProfiles = _profiles.Load();

        if (_profiles.LoadWarning is { } warning)
        {
            SetStatus(warning, isError: true);
        }

        try
        {
            _directInput = new DirectInputProvider(_hwnd);
            ApiStatus = "API: DirectInput";
        }
        catch (InputDeviceException ex)
        {
            ApiStatus = "API: indisponível";
            SetStatus(ex.Message, isError: true);
        }

        RefreshDevices();
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        Devices.Clear();
        if (_directInput is not null)
        {
            try
            {
                foreach (DeviceInfo d in _directInput.ListDevices())
                {
                    Devices.Add(d);
                }
            }
            catch (InputDeviceException ex)
            {
                SetStatus($"Falha ao listar dispositivos: {ex.Message}", isError: true);
            }
        }

        NoDeviceVisibility = Devices.Count == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (Devices.Count == 0)
        {
            SetStatus("Nenhum dispositivo de controle encontrado. Conecte o equipamento ou use o modo demo, que é explicitamente simulado.", isError: true);
        }
        else
        {
            SetStatus($"{Devices.Count} dispositivo(s) encontrado(s). Selecione um para começar.");
        }
    }

    [RelayCommand]
    private void UseDemo()
    {
        if (!Devices.Any(d => d.Id == DemoInputProvider.DemoDeviceId))
        {
            Devices.Add(new DeviceInfo(DemoInputProvider.DemoDeviceId, DemoInputProvider.DemoDeviceName));
        }

        SelectedDevice = Devices.First(d => d.Id == DemoInputProvider.DemoDeviceId);
        SetStatus("Modo demo ativo: os valores são simulados, não vêm de um pedal real.");
    }

    partial void OnSelectedDeviceChanged(DeviceInfo? value)
    {
        StopReader();
        Axes.Clear();
        AxisDiagnostics.Clear();
        _axisCount = -1;
        SelectedAxis = null;
        if (value is null)
        {
            SelectedDeviceIdentifier = string.Empty;
            BrakeKindText = "Aguardando dispositivo";
            return;
        }

        SelectedDeviceIdentifier = value.Id == DemoInputProvider.DemoDeviceId
            ? "Dispositivo simulado"
            : value.IdentifierText + (value.Manufacturer is { } m ? $" · {m}" : string.Empty);

        if (_savedProfiles.TryGetValue(value.Id, out DeviceProfile? profile))
        {
            ApplyProfile(profile);
            SetStatus($"Perfil salvo carregado para {value.Name}.");
        }
        else
        {
            _suppressProfileUpdate = true;
            IsPotentiometer = true;
            Inverted = false;
            DeadzoneLowPercent = 0;
            DeadzoneHighPercent = 0;
            RawMin = AxisCalibration.DefaultRawMin;
            RawMax = AxisCalibration.DefaultRawMax;
            _suppressProfileUpdate = false;
            SetStatus($"Conectando a {value.Name}...");
        }

        IInputProvider provider = value.Id == DemoInputProvider.DemoDeviceId
            ? new DemoInputProvider()
            : _directInput ?? throw new InvalidOperationException("Sem provedor DirectInput.");
        _reader = new PedalReader(provider, value.Id);
        _reader.Start();
        UpdateCalibrationTexts();
    }

    partial void OnSelectedAxisChanged(AxisInfo? value)
    {
        UpdateAxisRows();
    }

    partial void OnIsLoadCellChanged(bool value)
    {
        if (value)
        {
            IsPotentiometer = false;
        }
        else if (!IsPotentiometer)
        {
            IsPotentiometer = true;
        }

        UpdateCalibrationTexts();
    }

    partial void OnIsPotentiometerChanged(bool value)
    {
        if (value)
        {
            IsLoadCell = false;
        }
        else if (!IsLoadCell)
        {
            IsLoadCell = true;
        }

        UpdateCalibrationTexts();
    }

    partial void OnInvertedChanged(bool value) => UpdateCalibrationTexts();

    partial void OnDeadzoneLowPercentChanged(double value) => UpdateCalibrationTexts();

    partial void OnDeadzoneHighPercentChanged(double value) => UpdateCalibrationTexts();

    private PedalKind CurrentKind => IsLoadCell ? PedalKind.LoadCell : PedalKind.Potentiometer;

    /// <summary>Lê a amostra mais recente e atualiza a interface. Chamado a ~30 Hz pela janela.</summary>
    public void Tick()
    {
        if (_reader is null)
        {
            return;
        }

        if (_reader.Status is ReaderStatus.Connected or ReaderStatus.Disconnected or ReaderStatus.Error or ReaderStatus.Connecting)
        {
            if (_reader.StatusMessage != StatusMessage && _reader.Status != ReaderStatus.Connected)
            {
                SetStatus(_reader.StatusMessage, isError: _reader.Status is ReaderStatus.Disconnected or ReaderStatus.Error);
            }
        }

        if (_reader.Axes.Count != _axisCount)
        {
            _axisCount = _reader.Axes.Count;
            RebuildAxes();
        }

        PedalSample? sample = _reader.Latest;
        if (sample is null || _reader.Status != ReaderStatus.Connected)
        {
            BrakeKindText = _reader.Status == ReaderStatus.Connected ? "Aguardando leitura" : "Sem sinal";
            return;
        }

        for (int i = 0; i < AxisDiagnostics.Count && i < sample.RawAxes.Length; i++)
        {
            AxisDiagnostics[i].RawText = sample.RawAxes[i].ToString();
        }

        int index = SelectedAxis is null ? -1 : _reader.Axes.ToList().FindIndex(a => a.Id == SelectedAxis.Id);
        if (index < 0 || index >= sample.RawAxes.Length)
        {
            BrakeKindText = "Selecione o eixo do freio";
            return;
        }

        int raw = sample.RawAxes[index];
        if (_guided is not null)
        {
            ProcessGuidedSample(raw, sample.TimestampTicks);
        }

        AxisCalibration? calibration = CurrentCalibrationOrNull();
        BrakeRawText = $"Bruto: {raw}";
        if (calibration is null)
        {
            BrakePercent = 0;
            BrakePercentText = "—";
            return;
        }

        BrakePercent = calibration.Percent(raw);
        BrakePercentText = $"{BrakePercent:0}%";
        BrakeKindText = CurrentKind == PedalKind.LoadCell ? "Força (célula de carga)" : "Posição (potenciômetro)";
    }

    [RelayCommand]
    private void StartGuidedCalibration()
    {
        if (CurrentRaw() is null)
        {
            SetStatus("Sem leitura do eixo do freio. Selecione o dispositivo e o eixo antes de calibrar.", isError: true);
            return;
        }

        _guided = new GuidedCalibrator(Stopwatch.Frequency);
        _lastGuidedPhase = null;
        SetStatus(_guided.Instruction);
    }

    private void ProcessGuidedSample(int raw, long timestampTicks)
    {
        GuidedCalibrator guided = _guided!;
        guided.AddSample(raw, timestampTicks);

        if (guided.Phase == CalibrationPhase.Done)
        {
            RawMin = guided.RawMin;
            RawMax = guided.RawMax;
            _guided = null;
            UpdateCalibrationTexts();
            SetStatus($"Calibração guiada concluída: 0% = {RawMin}, 100% = {RawMax}. Revise e salve o perfil.");
        }
        else if (guided.Phase != _lastGuidedPhase)
        {
            _lastGuidedPhase = guided.Phase;
            SetStatus(guided.Instruction);
        }
    }

    [RelayCommand]
    private void CaptureRest()
    {
        if (CurrentRaw() is not int raw)
        {
            SetStatus("Sem leitura do eixo do freio. Selecione o dispositivo e o eixo antes de calibrar.", isError: true);
            return;
        }

        RawMin = raw;
        UpdateCalibrationTexts();
        SetStatus($"Repouso (0%) capturado: {raw}. Agora pressione o pedal até o fim e clique em \"Capturar curso total\".");
    }

    [RelayCommand]
    private void CaptureFull()
    {
        if (CurrentRaw() is not int raw)
        {
            SetStatus("Sem leitura do eixo do freio. Selecione o dispositivo e o eixo antes de calibrar.", isError: true);
            return;
        }

        RawMax = raw;
        UpdateCalibrationTexts();
        SetStatus($"Curso total (100%) capturado: {raw}. Salve o perfil para manter a calibração.");
    }

    [RelayCommand]
    private void ResetCalibration()
    {
        _suppressProfileUpdate = true;
        RawMin = AxisCalibration.DefaultRawMin;
        RawMax = AxisCalibration.DefaultRawMax;
        Inverted = false;
        DeadzoneLowPercent = 0;
        DeadzoneHighPercent = 0;
        _suppressProfileUpdate = false;
        UpdateCalibrationTexts();
        SetStatus("Calibração restaurada para o padrão do DirectInput (0 a 65535).");
    }

    [RelayCommand]
    private void SaveProfile()
    {
        if (SelectedDevice is null || SelectedAxis is null)
        {
            SetStatus("Selecione um dispositivo e o eixo do freio antes de salvar.", isError: true);
            return;
        }

        AxisCalibration? calibration = CurrentCalibrationOrNull();
        if (calibration is null)
        {
            SetStatus("A calibração é inválida: o valor de 0% e o de 100% não podem ser iguais.", isError: true);
            return;
        }

        _savedProfiles[SelectedDevice.Id] = new DeviceProfile(
            SelectedDevice.Id,
            SelectedDevice.Name,
            SelectedAxis.Id,
            CurrentKind,
            calibration);

        try
        {
            _profiles.Save(_savedProfiles.Values);
            SetStatus($"Perfil salvo em {_profiles.Path}.");
        }
        catch (IOException ex)
        {
            SetStatus($"Não foi possível salvar o perfil: {ex.Message}", isError: true);
        }
    }

    private void ApplyProfile(DeviceProfile profile)
    {
        _suppressProfileUpdate = true;
        IsPotentiometer = profile.Kind == PedalKind.Potentiometer;
        IsLoadCell = profile.Kind == PedalKind.LoadCell;
        Inverted = profile.Calibration.Inverted;
        DeadzoneLowPercent = profile.Calibration.DeadzoneLow * 100;
        DeadzoneHighPercent = profile.Calibration.DeadzoneHigh * 100;
        RawMin = profile.Calibration.RawMin;
        RawMax = profile.Calibration.RawMax;
        _pendingAxisId = profile.BrakeAxisId;
        _suppressProfileUpdate = false;
    }

    private string? _pendingAxisId;

    private void RebuildAxes()
    {
        Axes.Clear();
        AxisDiagnostics.Clear();
        foreach (AxisInfo axis in _reader?.Axes ?? [])
        {
            Axes.Add(axis);
        }

        if (_pendingAxisId is not null)
        {
            SelectedAxis = Axes.FirstOrDefault(a => a.Id == _pendingAxisId);
            _pendingAxisId = null;
        }

        SelectedAxis ??= Axes.FirstOrDefault();
        UpdateAxisRows();
    }

    private void UpdateAxisRows()
    {
        AxisDiagnostics.Clear();
        foreach (AxisInfo axis in Axes)
        {
            AxisDiagnostics.Add(new AxisRow(axis.Name, axis.Id == SelectedAxis?.Id));
        }
    }

    private int? CurrentRaw()
    {
        if (_reader?.Latest is not { } sample || SelectedAxis is null || _reader.Status != ReaderStatus.Connected)
        {
            return null;
        }

        int index = _reader.Axes.ToList().FindIndex(a => a.Id == SelectedAxis.Id);
        return index >= 0 && index < sample.RawAxes.Length ? sample.RawAxes[index] : null;
    }

    private AxisCalibration? CurrentCalibrationOrNull()
    {
        if (RawMin is not int min || RawMax is not int max)
        {
            return null;
        }

        try
        {
            return new AxisCalibration(
                min,
                max,
                DeadzoneLowPercent / 100.0,
                DeadzoneHighPercent / 100.0,
                Inverted).Validate();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private void UpdateCalibrationTexts()
    {
        if (_suppressProfileUpdate)
        {
            return;
        }

        DeadzoneLowText = $"Zona morta inicial: {DeadzoneLowPercent:0}%";
        DeadzoneHighText = $"Zona morta final: {DeadzoneHighPercent:0}%";
        CalibrationText = RawMin is int min && RawMax is int max
            ? $"0% = {min} · 100% = {max}"
            : "Calibração não definida.";
        KindHelp = IsLoadCell
            ? "Célula de carga: o valor representa a força. Em repouso o sinal não é zero. Capture o repouso sem apoiar o pé e o curso total com força máxima."
            : "Potenciômetro: o valor representa a posição do pedal. Capture o repouso com o pedal solto e o curso total com o pedal até o fim.";
    }

    private void SetStatus(string message, bool isError = false)
    {
        StatusMessage = message;
        StatusBrush = (Brush)System.Windows.Application.Current.Resources[isError ? "AlertBrush" : "MutedBrush"];
    }

    private void StopReader()
    {
        _reader?.Dispose();
        _reader = null;
    }

    private static string ProfileStorePath() =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BrakeTrainerPro",
            "profiles.json");

    public void Dispose()
    {
        StopReader();
        _directInput?.Dispose();
    }
}
