using System.Diagnostics;

namespace BrakeTrainer.Core.Input;

public enum ReaderStatus
{
    Stopped,
    Connecting,
    Connected,
    Disconnected,
    Error,
}

/// <summary>Amostra bruta de todos os eixos, com carimbo de tempo monotônico.</summary>
public sealed record PedalSample(long TimestampTicks, int[] RawAxes);

/// <summary>
/// Lê o dispositivo em uma thread própria, separada da interface, e publica sempre a
/// última amostra. Tenta reconectar sozinho quando o dispositivo some.
/// </summary>
public sealed class PedalReader : IDisposable
{
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);

    private readonly IInputProvider _provider;
    private readonly string _deviceId;
    private readonly CancellationTokenSource _cts = new();
    private Thread? _thread;
    private PedalSample? _latest;
    private IReadOnlyList<AxisInfo> _axes = [];
    private volatile ReaderStatus _status = ReaderStatus.Stopped;
    private volatile string _statusMessage = "Parado.";

    public PedalReader(IInputProvider provider, string deviceId)
    {
        _provider = provider;
        _deviceId = deviceId;
    }

    public ReaderStatus Status => _status;

    public string StatusMessage => _statusMessage;

    /// <summary>Eixos do dispositivo aberto. Vazio enquanto não estiver conectado.</summary>
    public IReadOnlyList<AxisInfo> Axes => _axes;

    /// <summary>Última amostra recebida. Nulo antes da primeira leitura.</summary>
    public PedalSample? Latest => Volatile.Read(ref _latest);

    /// <summary>Disparado na thread do leitor a cada amostra (~1 kHz). Os assinantes devem ser rápidos.</summary>
    public event Action<PedalSample>? SampleCaptured;

    /// <summary>Último erro lançado por um assinante de <see cref="SampleCaptured"/>.</summary>
    public string? HandlerError { get; private set; }

    public void Start()
    {
        if (_thread is not null)
        {
            return;
        }

        _thread = new Thread(Run) { IsBackground = true, Name = "PedalReader", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop()
    {
        _cts.Cancel();
        _thread?.Join(TimeSpan.FromSeconds(2));
        _status = ReaderStatus.Stopped;
        _statusMessage = "Parado.";
    }

    private void Run()
    {
        var token = _cts.Token;
        while (!token.IsCancellationRequested)
        {
            IInputDevice? device = null;
            try
            {
                _status = ReaderStatus.Connecting;
                _statusMessage = $"Conectando ao dispositivo via {_provider.ApiName}...";
                device = _provider.Open(_deviceId);
                _axes = device.Axes;
                _status = ReaderStatus.Connected;
                _statusMessage = "Conectado.";

                while (!token.IsCancellationRequested)
                {
                    int[] raw = device.ReadAxes();
                    var sample = new PedalSample(Stopwatch.GetTimestamp(), raw);
                    Volatile.Write(ref _latest, sample);
                    try
                    {
                        SampleCaptured?.Invoke(sample);
                    }
                    catch (Exception ex)
                    {
                        // Um consumidor com erro não pode derrubar a captura.
                        HandlerError = ex.Message;
                    }
                    token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(1));
                }
            }
            catch (InputDeviceException ex)
            {
                _status = ReaderStatus.Disconnected;
                _statusMessage = $"Dispositivo desconectado ou indisponível: {ex.Message} Tentando reconectar...";
            }
            catch (Exception ex)
            {
                _status = ReaderStatus.Error;
                _statusMessage = $"Erro inesperado na leitura: {ex.Message} Tentando reconectar...";
            }
            finally
            {
                device?.Dispose();
                _axes = [];
                Volatile.Write(ref _latest, null);
            }

            token.WaitHandle.WaitOne(ReconnectDelay);
        }
    }

    public void Dispose()
    {
        Stop();
        _cts.Dispose();
    }
}
