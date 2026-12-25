using System.Globalization;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Input;
using BrakeTrainer.Core.Profiles;
using BrakeTrainer.Core.Persistence;
using BrakeTrainer.Core.Audio;
using BrakeTrainer.Core.Career;
using BrakeTrainer.App.Audio;
using BrakeTrainer.Core.Recording;
using BrakeTrainer.Core.Training;
using BrakeTrainer.Core.Telemetry;
using BrakeTrainer.App.Controls;
using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Scoring;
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

    // Gravação de treino: a captura roda na thread do leitor; a tela só lê o que já foi gravado.
    private const double DefaultTolerancePp = 3.0;
    private double _recTolerance = DefaultTolerancePp;
    private ExerciseDefinition? _recEx;
    private readonly Dictionary<string, List<double>> _sessionMeanErrors = new();
    private const int PlotDecimation = 5;
    private BrakeRecording? _recording;
    private ReferenceCurve? _recCurve;
    private AxisCalibration? _recCal;
    private List<Point> _refPts = new();
    private TrainingOption? _recOption;
    private ExerciseSession? _session;
    private long _restEndTicks;
    private readonly AppSettingsStore _settingsStore = new(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BrakeTrainerPro", "settings.json"));
    private bool _loadingSettings;
    private BrakeDatabase? _db;
    private HistoryRepository? _repo;
    private long _userDbId;
    private long _sessionDbId;
    private bool _suppressHistoryFilter;
    private ExerciseInstantiator.Instance? _recInstance;
    private double? _recSignal;
    private bool _signalFired;
    private readonly List<ExerciseDefinition> _baseList = new();
    private Dictionary<string, ExerciseOverride> _overrides = new();
    private ExerciseOverridesStore? _overridesStore;
    private SpeechCueSpeaker? _speaker;
    private List<Point> _ghostPts = new();
    private bool _sessionProva;
    private bool _sessionMemoria;
    private List<IReadOnlyList<(double T, double Pct)>> _sessionSamples = new();
    /// <summary>Tentativa sem feedback visual ou sonoro de pressão: prova, ou memória depois da repetição inicial.</summary>
    private bool _blindAttempt;
    /// <summary>Treinador de voz ativo. Em modo prova fica nulo: nenhum aviso é falado.</summary>
    private CoachEngine? ActiveCoach => _sessionProva ? null : _coach;
    private string _ghostNote = string.Empty;
    private readonly Dictionary<string, TrackReplay?> _trackCache = new();
    private DispatcherTimer? _replayTimer;
    private long _replayClock;
    private double _replayStartT;
    private double _replayEndT;
    private TrackReplay? _replayTrack;

    // Modo interativo (trechos importados): o carro anda conforme o pedal.
    private bool _recInteractive;
    private InteractiveSetup? _recSetup;
    private TrackReplay? _recTrack;
    private CarModel? _car;
    private double _interactivePct;
    private readonly List<ColorSegment> _colorSegs = new();
    private bool _interactiveRefVisible;
    private double? _markStartT;
    private double? _markEndT;
    private double? _lastPressT;
    private (InteractiveSetup Setup, TrackReplay Track, IReadOnlyList<ReplayFrame> Frames)? _lastAttempt;
    private DispatcherTimer? _attemptTimer;
    private long _attemptClock;
    private bool _pedalDown;

    /// <summary>Tempo depois de soltar o freio (ou de o carro parar/chegar ao fim) antes de encerrar a tentativa.</summary>
    private const double TailSeconds = 2.5;

    /// <summary>Limite depois que o carro para ou chega ao fim: a tentativa encerra mesmo com o pedal apertado (ex.: demo).</summary>
    private const double MaxAfterStopSeconds = 5;

    /// <summary>Descanso mínimo entre tentativas de uma sessão.</summary>
    private const double MinRestSeconds = 5;

    /// <summary>Pressão acima da qual o pedal conta como apertado.</summary>
    private const double PressPct = 2;
    private TonePlayer? _tone;
    private CoachEngine? _coach;
    private long _countdownEndTicks;
    private int _countdownShown;
    private List<Point> _userPts = new();
    private List<Point> _errorPts = new();
    private int _recIndex;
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

    [ObservableProperty] private bool _isHall;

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

    [ObservableProperty] private TrainingOption? _selectedOption;

    [ObservableProperty] private string _scoreText = string.Empty;

    [ObservableProperty] private string _indicatorsText = string.Empty;

    [ObservableProperty] private string _tipsText = string.Empty;

    [ObservableProperty] private bool _isRecording;

    [ObservableProperty] private bool _isSessionActive;

    [ObservableProperty] private bool _isPaused;

    [ObservableProperty] private bool _isResting;

    [ObservableProperty] private bool _isCountingDown;

    [ObservableProperty] private bool _barInside = true;

    [ObservableProperty] private bool _provaMode;

    [ObservableProperty] private bool _memoriaMode;

    [ObservableProperty] private string _diagnosisText = string.Empty;

    [ObservableProperty] private bool _provaActive;

    [ObservableProperty] private string _provaTimerText = string.Empty;

    [ObservableProperty] private TrackMapState? _mapState;

    /// <summary>Vista 2D da pista (modo interativo). Nula quando o treino não tem pista.</summary>
    [ObservableProperty] private Track2DState? _track2D;

    /// <summary>Replay da última tentativa interativa: seu carro e o piloto no mapa.</summary>
    [ObservableProperty] private bool _attemptReplayAvailable;

    [ObservableProperty] private bool _attemptReplaying;

    [ObservableProperty] private string _attemptReplayLabel = "Replay da sua tentativa";

    /// <summary>Exercícios com histórico, para escolher a evolução por curva.</summary>
    [ObservableProperty] private System.Collections.ObjectModel.ObservableCollection<TrendOption> _trendOptions = new();

    [ObservableProperty] private TrendOption? _selectedTrend;

    [ObservableProperty] private TrendSnapshot? _trendData;

    [ObservableProperty] private string _trendSummaryText = string.Empty;

    /// <summary>Recomendações por curva a partir das últimas tentativas. Sugestões, não mudam a dificuldade.</summary>
    [ObservableProperty] private string _curveAdviceText = "Faça pelo menos 3 tentativas em uma curva para ver recomendações.";

    partial void OnSelectedTrendChanged(TrendOption? value) => RefreshTrend();

    private void RefreshTrendOptions()
    {
        if (_repo is null)
        {
            return;
        }

        try
        {
            string? keep = SelectedTrend?.Id;
            TrendOptions.Clear();
            foreach ((string id, string name) in _repo.ExerciseOptions())
            {
                TrendOptions.Add(new TrendOption(id, name));
            }

            SelectedTrend = TrendOptions.FirstOrDefault(o => o.Id == keep) ?? TrendOptions.FirstOrDefault();
            RefreshTrend();
        }
        catch (Exception ex)
        {
            TrendSummaryText = $"Evolução indisponível: {ex.Message}";
        }
    }

    /// <summary>Lê as últimas 10 tentativas de cada curva e junta os padrões de erro em recomendações.</summary>
    private void RefreshCurveAdvice()
    {
        if (_repo is null)
        {
            return;
        }

        try
        {
            var histories = new List<CurveHistory>();
            foreach ((string id, string name) in _repo.ExerciseOptions())
            {
                ExerciseDefinition? ex = TrainingOptions.FirstOrDefault(o => o.Exercise?.Id == id)?.Exercise;
                if (ex?.IsReaction == true)
                {
                    continue;
                }

                histories.Add(new CurveHistory(name, ex?.TolerancePp ?? DefaultTolerancePp, false, _repo.RecentAttempts(id, 10)));
            }

            IReadOnlyList<CurveAdvice> advice = CurveAdviceBuilder.Build(histories);
            CurveAdviceText = advice.Count == 0
                ? "Ainda não há um padrão claro. Continue treinando: a recomendação aparece quando um erro se repete."
                : string.Join(Environment.NewLine, advice.Select(a => a.Text));
        }
        catch (Exception ex)
        {
            CurveAdviceText = $"Recomendações indisponíveis: {ex.Message}";
        }
    }

    /// <summary>Notas da curva escolhida e o resumo: média das 3 primeiras contra a das 3 últimas.</summary>
    private void RefreshTrend()
    {
        if (_repo is null || SelectedTrend is null)
        {
            TrendData = null;
            TrendSummaryText = "Faça uma tentativa para ver a evolução.";
            return;
        }

        var scores = _repo.Trend(SelectedTrend.Id).Select(p => p.Score).ToList();
        if (scores.Count == 0)
        {
            TrendData = new TrendSnapshot(scores, "Sem tentativas.");
            TrendSummaryText = "Sem tentativas para esta curva ainda.";
            return;
        }

        string summary;
        if (scores.Count < 4)
        {
            summary = $"{scores.Count} tentativa(s). Faça mais algumas para ver a tendência.";
        }
        else
        {
            double first = scores.Take(3).Average();
            double last = scores.TakeLast(3).Average();
            double delta = last - first;
            string trend = delta > 5 ? "subindo" : delta < -5 ? "caindo" : "estável";
            summary = $"{scores.Count} tentativas · primeiras 3: média {first:0} · últimas 3: média {last:0} · tendência {trend}.";
        }

        TrendData = new TrendSnapshot(scores, summary);
        TrendSummaryText = summary;
    }

    [ObservableProperty] private string _replayText = string.Empty;

    [ObservableProperty] private string _replayLabel = "Replay da frenagem";

    [ObservableProperty] private bool _replaying;

    /// <summary>Liga o carro controlado pelo pedal nos trechos importados (ignorado nos demais treinos).</summary>
    [ObservableProperty] private bool _interactiveMode = true;

    /// <summary>Mostra no gráfico a sua melhor tentativa deste treino (linha tracejada). Desligado por padrão.</summary>
    [ObservableProperty] private bool _showGhost;

    /// <summary>Verdadeiro quando o treino selecionado tem pista (mapa visível).</summary>
    public bool HasTrack => MapState is not null;

    partial void OnMapStateChanged(TrackMapState? value) => OnPropertyChanged(nameof(HasTrack));

    [ObservableProperty] private bool _signalVisible;

    [ObservableProperty] private bool _signalActive;

    [ObservableProperty] private string _signalText = string.Empty;

    [ObservableProperty] private string _editDuration = string.Empty;

    [ObservableProperty] private string _editTolerance = string.Empty;

    [ObservableProperty] private string _editRepetitions = string.Empty;

    [ObservableProperty] private string _editRest = string.Empty;

    [ObservableProperty] private string _editTarget = string.Empty;

    [ObservableProperty] private string _editHint = string.Empty;

    [ObservableProperty] private string _editStatus = string.Empty;

    [ObservableProperty] private bool _audioEnabled = true;

    [ObservableProperty] private double _audioVolume = 80;

    [ObservableProperty] private bool _audioDiscreet;

    [ObservableProperty] private bool _audioTone = true;

    [ObservableProperty] private string? _selectedAudioVoice;

    public ObservableCollection<string> AudioVoices { get; } = new();

    [ObservableProperty] private string _userName = "Piloto";

    [ObservableProperty] private string _currentPage = "dashboard";

    [ObservableProperty] private string _connectedPedalText = "Nenhum pedal selecionado";

    [ObservableProperty] private string _lastScoreText = "—";

    [ObservableProperty] private string _averageScoreText = "—";

    [ObservableProperty] private string _trainingCountText = "0 tentativas";

    [ObservableProperty] private string _recentScoresText = "Nenhuma tentativa ainda";

    [ObservableProperty] private string _careerLevelText = "Nível: Iniciante";

    [ObservableProperty] private string _careerNextText = string.Empty;

    [ObservableProperty] private string _challengeText = string.Empty;

    [ObservableProperty] private string _recommendationText = string.Empty;

    [ObservableProperty] private string _achievementsText = string.Empty;

    [ObservableProperty] private FilterOption? _selectedHistoryExercise;

    [ObservableProperty] private FilterOption? _selectedHistoryPeriod;

    [ObservableProperty] private string _historyStatus = string.Empty;

    public ObservableCollection<FilterOption> HistoryExercises { get; } = new();

    public ObservableCollection<FilterOption> HistoryPeriods { get; } = new()
    {
        new FilterOption(null, "Todo o período"),
        new FilterOption("7", "Últimos 7 dias"),
        new FilterOption("30", "Últimos 30 dias"),
    };

    public ObservableCollection<RecordRow> Records { get; } = new();

    public ObservableCollection<AttemptRow> History { get; } = new();

    partial void OnUserNameChanged(string value)
    {
        if (_loadingSettings || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        try
        {
            SaveSettings();
            if (_repo is not null)
            {
                _userDbId = _repo.EnsureUser(value.Trim());
            }
        }
        catch (IOException ex)
        {
            SetStatus($"Não foi possível salvar o nome: {ex.Message}", isError: true);
        }
    }

    private void InitAudio()
    {
        try
        {
            _speaker = new SpeechCueSpeaker();
            foreach (string name in _speaker.VoiceNames())
            {
                AudioVoices.Add(name);
            }

            string? voice = SelectedAudioVoice ?? _speaker.DefaultPortugueseVoice();
            if (voice is not null && AudioVoices.Contains(voice))
            {
                _loadingSettings = true;
                SelectedAudioVoice = voice;
                _loadingSettings = false;
                _speaker.SetVoice(voice);
            }

            _speaker.SetVolume((int)AudioVolume);
            _tone = new TonePlayer();
            _tone.SetVolume((int)AudioVolume);
        }
        catch (Exception ex)
        {
            _speaker = null;
            _tone = null;
            SetStatus($"Áudio indisponível: {ex.Message}", isError: true);
        }

        RebuildCoach();
    }

    private void RebuildCoach()
    {
        _coach = _speaker is null
            ? null
            : new CoachEngine(new CoachOptions(Enabled: AudioEnabled, Discreet: AudioDiscreet), _speaker);
    }

    private void SaveSettings()
    {
        if (_loadingSettings)
        {
            return;
        }

        try
        {
            _settingsStore.Save(new AppSettings(
                UserName.Trim(),
                AudioEnabled,
                (int)AudioVolume,
                SelectedAudioVoice,
                AudioDiscreet,
                AudioTone));
        }
        catch (IOException ex)
        {
            SetStatus($"Não foi possível salvar as configurações: {ex.Message}", isError: true);
        }
    }

    partial void OnAudioEnabledChanged(bool value) { RebuildCoach(); SaveSettings(); }

    partial void OnAudioDiscreetChanged(bool value) { RebuildCoach(); SaveSettings(); }

    partial void OnAudioToneChanged(bool value) { if (!value) _tone?.Silence(); SaveSettings(); }

    partial void OnAudioVolumeChanged(double value) { _speaker?.SetVolume((int)value); _tone?.SetVolume((int)value); SaveSettings(); }

    partial void OnSelectedAudioVoiceChanged(string? value) { _speaker?.SetVoice(value); SaveSettings(); }

    [RelayCommand]
    private void TestAudio()
    {
        _speaker?.Speak(CuePhrases.Text(CoachCue.AumenteAPressao), interrupt: true);
    }

    [RelayCommand]
    private void Navigate(string? page) => CurrentPage = string.IsNullOrEmpty(page) ? "dashboard" : page;

    [RelayCommand]
    private void SelectOption(TrainingOption? option)
    {
        if (option is null)
        {
            return;
        }

        SelectedOption = option;
        CurrentPage = "training";
    }

    [ObservableProperty] private bool _canExport;

    [ObservableProperty] private ChartSnapshot? _chart;

    [ObservableProperty] private string _deviationText = "Aguardando treino.";

    [ObservableProperty] private Brush _deviationBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];

    [ObservableProperty] private string _trialText = "Nenhum treino gravado nesta sessão.";

    public ObservableCollection<TrainingOption> TrainingOptions { get; } = new();

    public string PauseLabel => IsPaused ? "Retomar" : "Pausar";

    partial void OnIsPausedChanged(bool value) => OnPropertyChanged(nameof(PauseLabel));

    public void Initialize(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _savedProfiles = _profiles.Load();
        _loadingSettings = true;
        AppSettings settings = _settingsStore.Load();
        UserName = settings.UserName;
        AudioEnabled = settings.AudioEnabled;
        AudioVolume = settings.AudioVolume;
        AudioDiscreet = settings.AudioDiscreet;
        AudioTone = settings.AudioTone;
        SelectedAudioVoice = settings.AudioVoice;
        _loadingSettings = false;
        InitAudio();
        OpenDatabase();
        LoadExercises();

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

    private void LoadExercises()
    {
        _baseList.Clear();
        _overridesStore ??= new ExerciseOverridesStore(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BrakeTrainerPro", "ajustes-exercicios.json"));
        try
        {
            _overrides = _overridesStore.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _overrides = new Dictionary<string, ExerciseOverride>();
            SetStatus($"Ajustes de exercícios não lidos: {ex.Message}", isError: true);
        }

        try
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "Exercises");
            _baseList.AddRange(ExerciseLoader.LoadDirectory(dir));
        }
        catch (InvalidDataException ex)
        {
            SetStatus($"Exercício inválido: {ex.Message}", isError: true);
        }

        // Trechos importados de telemetria ficam em pastas por pista, na pasta de dados do usuário.
        string trechosRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BrakeTrainerPro", "trechos");
        if (Directory.Exists(trechosRoot))
        {
            foreach (string sub in Directory.GetDirectories(trechosRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    _baseList.AddRange(ExerciseLoader.LoadDirectory(sub));
                }
                catch (InvalidDataException ex)
                {
                    SetStatus($"Trecho inválido em {Path.GetFileName(sub)}: {ex.Message}", isError: true);
                }
            }
        }

        RebuildOptions(null);
    }

    /// <summary>Monta a lista de treinos a partir dos exercícios base e dos ajustes do usuário.</summary>
    private void RebuildOptions(string? keepId)
    {
        TrainingOptions.Clear();
        foreach (ExerciseDefinition baseEx in _baseList)
        {
            ExerciseDefinition ex = ApplyOverride(baseEx);
            TrainingOptions.Add(new TrainingOption($"{ex.Name} ({ex.TotalSeconds:0} s)", ex.ToReferenceCurve(), ex));
        }

        foreach (ReferenceCurve c in ReferenceCurve.Presets())
        {
            TrainingOptions.Add(new TrainingOption($"Curva livre: {c.Name} (sem nota)", c, null));
        }

        SelectedOption = TrainingOptions.FirstOrDefault(o => o.Exercise?.Id == keepId) ?? TrainingOptions.FirstOrDefault();
    }

    private ExerciseDefinition ApplyOverride(ExerciseDefinition baseEx)
    {
        if (!_overrides.TryGetValue(baseEx.Id, out ExerciseOverride? o))
        {
            return baseEx;
        }

        try
        {
            return ExerciseOverrides.Apply(baseEx, o);
        }
        catch (InvalidDataException ex)
        {
            SetStatus($"Ajuste de '{baseEx.Name}' ignorado: {ex.Message}", isError: true);
            return baseEx;
        }
    }

    partial void OnSelectedOptionChanged(TrainingOption? value)
    {
        LoadEditor(value?.Exercise);
        LoadTrack(value?.Exercise);
        ClearChartWhenIdle();
    }

    partial void OnInteractiveModeChanged(bool value) => ClearChartWhenIdle();

    partial void OnShowGhostChanged(bool value) => ClearChartWhenIdle();

    partial void OnProvaModeChanged(bool value) => ClearChartWhenIdle();

    partial void OnMemoriaModeChanged(bool value) => ClearChartWhenIdle();

    /// <summary>Some com o gráfico da tentativa anterior quando nada está rodando: o que ficou na tela não corresponde mais ao treino escolhido.</summary>
    private void ClearChartWhenIdle()
    {
        if (!IsRecording)
        {
            Chart = null;
        }
    }

    /// <summary>Carrega o traçado da pista quando o treino veio de telemetria importada.</summary>
    private void LoadTrack(ExerciseDefinition? ex)
    {
        StopReplay();
        ReplayText = string.Empty;
        MapState = null;
        Track2D = null;
        if (ex is null || ex.Track is not string slug || ex.TrackStartM is not double zoneStart || ex.TrackEndM is not double zoneEnd)
        {
            return;
        }

        if (!_trackCache.TryGetValue(slug, out TrackReplay? track))
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BrakeTrainerPro", "tracados", slug + ".json");
            track = File.Exists(path) ? TrackReplay.FromJson(File.ReadAllText(path)) : null;
            _trackCache[slug] = track;
        }

        if (track is not null)
        {
            MapState = new TrackMapState(track, zoneStart, zoneEnd, null, null);
            Track2D = new Track2DState(track, zoneStart, zoneEnd, null, null, Array.Empty<ColorSegment>());
        }
    }

    [RelayCommand]
    private void ToggleReplay()
    {
        if (Replaying)
        {
            StopReplay();
            return;
        }

        if (MapState is not { } map)
        {
            SetStatus("O replay está disponível para treinos importados de telemetria.", isError: true);
            return;
        }

        if (IsRecording)
        {
            SetStatus("Pare a tentativa antes de ver o replay.", isError: true);
            return;
        }

        _replayTrack = map.Track;
        // Começa 150 m antes da zona e termina 60 m depois.
        _replayStartT = map.Track.TimeAtDistance(Math.Max(0, map.ZoneStartM - 150));
        _replayEndT = map.Track.TimeAtDistance(map.ZoneEndM + 60);
        _replayClock = Stopwatch.GetTimestamp();
        _replayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _replayTimer.Tick += (_, _) => ReplayStep();
        _replayTimer.Start();
        Replaying = true;
        ReplayLabel = "Parar replay";
        ReplayStep();
    }

    [RelayCommand]
    private void ToggleAttemptReplay()
    {
        if (AttemptReplaying)
        {
            StopAttemptReplay("Replay da tentativa encerrado.");
            return;
        }

        if (_lastAttempt is not { } last || last.Frames.Count < 2)
        {
            SetStatus("Não há tentativa interativa para repetir.", isError: true);
            return;
        }

        if (IsRecording)
        {
            SetStatus("Pare a tentativa antes de ver o replay.", isError: true);
            return;
        }

        StopReplay();
        _attemptClock = Stopwatch.GetTimestamp();
        _attemptTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _attemptTimer.Tick += (_, _) => AttemptReplayStep();
        _attemptTimer.Start();
        AttemptReplaying = true;
        AttemptReplayLabel = "Parar replay da tentativa";
        AttemptReplayStep();
    }

    /// <summary>Um quadro do replay: seu carro (verde) e o piloto (azul) no mapa, e a perspectiva do seu carro.</summary>
    private void AttemptReplayStep()
    {
        if (_lastAttempt is not { } last)
        {
            StopAttemptReplay(null);
            return;
        }

        IReadOnlyList<ReplayFrame> frames = last.Frames;
        double elapsed = (Stopwatch.GetTimestamp() - _attemptClock) / (double)Stopwatch.Frequency;
        double tau = frames[0].T + elapsed;
        if (tau > frames[^1].T)
        {
            StopAttemptReplay("Replay da tentativa encerrado.");
            return;
        }

        int lo = 0;
        int hi = frames.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (frames[mid].T <= tau) lo = mid; else hi = mid - 1;
        }

        ReplayFrame f = frames[lo];
        TrackReplay track = last.Track;
        double userHeading = track.HeadingAtDistance(f.UserM);
        if (MapState is not null)
        {
            MapState = MapState with
            {
                Car = track.AtDistance(f.UserM),
                CarHeading = userHeading,
                PilotCar = track.AtDistance(f.PilotM),
                PilotHeading = track.HeadingAtDistance(f.PilotM),
                Segments = _colorSegs.ToList(),
            };
        }

        Track2D = new Track2DState(track,
            last.Setup.StartM + last.Setup.ZoneStartRelM,
            last.Setup.StartM + last.Setup.ZoneEndRelM,
            f.UserM, userHeading, _colorSegs.ToList());
        ReplayText = $"Replay da tentativa: você {f.UserKmh:0} km/h · freio {f.UserPct:0}% · piloto {f.PilotKmh:0} km/h · freio {f.PilotPct:0}%";
    }

    private void StopAttemptReplay(string? message)
    {
        _attemptTimer?.Stop();
        _attemptTimer = null;
        AttemptReplaying = false;
        AttemptReplayLabel = "Replay da sua tentativa";
        if (MapState is not null)
        {
            MapState = MapState with { Car = null, CarHeading = null, PilotCar = null, PilotHeading = null };
        }

        if (Track2D is not null)
        {
            Track2D = Track2D with { CarM = null, CarHeading = null };
        }

        if (message is not null)
        {
            ReplayText = message;
        }
    }

    private void ReplayStep()
    {
        if (_replayTrack is null || MapState is null)
        {
            StopReplay();
            return;
        }

        double t = _replayStartT + (Stopwatch.GetTimestamp() - _replayClock) / (double)Stopwatch.Frequency;
        if (t >= _replayEndT)
        {
            StopReplay();
            return;
        }

        ReplaySample car = _replayTrack.AtTime(t);
        MapState = MapState with { Car = car, CarHeading = _replayTrack.HeadingAt(t) };
        ReplayText = $"Replay: {car.SpeedKmh:0} km/h · freio {car.BrakePct:0}%";
    }

    private void StopReplay()
    {
        if (_replayTimer is not null)
        {
            _replayTimer.Stop();
            _replayTimer = null;
        }

        bool wasReplaying = Replaying;
        Replaying = false;
        ReplayLabel = "Replay da frenagem";
        if (wasReplaying && MapState is not null)
        {
            MapState = MapState with { Car = null, CarHeading = null };
            ReplayText = "Replay encerrado.";
        }
    }

    private void LoadEditor(ExerciseDefinition? ex)
    {
        EditStatus = string.Empty;
        if (ex is null)
        {
            EditHint = "Curva livre: não tem ajustes.";
            EditDuration = EditTolerance = EditRepetitions = EditRest = EditTarget = string.Empty;
            return;
        }

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        EditDuration = ex.DurationSeconds.ToString("0.0", ci);
        EditTolerance = ex.TolerancePp.ToString("0.0", ci);
        EditRepetitions = ex.Repetitions.ToString(ci);
        EditRest = ex.RestSeconds.ToString("0.0", ci);
        EditTarget = ex.TargetPercent.ToString("0.0", ci);
        EditHint = ex.Type switch
        {
            ExerciseTypes.PressaoFixa => "Duração, alvo, tolerância, repetições e descanso.",
            ExerciseTypes.Curva => "A forma da curva vem do JSON. Ajuste tolerância, repetições e descanso.",
            ExerciseTypes.Aleatoria => "Os alvos são sorteados a cada tentativa. Ajuste tolerância, repetições e descanso.",
            _ => "Tempo de reação. Ajuste tolerância, repetições e descanso.",
        };
    }

    private static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.GetCultureInfo("pt-BR"), out value);

    [RelayCommand]
    private void SaveExerciseOverride()
    {
        if (SelectedOption?.Exercise is not ExerciseDefinition current || _overridesStore is null)
        {
            return;
        }

        ExerciseDefinition? baseEx = _baseList.FirstOrDefault(b => b.Id == current.Id);
        if (baseEx is null)
        {
            return;
        }

        if (!TryParseNumber(EditTolerance, out double tol) || !TryParseNumber(EditRest, out double rest)
            || !int.TryParse(EditRepetitions.Trim(), out int reps))
        {
            EditStatus = "Use números válidos (ex.: 3,0).";
            return;
        }

        bool fixedPressure = baseEx.Type == ExerciseTypes.PressaoFixa;
        double? duration = null, target = null;
        if (fixedPressure)
        {
            if (!TryParseNumber(EditDuration, out double d) || !TryParseNumber(EditTarget, out double t))
            {
                EditStatus = "Use números válidos (ex.: 3,0).";
                return;
            }

            duration = d;
            target = t;
        }

        var o = new ExerciseOverride(
            DuracaoSegundos: duration,
            ToleranciaPp: tol,
            Repeticoes: reps,
            DescansoSegundos: rest,
            PressaoAlvo: target);
        try
        {
            ExerciseOverrides.Apply(baseEx, o);
        }
        catch (InvalidDataException ex)
        {
            EditStatus = $"Valor fora do permitido: {ex.Message}";
            return;
        }

        _overrides[baseEx.Id] = o;
        SaveOverrides(baseEx.Id, "Ajuste salvo. Vale para a próxima tentativa.");
    }

    [RelayCommand]
    private void ResetExerciseOverride()
    {
        if (SelectedOption?.Exercise is not ExerciseDefinition current)
        {
            return;
        }

        _overrides.Remove(current.Id);
        SaveOverrides(current.Id, "Valores padrão restaurados.");
    }

    private void SaveOverrides(string keepId, string message)
    {
        try
        {
            _overridesStore!.Save(_overrides);
            RebuildOptions(keepId);
            EditStatus = message;
        }
        catch (IOException ex)
        {
            EditStatus = $"Não foi possível salvar: {ex.Message}";
        }
    }

    /// <summary>Importa um arquivo .ibt do iRacing: extrai as frenagens da primeira volta completa e vira exercícios.</summary>
    [RelayCommand]
    private void ImportTelemetry()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolha um arquivo de telemetria do iRacing",
            Filter = "Telemetria do iRacing (*.ibt)|*.ibt",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            string track = BrakeZoneExtractor.TrackFromFileName(dialog.FileName);
            var all = IbtReader.ReadSamples(dialog.FileName).ToList();
            var found = BrakeZoneExtractor.FastestLapWithBraking(all);
            if (found is null)
            {
                SetStatus("Nenhuma volta completa com frenagem neste arquivo.", isError: true);
                return;
            }

            string slug = BrakeZoneExtractor.Slug(track);
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BrakeTrainerPro", "trechos", slug);
            Directory.CreateDirectory(dir);
            int index = 1;
            foreach (BrakeZone zone in found.Value.Zones)
            {
                File.WriteAllText(Path.Combine(dir, $"{slug}-{index:00}.json"),
                    BrakeZoneExtractor.ToExerciseJson(zone, track, index, slug));
                index++;
            }

            // Traçado da volta para o mapa: fica fora da pasta de trechos, que é lida como exercícios.
            TrackReplay? replay = TrackReplay.FromLap(all.Where(s => s.Lap == found.Value.Lap).ToList());
            if (replay is not null)
            {
                string tracados = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BrakeTrainerPro", "tracados");
                Directory.CreateDirectory(tracados);
                File.WriteAllText(Path.Combine(tracados, slug + ".json"), replay.ToJson());
                _trackCache.Remove(slug);
            }

            LoadExercises();
            SetStatus($"{found.Value.Zones.Count} frenagens importadas da volta {found.Value.Lap} ({found.Value.LapTimeSeconds:0.00} s, a mais rápida limpa) de {track} (volta {found.Value.Lap}). Estão na Biblioteca.");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            SetStatus($"Não foi possível importar: {ex.Message}", isError: true);
        }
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

        ConnectedPedalText = value.Name;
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
            SetSensor(PedalKind.Potentiometer);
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
        _reader.SampleCaptured += OnSampleCaptured;
        _reader.Start();
        UpdateCalibrationTexts();
    }

    partial void OnSelectedAxisChanged(AxisInfo? value)
    {
        UpdateAxisRows();
    }

    partial void OnIsLoadCellChanged(bool value) => OnSensorToggled(PedalKind.LoadCell, value);

    partial void OnIsPotentiometerChanged(bool value) => OnSensorToggled(PedalKind.Potentiometer, value);

    partial void OnIsHallChanged(bool value) => OnSensorToggled(PedalKind.Hall, value);

    private bool _sensorBusy;

    /// <summary>Exatamente um tipo de sensor fica marcado por vez.</summary>
    private void SetSensor(PedalKind kind)
    {
        _sensorBusy = true;
        try
        {
            IsPotentiometer = kind == PedalKind.Potentiometer;
            IsLoadCell = kind == PedalKind.LoadCell;
            IsHall = kind == PedalKind.Hall;
        }
        finally
        {
            _sensorBusy = false;
        }
    }

    private void OnSensorToggled(PedalKind kind, bool value)
    {
        if (_sensorBusy)
        {
            return;
        }

        if (value)
        {
            SetSensor(kind);
        }
        else if (!IsPotentiometer && !IsLoadCell && !IsHall)
        {
            SetSensor(kind);
        }

        UpdateCalibrationTexts();
    }

    partial void OnInvertedChanged(bool value) => UpdateCalibrationTexts();

    partial void OnDeadzoneLowPercentChanged(double value) => UpdateCalibrationTexts();

    partial void OnDeadzoneHighPercentChanged(double value) => UpdateCalibrationTexts();

    private PedalKind CurrentKind => IsLoadCell ? PedalKind.LoadCell : IsHall ? PedalKind.Hall : PedalKind.Potentiometer;

    /// <summary>Lê a amostra mais recente e atualiza a interface. Chamado a ~30 Hz pela janela.</summary>
    public void Tick()
    {
        if (IsCountingDown)
        {
            TickCountdown();
            return;
        }

        if (IsResting)
        {
            TickRest();
            return;
        }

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
        BrakeKindText = CurrentKind switch
        {
            PedalKind.LoadCell => "Força (célula de carga)",
            PedalKind.Hall => "Posição (sensor Hall)",
            _ => "Posição (potenciômetro)",
        };

        if (IsRecording)
        {
            UpdateTrial();
        }
    }

    private void OnSampleCaptured(PedalSample sample) => _recording?.TryCapture(sample);

    /// <summary>Inicia uma sessão do treino selecionado (uma ou mais tentativas).</summary>
    [RelayCommand]
    private void StartRecording()
    {
        if (IsSessionActive)
        {
            // Sessão com repetições: o botão começa a próxima tentativa (com contagem), uma de cada vez.
            if (!IsRecording && !IsCountingDown && _session is { HasRemainingAttempts: true })
            {
                StartCountdown();
            }

            return;
        }

        if (_reader is null || _reader.Status != ReaderStatus.Connected || SelectedAxis is null)
        {
            SetStatus("Conecte o pedal e selecione o eixo do freio antes de iniciar o treino.", isError: true);
            return;
        }

        TrainingOption? option = SelectedOption ?? TrainingOptions.FirstOrDefault();
        if (option is null)
        {
            SetStatus("Nenhum treino disponível.", isError: true);
            return;
        }

        if (CurrentCalibrationOrNull() is null)
        {
            SetStatus("Calibração inválida. Refaça a calibração antes de treinar.", isError: true);
            return;
        }

        _recOption = option;
        _recEx = option.Exercise;
        _recTolerance = _recEx?.TolerancePp ?? DefaultTolerancePp;
        _session = _recEx is null ? null : new ExerciseSession(_recEx);
        IsSessionActive = true;
        ScoreText = string.Empty;
        IndicatorsText = string.Empty;
        TipsText = string.Empty;
        StartDbSession(option);
        StartCountdown();
    }

    /// <summary>Contagem de 3 segundos antes de cada tentativa. O tempo de preparação não entra na nota.</summary>
    private void StartCountdown()
    {
        IsResting = false;
        IsCountingDown = true;
        _countdownShown = -1;
        _countdownEndTicks = Stopwatch.GetTimestamp() + 3 * Stopwatch.Frequency;
        DeviationText = "Prepare-se.";
        DeviationBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];
        SetStatus("Prepare-se: a tentativa começa após a contagem.");
    }

    /// <summary>"Tentativa N de M · " durante uma sessão com repetições; vazio no treino livre.</summary>
    private string SessionLabel() => _session is null
        ? string.Empty
        : $"Tentativa {_session.NextAttemptNumber} de {_session.Repetitions} · ";

    private void TickCountdown()
    {
        double remaining = (_countdownEndTicks - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency;
        if (remaining > 0)
        {
            int sec = (int)Math.Ceiling(remaining);
            if (sec != _countdownShown)
            {
                _countdownShown = sec;
                DeviationText = $"{SessionLabel()}começa em {sec}";
                SignalVisible = true;
                SignalActive = false;
                SignalText = sec.ToString(CultureInfo.InvariantCulture);
                CoachCue cue = sec switch
                {
                    >= 3 => CoachCue.Contagem3,
                    2 => CoachCue.Contagem2,
                    _ => CoachCue.Contagem1,
                };
                ActiveCoach?.SpeakNow(cue);
            }

            return;
        }

        IsCountingDown = false;
        ActiveCoach?.SpeakNow(CoachCue.Comece);
        BeginAttempt();
    }

    /// <summary>Cria a sessão no banco antes da primeira tentativa. Falha aqui não impede o treino.</summary>
    private void StartDbSession(TrainingOption option)
    {
        _sessionDbId = 0;
        _sessionProva = ProvaMode && option.Exercise is not null;
        // Prova já esconde o feedback; memória só vale fora da prova.
        _sessionMemoria = !_sessionProva && MemoriaMode && option.Exercise is not null;
        _sessionSamples = new List<IReadOnlyList<(double T, double Pct)>>();
        ProvaActive = _sessionProva;
        if (_repo is null || SelectedDevice is null)
        {
            return;
        }

        try
        {
            long deviceId = _repo.EnsureDevice(SelectedDevice.Id, SelectedDevice.Name, SelectedDevice.VendorId, SelectedDevice.ProductId);
            AxisCalibration? cal = CurrentCalibrationOrNull();
            long? calId = cal is null ? null : _repo.SaveCalibration(deviceId, CurrentKind, cal);
            if (option.Exercise is { } ex)
            {
                _repo.EnsureExercise(ex);
            }

            _sessionDbId = _repo.StartSession(_userDbId, deviceId, calId, option.Exercise?.Id, option.Exercise?.Name ?? option.Name, DateTime.Now, _sessionProva ? "prova" : _sessionMemoria ? "memoria" : "treino");
        }
        catch (Exception ex)
        {
            SetStatus($"Sessão não gravada no histórico: {ex.Message}", isError: true);
        }
    }

    /// <summary>Começa a gravação de uma tentativa com a configuração atual.</summary>
    private void BeginAttempt()
    {
        StopReplay();
        StopAttemptReplay(null);
        _lastAttempt = null;
        AttemptReplayAvailable = false;
        AxisCalibration? cal = CurrentCalibrationOrNull();
        int axisIndex = _reader is null || SelectedAxis is null
            ? -1
            : _reader.Axes.ToList().FindIndex(a => a.Id == SelectedAxis.Id);
        if (cal is null || axisIndex < 0 || _recOption is null)
        {
            SetStatus("Não foi possível iniciar a tentativa: verifique dispositivo, eixo e calibração.", isError: true);
            EndSession();
            return;
        }

        // Sorteio e reação: cada tentativa tem o seu desenho. Demais exercícios usam o JSON direto.
        _recInstance = _recEx is null ? null : ExerciseInstantiator.Instantiate(_recEx, Random.Shared.Next());
        ReferenceCurve curve = _recInstance is null ? _recOption.Curve : _recInstance.Concrete.ToReferenceCurve();
        SetupInteractive();
        _colorSegs.Clear();
        if (_recInteractive && _recSetup is { } window)
        {
            // Duração fixa pela janela; a referência real é calculada pela posição do carro.
            curve = new ReferenceCurve(curve.Name, new[]
            {
                new CurvePoint(0, 0),
                new CurvePoint(InteractiveBrake.EstimateDuration(window) + TailSeconds + 1, 0),
            });
        }
        _recSignal = _recInstance?.SignalSeconds;
        _signalFired = false;
        SignalVisible = _recSignal is not null;
        DiagnosisText = string.Empty;
        SignalActive = false;
        SignalText = "Aguarde o sinal…";
        BarInside = true;
        _recording?.Stop();
        // Interativo: grava até o fim da janela e encerra pelo pedal solto (InteractiveDone). Demais: duração do treino + cauda.
        _recording = new BrakeRecording(axisIndex, Stopwatch.GetTimestamp(), Stopwatch.Frequency,
            _recInteractive ? InteractiveBrake.MaxDurationSeconds : curve.Duration + TailSeconds);
        _recCurve = curve;
        _recCal = cal;
        _recIndex = 0;
        _userPts = new List<Point>();
        _errorPts = new List<Point>();
        int nextNo = _session?.NextAttemptNumber ?? 1;
        bool hideRef = _sessionMemoria && MemoryMode.ShouldHideReference(nextNo, MemoryMode.DefaultStartRepetition);
        _blindAttempt = _sessionProva || hideRef;
        ProvaActive = _blindAttempt;
        _interactiveRefVisible = !hideRef;
        _markStartT = null;
        _markEndT = null;
        _lastPressT = null;
        _pedalDown = false;
        if (_recInteractive && _recSetup is { } pre && _recTrack is not null)
        {
            // Frenagem da referência desde o início, no tempo do piloto; o carro e a pressão do usuário aparecem por cima.
            IReadOnlyList<(double T, double Pct)> timeline = InteractiveBrake.NominalTimeline(pre, _recTrack);
            _refPts = hideRef ? new List<Point>() : timeline.Select(p => new Point(p.T, p.Pct)).ToList();
            (_markStartT, _markEndT) = InteractiveBrake.BrakeWindow(timeline);
        }
        else
        {
            _refPts = hideRef ? new List<Point>() : SampleCurve(curve);
        }
        ActiveCoach?.Reset();
        IsResting = false;
        IsRecording = true;
        _tone?.Update(PitchMapper.ReferenceHz, AudioTone && !_blindAttempt);
        ProvaTimerText = _blindAttempt ? $"Cronômetro: 0,0 s / {curve.Duration:0} s" : string.Empty;
        LoadGhost();
        IsPaused = false;
        CanExport = false;
        DeviationText = "Acompanhe a curva.";
        DeviationBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];
        int number = _session?.NextAttemptNumber ?? 1;
        int total = _session?.Repetitions ?? 1;
        TrialText = _session is null
            ? $"Treino em andamento: {curve.Name}."
            : $"Tentativa {number} de {total} em andamento: {curve.Name}.";
        if (_recInteractive && _recSetup is { } entry)
        {
            TrialText += $" Modo interativo: o carro chega à curva a {entry.EntrySpeedMs * 3.6:0} km/h. Pedal 100% = {entry.MaxDecelMs2:0.0} m/s² de desaceleração.";
            UpdateInteractiveView();
        }
        Chart = new ChartSnapshot(curve.Duration, _recTolerance, _refPts, _userPts, _errorPts, _ghostPts, hideRef, Cursor: 0, MarkStart: _markStartT, MarkEnd: _markEndT);
        string provaNote = _sessionProva ? " Modo prova: sem avisos, cores nem fantasma; o cronômetro aparece acima." : string.Empty;
        string memNote = hideRef ? " Modo memória: a referência some nesta tentativa." : string.Empty;
        string guia = hideRef ? "Sem referência visual nesta tentativa." : "Pise seguindo a curva azul.";
        SetStatus($"Tentativa {number} iniciada. {guia}{_ghostNote}{provaNote}{memNote}");
    }

    [RelayCommand]
    private void TogglePause()
    {
        _tone?.Silence();
        if (_recording is null || !IsRecording)
        {
            return;
        }

        if (IsPaused)
        {
            _recording.Resume(Stopwatch.GetTimestamp());
            IsPaused = false;
            SetStatus("Retomado. O tempo pausado não entrou na tentativa.");
        }
        else
        {
            _recording.Pause(Stopwatch.GetTimestamp());
            IsPaused = true;
            SetStatus("Pausado. Nada é gravado até retomar.");
        }
    }

    /// <summary>Descarta a tentativa atual (não pontuada) e começa de novo.</summary>
    [RelayCommand]
    private void RestartAttempt()
    {
        if (!IsRecording)
        {
            return;
        }

        _recording?.Stop();
        BeginAttempt();
        SetStatus("Tentativa reiniciada. A anterior foi descartada e não entrou na nota.");
    }

    /// <summary>Finaliza a sessão. A tentativa em andamento, se houver, é descartada.</summary>
    [RelayCommand]
    private void StopRecording()
    {
        if (!IsSessionActive)
        {
            return;
        }

        if (IsRecording)
        {
            _recording?.Stop();
            _tone?.Silence();
            IsRecording = false;
            IsPaused = false;
            SetStatus("Treino finalizado. A tentativa em andamento foi descartada.");
        }
        else
        {
            SetStatus("Treino finalizado.");
        }

        IsResting = false;
        IsCountingDown = false;
        EndSession();
        ActiveCoach?.SpeakNow(CoachCue.Finalizado);
    }

    private void EndSession()
    {
        IsSessionActive = false;
        IsResting = false;
        IsCountingDown = false;
        IsRecording = false;
        IsPaused = false;
        if (_session is { Attempts.Count: > 0 })
        {
            TrialText = _session.Summary();
        }

        CanExport = _recording is not null;
    }

    [RelayCommand]
    private void ExportCsv()
    {
        if (_recording is null || _recCurve is null || _recCal is null)
        {
            SetStatus("Nenhum treino gravado para exportar.", isError: true);
            return;
        }

        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BrakeTrainerPro", "exports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"tentativa-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            string csv = RecordingExport.ToCsv(_recording.ReadFrom(0), _recCal, _recCurve);
            File.WriteAllText(file, csv, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            SetStatus($"CSV exportado: {file}");
        }
        catch (IOException ex)
        {
            SetStatus($"Não foi possível exportar: {ex.Message}", isError: true);
        }
    }

    private static List<Point> SampleCurve(ReferenceCurve curve)
    {
        var pts = new List<Point>();
        const double step = 0.02;
        for (double t = 0; t < curve.Duration; t += step)
        {
            pts.Add(new Point(t, curve.ValueAt(t)));
        }

        pts.Add(new Point(curve.Duration, curve.ValueAt(curve.Duration)));
        return pts;
    }

    /// <summary>Lê só as amostras novas gravadas desde a última vez e atualiza o gráfico e o desvio atual.</summary>
    private void UpdateTrial()
    {
        if (_recording is null || _recCurve is null || _recCal is null)
        {
            return;
        }

        List<(double T, int Raw)> fresh = _recording.ReadFrom(_recIndex);
        bool changed = false;
        for (int i = 0; i < fresh.Count; i++)
        {
            int globalIndex = _recIndex + i;
            var (t, raw) = fresh[i];
            double pct = _recCal.Percent(raw);
            double reference = _recInteractive && _car is not null && _recSetup is not null
                ? AdvanceInteractive(t, pct)
                : _recCurve.ValueAt(t);
            if (_recSignal is double sig && !_signalFired && t >= sig)
            {
                _signalFired = true;
                SignalActive = true;
                SignalText = "FREIE!";
                ActiveCoach?.SpeakNow(CoachCue.Sinal);
            }

            (_blindAttempt || !CoachActive(t) ? null : ActiveCoach)?.Update(t, pct, reference, _recTolerance, ReferenceTrend(_recCurve, t));
            if (_recInteractive)
            {
                _pedalDown = pct >= PressPct;
                if (_pedalDown)
                {
                    _lastPressT = t;
                }
            }

            // Cor da linha: verde dentro da tolerância, vermelho fora. Prova e memória não mostram cor.
            if (_recInteractive && _car is not null && _recSetup is not null && !_blindAttempt)
            {
                AddColorSample(_recSetup.StartM + _car.Position, Deviation.Classify(pct, reference, _recTolerance) == DeviationZone.Inside);
            }
            if (globalIndex % PlotDecimation != 0)
            {
                continue;
            }

            if (!_blindAttempt) _userPts.Add(new Point(t, pct));
            if (_blindAttempt) ProvaTimerText = $"Cronômetro: {t:0.0} s / {_recCurve.Duration:0} s";
            changed = true;

            DeviationZone zone = Deviation.Classify(pct, reference, _recTolerance);
            if (zone != DeviationZone.Inside)
            {
                if (!_blindAttempt) _errorPts.Add(new Point(t, pct));
            }

            ShowDeviation(pct, reference, zone);
        }

        _recIndex += fresh.Count;
        if (fresh.Count > 0)
        {
            // Barra de tempo: a linha anda com a última amostra. O snapshot é um record que compara por valor
            // e reusa as mesmas listas, por isso o aviso explícito para a tela redesenhar.
            Chart = new ChartSnapshot(_recCurve.Duration, _recTolerance, _refPts, _userPts, _errorPts, _ghostPts,
                Cursor: fresh[^1].T, MarkStart: _markStartT, MarkEnd: _markEndT);
            OnPropertyChanged(nameof(Chart));
        }

        if (_recInteractive && _car is not null)
        {
            UpdateInteractiveView();
            if (fresh.Count > 0 && InteractiveDone(fresh[^1].T))
            {
                _recording.Stop();
            }
        }

        if (!_recording.IsActive)
        {
            FinishAttempt();
        }
    }

    /// <summary>
    /// Fantasma: a melhor tentativa do mesmo exercício. Só para desenho fixo (pressão fixa e curva);
    /// nos sorteados e de reação cada tentativa tem outro desenho, e a comparação enganaria.
    /// </summary>
    private void LoadGhost()
    {
        _ghostPts = new List<Point>();
        _ghostNote = string.Empty;
        if (!ShowGhost || _blindAttempt || _repo is null || _recEx is null || _recEx.IsRandom || _recEx.IsReaction)
        {
            return;
        }

        try
        {
            GhostAttempt? ghost = _repo.BestAttempt(_recEx.Id);
            if (ghost is null) return;
            _ghostPts = ghost.Samples.Select(p => new Point(p.T, p.Pressure)).ToList();
            _ghostNote = $" Fantasma tracejado: sua melhor tentativa deste exercício (nota {ghost.Score:0}).";
        }
        catch (Exception ex)
        {
            SetStatus($"Fantasma indisponível: {ex.Message}", isError: true);
        }
    }

    /// <summary>
    /// Fim das repetições: nota de consistência (exercícios de desenho fixo) e as curvas sobrepostas no gráfico.
    /// </summary>
    private void ShowConsistency()
    {
        if (_recEx is null || _recEx.IsRandom || _recEx.IsReaction || _recCurve is null)
        {
            return;
        }

        ConsistencyResult? cons = ConsistencyScore.Compute(_sessionSamples, _recCurve.Duration);
        if (cons is null)
        {
            return;
        }

        var overlays = _sessionSamples
            .Select(a => (IReadOnlyList<Point>)a.Select(p => new Point(p.T, p.Pct)).ToList())
            .ToList();
        Chart = new ChartSnapshot(_recCurve.Duration, _recTolerance, _refPts, new List<Point>(), new List<Point>(),
            null, false, overlays);
        if (_sessionDbId != 0 && _repo is not null)
        {
            try
            {
                _repo.SetSessionConsistency(_sessionDbId, cons.Grade);
            }
            catch (Exception ex)
            {
                SetStatus($"Consistência não gravada: {ex.Message}", isError: true);
            }
        }

        TrialText = $"Consistência: {cons.Grade:0}/100 (desvio médio de {cons.MeanRmsPp:0.0} pp entre as {_sessionSamples.Count} tentativas).";
    }

    /// <summary>Sentido da referência em torno de t: +1 sobe, −1 desce, 0 estável (limiar 1 pp em 0,5 s).</summary>
    /// <summary>
    /// Verdadeiro enquanto a referência ainda vale. Depois do fim da curva (ou depois que o carro para/chega ao fim),
    /// o coach não corrige mais a pressão: senão fala "Aumente a pressão" quando o usuário já soltou o freio.
    /// </summary>
    private bool CoachActive(double t)
    {
        if (_recInteractive && _car is not null)
        {
            double? done = _car.ReachedEndT ?? _car.StoppedAtT;
            return done is not double d || t <= d;
        }

        return _recCurve is null || t <= _recCurve.Duration;
    }

    /// <summary>
    /// Tentativa interativa acaba depois que o carro chega ao fim da janela ou para, e o freio fica solto por 2,5 s.
    /// Com o pedal apertado a tentativa continua, mesmo com o carro parado.
    /// </summary>
    private bool InteractiveDone(double t)
    {
        if (_car is null || _pedalDown)
        {
            return false;
        }

        double? carDone = _car.ReachedEndT ?? _car.StoppedAtT;
        if (carDone is not double cd)
        {
            return false;
        }

        if (t >= cd + MaxAfterStopSeconds)
        {
            return true;
        }

        if (_pedalDown)
        {
            return false;
        }

        double release = Math.Max(_lastPressT ?? 0, cd);
        return t >= release + TailSeconds;
    }

    /// <summary>Acrescenta a posição atual ao trecho colorido, unindo com o anterior quando a cor é a mesma.</summary>
    private void AddColorSample(double d, bool good)
    {
        if (_colorSegs.Count == 0)
        {
            _colorSegs.Add(new ColorSegment(d, d, good));
            return;
        }

        ColorSegment last = _colorSegs[^1];
        if (last.Good == good)
        {
            _colorSegs[^1] = last with { EndM = d };
        }
        else
        {
            _colorSegs.Add(new ColorSegment(last.EndM, d, good));
        }
    }

    /// <summary>Prepara o carro para a tentativa (só trechos importados com o modo interativo ligado).</summary>
    private void SetupInteractive()
    {
        _recInteractive = false;
        _recSetup = null;
        _recTrack = null;
        _car = null;
        _interactivePct = 0;
        if (!InteractiveMode || _recEx is not { } ex || MapState?.Track is not { } track)
        {
            return;
        }

        if (ex.IsRandom || ex.IsReaction || ex.TrackStartM is not double s || ex.TrackEndM is not double e)
        {
            return;
        }

        InteractiveSetup? setup = InteractiveBrake.Build(track, s, e);
        if (setup is null)
        {
            return;
        }

        _recInteractive = true;
        _recSetup = setup;
        _recTrack = track;
        _car = new CarModel(setup.EntrySpeedMs, setup.MaxDecelMs2, setup.LengthM);
    }

    /// <summary>Avança o carro com a amostra do pedal e devolve a pressão de referência na posição atual.</summary>
    private double AdvanceInteractive(double t, double pct)
    {
        _car!.Advance(t, pct);
        _interactivePct = pct;
        return InteractiveBrake.RefAt(_recSetup!, _car.Position).Pct;
    }

    /// <summary>Mostra o carro no mapa e a leitura de velocidade e distância até o fim da zona.</summary>
    private void UpdateInteractiveView()
    {
        if (_car is null || _recSetup is null || _recTrack is null)
        {
            return;
        }

        double d = _recSetup.StartM + _car.Position;
        if (MapState is not null)
        {
            MapState = MapState with { Car = _recTrack.AtDistance(d), CarHeading = _recTrack.HeadingAtDistance(d), Segments = _colorSegs.ToList() };
        }

        Track2D = new Track2DState(
            _recTrack,
            _recSetup.StartM + _recSetup.ZoneStartRelM,
            _recSetup.StartM + _recSetup.ZoneEndRelM,
            d,
            _recTrack.HeadingAtDistance(d),
            _colorSegs.ToList());

        double toZone = Math.Max(0, _recSetup.ZoneEndRelM - _car.Position);
        string stopped = _car.StoppedAtT is not null && _car.ReachedEndT is null && toZone > 0
            ? " · PARADO antes do fim da zona"
            : string.Empty;
        ReplayText = $"Carro: {_car.Speed * 3.6:0} km/h · {toZone:0} m até o fim da zona · freio {_interactivePct:0}%{stopped}";
    }

    private static int ReferenceTrend(ReferenceCurve curve, double t)
    {
        double d = curve.ValueAt(t) - curve.ValueAt(Math.Max(0, t - 0.5));
        return d > 1 ? 1 : d < -1 ? -1 : 0;
    }

    private void ShowDeviation(double pct, double reference, DeviationZone zone)
    {
        double diff = pct - reference;
        if (_blindAttempt)
        {
            // Prova e memória: nenhum feedback de pressão durante a tentativa.
            _tone?.Silence();
            DeviationText = _sessionProva ? "Modo prova: siga a curva azul." : "Modo memória: reproduza a curva.";
            DeviationBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];
            return;
        }
        BarInside = zone == DeviationZone.Inside;
        _tone?.Update(PitchMapper.FrequencyHz(pct, reference, _recTolerance), AudioTone && IsRecording && !IsPaused);
        string resource = zone == DeviationZone.Inside ? "AccentBrush" : "AlertBrush";
        DeviationBrush = (Brush)System.Windows.Application.Current.Resources[resource];
        DeviationText = zone switch
        {
            DeviationZone.Above => $"Acima da curva: +{diff:0.0} pp",
            DeviationZone.Below => $"Abaixo da curva: {diff:0.0} pp",
            _ => $"Dentro da faixa (±{_recTolerance:0} pp)",
        };
    }

    /// <summary>Fecha a tentativa: pontua (se for exercício), registra e decide o próximo passo.</summary>
    private void FinishAttempt()
    {
        if (_recording is null || _recCurve is null || _recCal is null)
        {
            return;
        }

        IsRecording = false;
        IsPaused = false;
        CanExport = true;
        _tone?.Silence();
        AxisCalibration cal = _recCal;
        ReferenceCurve curve = _recCurve;
        List<(double T, int Raw)> all = _recording.ReadFrom(0);
        var pct = all.Select(s => (s.T, cal.Percent(s.Raw))).ToList();

        ExerciseInstantiator.Instance? interactiveInstance = null;
        if (_recInteractive && _recSetup is { } window)
        {
            // Mesma regra da tentativa ao vivo: o carro é recalculado com as amostras gravadas.
            IReadOnlyList<double> positions = InteractiveBrake.Simulate(window, pct);
            ReferenceCurve? live = InteractiveBrake.TimeCurve(curve.Name, window, pct, positions);
            if (live is not null)
            {
                curve = live;
                _recCurve = live;
                interactiveInstance = new ExerciseInstantiator.Instance(_recEx!, null, live);
            }

            if (MapState is not null)
            {
                MapState = MapState with { Car = null, CarHeading = null };
            }

            if (_recTrack is not null)
            {
                _lastAttempt = (window, _recTrack, InteractiveBrake.Frames(window, _recTrack, pct));
                AttemptReplayAvailable = true;
            }
        }

        if (_session is null)
        {
            // Curva livre: uma tentativa, sem nota. Ainda assim fica registrada no histórico.
            SaveAttemptDb(1, null, all.Select(s => (s.T, cal.Percent(s.Raw), curve.ValueAt(s.T))).ToList());
            TrialSummary summary = TrialSummaryCalculator.Summarize(
                pct.Select(p => (p.Item2, curve.ValueAt(p.T))), _recTolerance);
            TrialText = summary.Samples == 0
                ? "Treino encerrado sem amostras."
                : $"Erro médio: {summary.MeanAbsoluteError:0.0} pp · Tempo dentro de ±{_recTolerance:0} pp: {summary.PercentInsideTolerance:0}% · {summary.Samples} amostras";
            EndSession();
            ActiveCoach?.SpeakNow(CoachCue.Finalizado);
            SetStatus("Treino concluído. Exporte o CSV se quiser analisar.");
            return;
        }

        SignalVisible = false;
        AttemptResult result = _session.Record(pct, interactiveInstance ?? _recInstance ?? ExerciseInstantiator.Instantiate(_recEx!, 0));
        ShowScore(result.Score);
        _sessionSamples.Add(pct);
        bool isRecord = IsNewRecord(_recEx!.Name, result.Score.Total);
        var withRef = all.Select(s => (s.T, cal.Percent(s.Raw), curve.ValueAt(s.T))).ToList();
        // Diagnóstico só em exercícios de desenho fixo ou sorteado; reação tem dica própria.
        IReadOnlyList<string> diag = _recEx is not null && !_recEx.IsReaction
            ? Diagnosis.Analyze(pct, curve.ValueAt, _recTolerance)
            : Array.Empty<string>();
        DiagnosisText = diag.Count == 0 ? string.Empty : "Diagnóstico: " + string.Join(" ", diag);
        ScoreResult scoreToSave = result.Score with { Tips = diag.Concat(result.Score.Tips).ToList() };
        if (!SaveAttemptDb(result.Number, scoreToSave, withRef))
        {
            AddHistory(result, _recEx!);
        }
        TrialText = _session.Summary();

        if (_session.HasRemainingAttempts)
        {
            AnnounceAttemptEnd(isRecord, result.Score.Total, last: false);
            int next = _session.NextAttemptNumber;
            int total = _session.Repetitions;
            double rest = Math.Max(_session.Exercise.RestSeconds, MinRestSeconds);
            IsResting = true;
            _restEndTicks = Stopwatch.GetTimestamp() + (long)(rest * Stopwatch.Frequency);
            TrialText = $"Tentativa {result.Number} de {total} concluída · faltam {total - result.Number}. " + TrialText;
            SetStatus($"Tentativa {result.Number} de {total} concluída. A tentativa {next} começa após o descanso.");
        }
        else
        {
            AnnounceAttemptEnd(isRecord, result.Score.Total, last: true);
            EndSession();
            ShowConsistency(); // depois de EndSession, que substitui o texto pelo resumo
            SetStatus("Sessão concluída. Veja as notas e exporte o CSV se quiser analisar.");
        }
    }

    /// <summary>Novo recorde = nota acima da melhor já gravada para o exercício (ou primeira tentativa).</summary>
    private bool IsNewRecord(string exerciseName, double? total)
    {
        if (total is not double score || _repo is null)
        {
            return false;
        }

        try
        {
            double? best = _repo.PersonalBests().FirstOrDefault(b => b.ExerciseName == exerciseName)?.BestScore;
            return best is null || score > best;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void AnnounceAttemptEnd(bool isRecord, double? total, bool last)
    {
        if (ActiveCoach is null) return;
        if (isRecord)
        {
            ActiveCoach.SpeakNow(CoachCue.NovoRecorde);
        }
        else if (last)
        {
            ActiveCoach.SpeakNow(CoachCue.Finalizado);
        }
        else if (total is double t && t >= 90)
        {
            ActiveCoach.SpeakNow(CoachCue.Excelente);
        }
        else
        {
            ActiveCoach.SpeakNow(CoachCue.Concluido);
        }
    }

    private void TickRest()
    {
        double remaining = (_restEndTicks - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency;
        if (remaining > 0)
        {
            string label = _session is null ? string.Empty : $"tentativa {_session.NextAttemptNumber} de {_session.Repetitions} em ";
            DeviationText = $"Próxima: {label}{Math.Ceiling(remaining):0} s";
            DeviationBrush = (Brush)System.Windows.Application.Current.Resources["MutedBrush"];
            return;
        }

        StartCountdown();
    }

    private bool SaveAttemptDb(int number, ScoreResult? score, IReadOnlyList<(double T, double Pressure, double Reference)> samples)
    {
        if (_repo is null || _sessionDbId == 0)
        {
            return false;
        }

        try
        {
            _repo.SaveAttempt(_sessionDbId, number, score, samples, DateTime.Now);
            ReloadHistory();
            return true;
        }
        catch (Exception ex)
        {
            SetStatus($"Tentativa não gravada no histórico: {ex.Message}", isError: true);
            return false;
        }
    }

    private void OpenDatabase()
    {
        try
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BrakeTrainerPro", "brake-trainer.db");
            _db = BrakeDatabase.Open(path);
            _repo = new HistoryRepository(_db);
            _userDbId = _repo.EnsureUser(UserName);
            ReloadHistory();
        }
        catch (Exception ex)
        {
            _repo = null;
            SetStatus($"Histórico indisponível: {ex.Message}. As tentativas não serão salvas.", isError: true);
        }
    }

    /// <summary>Relê o banco: lista filtrada, filtro de exercícios, recordes e painel.</summary>
    private void ReloadHistory()
    {
        if (_repo is null)
        {
            RefreshDashboard();
            return;
        }

        RefreshExerciseFilter();
        ApplyHistoryFilter();
        RefreshRecords();
        RefreshDashboard();
    }

    private void RefreshExerciseFilter()
    {
        if (_repo is null) return;
        _suppressHistoryFilter = true;
        string? keep = SelectedHistoryExercise?.Id;
        HistoryExercises.Clear();
        HistoryExercises.Add(new FilterOption(null, "Todos os exercícios"));
        foreach ((string id, string name) in _repo.ExerciseOptions())
        {
            HistoryExercises.Add(new FilterOption(id, name));
        }

        SelectedHistoryExercise = HistoryExercises.FirstOrDefault(o => o.Id == keep) ?? HistoryExercises[0];
        SelectedHistoryPeriod ??= HistoryPeriods[0];
        _suppressHistoryFilter = false;
    }

    partial void OnSelectedHistoryExerciseChanged(FilterOption? value)
    {
        if (!_suppressHistoryFilter) ApplyHistoryFilter();
    }

    partial void OnSelectedHistoryPeriodChanged(FilterOption? value)
    {
        if (!_suppressHistoryFilter) ApplyHistoryFilter();
    }

    private HistoryFilter CurrentHistoryFilter()
    {
        DateTime? from = int.TryParse(SelectedHistoryPeriod?.Id, out int days)
            ? DateTime.Now.AddDays(-days)
            : null;
        return new HistoryFilter(SelectedHistoryExercise?.Id, from);
    }

    [RelayCommand]
    private void ApplyHistoryFilter()
    {
        if (_repo is null)
        {
            return;
        }

        try
        {
            History.Clear();
            foreach (AttemptRecord a in _repo.ListAttempts(CurrentHistoryFilter()))
            {
                string nome = a.Mode switch
                {
                    "prova" => a.ExerciseName + " · prova",
                    "memoria" => a.ExerciseName + " · memória",
                    _ => a.ExerciseName,
                };
                History.Add(new AttemptRow(a.When, nome, a.Pedal, a.Score, FormatIndicators(a.Indicators)));
            }

            HistoryStatus = $"{History.Count} tentativa(s) no filtro.";
        }
        catch (Exception ex)
        {
            SetStatus($"Não foi possível carregar o histórico: {ex.Message}", isError: true);
        }
    }

    private void RefreshRecords()
    {
        Records.Clear();
        if (_repo is null) return;
        foreach (PersonalBest pb in _repo.PersonalBests())
        {
            Records.Add(new RecordRow(pb.ExerciseName, $"{pb.BestScore:0}/100 · {pb.Attempts} tentativa(s)"));
        }
    }

    [RelayCommand]
    private void ExportHistory()
    {
        if (_repo is null)
        {
            SetStatus("Histórico indisponível para exportar.", isError: true);
            return;
        }

        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BrakeTrainerPro", "exports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"historico-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            File.WriteAllText(file, HistoryExport.ToCsv(_repo.ListAttempts(CurrentHistoryFilter())), new UTF8Encoding(true));
            SetStatus($"Histórico exportado: {file}");
        }
        catch (IOException ex)
        {
            SetStatus($"Não foi possível exportar: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void DeleteHistory()
    {
        if (_repo is null)
        {
            return;
        }

        HistoryFilter filter = CurrentHistoryFilter();
        string escopo = filter.ExerciseId is null && filter.From is null
            ? "todo o histórico"
            : "o histórico do filtro selecionado";
        var answer = System.Windows.MessageBox.Show(
            $"Apagar {escopo}? Esta ação não pode ser desfeita.",
            "Confirmar exclusão",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            int removed = _repo.DeleteAttempts(filter);
            ReloadHistory();
            SetStatus($"{removed} tentativa(s) apagada(s).");
        }
        catch (Exception ex)
        {
            SetStatus($"Não foi possível apagar: {ex.Message}", isError: true);
        }
    }

    private static string FormatIndicators(IReadOnlyList<IndicatorScore> indicators) =>
        string.Join(" · ", indicators.Select(i =>
            $"{i.Label} {(i.Score is double sc ? (sc * 100).ToString("0") : "n/d")}"));

    private void AddHistory(AttemptResult result, ExerciseDefinition ex)
    {
        string indicators = string.Join(" · ", result.Score.Indicators.Select(i =>
            $"{i.Label} {(i.Score is double sc ? (sc * 100).ToString("0") : "n/d")}"));
        History.Insert(0, new AttemptRow(
            DateTime.Now,
            ex.Name,
            SelectedDevice?.Name ?? "—",
            result.Score.Total,
            indicators));
        RefreshDashboard();
    }

    /// <summary>Atualiza os números do painel: do banco quando disponível, senão da lista em memória.</summary>
    private void RefreshDashboard()
    {
        List<double?> scores;
        int count;
        if (_repo is not null)
        {
            IReadOnlyList<AttemptRecord> all = _repo.ListAttempts();
            scores = all.Select(a => a.Score).ToList();
            count = all.Count;
        }
        else
        {
            scores = History.Select(h => h.Score).ToList();
            count = History.Count;
        }

        // Lista do mais recente para o mais antigo.
        var pts = scores.Where(v => v is not null).Select(v => v!.Value).ToList();
        LastScoreText = pts.Count > 0 ? $"{pts[0]:0}/100" : "—";
        AverageScoreText = pts.Count > 0 ? $"{pts.Average():0.0}/100" : "—";
        TrainingCountText = $"{count} tentativa(s)";
        RecentScoresText = pts.Count > 0
            ? string.Join(" · ", pts.Take(5).Reverse().Select(v => $"{v:0}"))
            : "Nenhuma tentativa ainda";
        RefreshCareer();
    }

    /// <summary>Modo carreira: nível, desafio do dia, sessão recomendada e conquistas. Lê o banco; sem banco, mostra o padrão.</summary>
    private void RefreshCareer()
    {
        if (_repo is null)
        {
            CareerNextText = "Histórico indisponível: a carreira não pode ser calculada.";
            return;
        }

        RefreshTrendOptions();
        RefreshCurveAdvice();
        try
        {
            List<CareerAttempt> attempts = _repo.ListAttempts()
                .Where(a => a.Score is not null)
                .Select(a => new CareerAttempt(a.ExerciseId ?? a.ExerciseName, a.ExerciseName, a.Score!.Value, a.When))
                .ToList();
            List<CatalogItem> catalog = TrainingOptions
                .Where(o => o.Exercise is not null)
                .Select(o => new CatalogItem(o.Exercise!.Id, o.Exercise.Name))
                .ToList();

            CareerStatus st = CareerEngine.Evaluate(attempts, catalog, DateTime.Now);
            CareerLevelText = $"Nível: {st.LevelLabel}";
            CareerNextText = st.NextLevelText;
            ChallengeText = st.Challenge is null
                ? "Sem desafio hoje."
                : $"Desafio de hoje: {st.Challenge.ExerciseName}, nota ≥ {st.Challenge.Target:0} — {(st.Challenge.Completed ? "cumprido" : "pendente")}";
            RecommendationText = st.Recommendation is null
                ? "Sem exercícios no catálogo."
                : $"Sessão recomendada: {st.Recommendation.ExerciseName}. {st.Recommendation.Reason}";
            AchievementsText = string.Join(Environment.NewLine,
                st.Achievements.Select(a => $"{(a.Unlocked ? "[x]" : "[ ]")} {a.Title}: {a.Description}"));
        }
        catch (Exception ex)
        {
            SetStatus($"Carreira não calculada: {ex.Message}", isError: true);
        }
    }

    private void ShowScore(ScoreResult result)
    {
        ScoreText = result.Total is double total
            ? $"Nota: {total:0}/100"
            : "Nota: —";
        IndicatorsText = string.Join(" · ", result.Indicators.Select(i =>
            $"{i.Label} {(i.Score is double sc ? (sc * 100).ToString("0") : "n/d")}"));
        TipsText = string.Join(Environment.NewLine, result.Tips);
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
        SetSensor(profile.Kind);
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
        const string procedimento = "A calibração é igual para todos os sensores: pise o pedal até o fim e segure (100%), depois solte (0%).";
        KindHelp = CurrentKind switch
        {
            PedalKind.LoadCell => "Célula de carga: o valor é força, e em repouso não é zero. " + procedimento,
            PedalKind.Hall => "Sensor Hall (sem contato): o valor é a posição do pedal, como o potenciômetro. " + procedimento,
            _ => "Potenciômetro: o valor é a posição do pedal. " + procedimento,
        };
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
        _db?.Dispose();
        _speaker?.Dispose();
    }
}
