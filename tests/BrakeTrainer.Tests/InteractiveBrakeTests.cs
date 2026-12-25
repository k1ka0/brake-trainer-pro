using BrakeTrainer.Core.Telemetry;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class InteractiveBrakeTests
{
    [Fact]
    public void Sem_pedal_o_carro_mantem_a_velocidade()
    {
        var car = new CarModel(20, 10, 1000);
        for (int i = 0; i <= 100; i++) car.Advance(i * 0.01, 0);
        Assert.Equal(20, car.Speed, 6);
        Assert.Equal(20, car.Position, 1); // 1 s a 20 m/s
    }

    [Fact]
    public void Pedal_cheio_desacelera_na_maxima_do_piloto()
    {
        var car = new CarModel(20, 10, 1000);
        for (int i = 0; i <= 100; i++) car.Advance(i * 0.01, 100);
        Assert.Equal(10, car.Speed, 1); // 20 m/s - 10 m/s² × 1 s
    }

    [Fact]
    public void Meio_pedal_desacelera_metade()
    {
        var car = new CarModel(20, 10, 1000);
        for (int i = 0; i <= 100; i++) car.Advance(i * 0.01, 50);
        Assert.Equal(15, car.Speed, 1);
    }

    [Fact]
    public void Carro_parado_nao_encerra_a_tentativa()
    {
        var car = new CarModel(10, 10, 1000);
        for (int i = 0; i <= 500; i++) car.Advance(i * 0.01, 100);
        Assert.False(car.Finished);
        Assert.Equal(0, car.Speed, 6);
        Assert.NotNull(car.StoppedAtT);
    }

    [Fact]
    public void Carro_encerra_ao_chegar_ao_fim_da_janela()
    {
        var car = new CarModel(20, 10, 50);
        for (int i = 0; i <= 500; i++) car.Advance(i * 0.01, 0);
        Assert.True(car.Finished);
        Assert.Equal(50, car.Position, 6);
    }

    /// <summary>Reta de 1000 m a 20 Hz: 100 km/h, com freio entre 400 e 450 m que leva a 50 km/h.</summary>
    private static TrackReplay Straight()
    {
        var list = new List<ReplaySample>();
        double v = 100;
        double dt = 0.05;
        double t = 0;
        for (double d = 0; d <= 1000; )
        {
            bool zone = d >= 400 && d <= 450;
            double brake = zone ? 80 : 0;
            if (zone) v = Math.Max(50, v - 2.5);
            else v = 100;
            list.Add(new ReplaySample(t, d, d, 0, v, brake));
            double step = v / 3.6 * dt;
            d += step;
            t += dt;
        }

        return new TrackReplay(1000, list);
    }

    [Fact]
    public void Montagem_comeca_150_m_antes_da_zona_e_termina_60_m_depois()
    {
        var setup = InteractiveBrake.Build(Straight(), 400, 450)!;
        Assert.Equal(250, setup.StartM, 6);
        Assert.Equal(260, setup.LengthM, 1);
        Assert.Equal(150, setup.ZoneStartRelM, 6);
        Assert.Equal(200, setup.ZoneEndRelM, 6);
        Assert.InRange(setup.EntrySpeedMs, 27.5, 28.0); // 100 km/h
    }

    [Fact]
    public void Desaceleracao_maxima_vem_do_piloto_e_fica_dentro_dos_limites()
    {
        var setup = InteractiveBrake.Build(Straight(), 400, 450)!;
        Assert.InRange(setup.MaxDecelMs2, 3, 15);
    }

    [Fact]
    public void Referencia_na_posicao_da_zona_tem_freio()
    {
        var setup = InteractiveBrake.Build(Straight(), 400, 450)!;
        Assert.Equal(80, InteractiveBrake.RefAt(setup, 175).Pct, 6);
        Assert.Equal(0, InteractiveBrake.RefAt(setup, 50).Pct, 6);
    }

    [Fact]
    public void Curva_por_tempo_segue_a_posicao_do_carro()
    {
        var setup = InteractiveBrake.Build(Straight(), 400, 450)!;
        // Pedal zero: o carro anda a 27,8 m/s e a referência fica onde ele passa.
        var samples = Enumerable.Range(0, 1000).Select(i => (i * 0.01, 0.0)).ToList();
        var positions = InteractiveBrake.Simulate(setup, samples);
        var curve = InteractiveBrake.TimeCurve("teste", setup, samples, positions)!;
        Assert.NotNull(curve);
        // Aos 2 s o carro está a ~56 m (rel), antes da zona: referência 0%.
        Assert.Equal(0, curve.ValueAt(2.0), 6);
    }

    [Fact]
    public void Curva_por_distancia_tem_a_zona_em_destaque()
    {
        var setup = InteractiveBrake.Build(Straight(), 400, 450)!;
        var curve = InteractiveBrake.ToDistanceCurve("teste", setup);
        Assert.Equal(80, curve.ValueAt(175), 6);
        Assert.Equal(260, curve.Duration, 6);
    }

    [Fact]
    public void Linha_do_tempo_nominal_comeca_em_zero_e_marca_o_freio()
    {
        var track = Straight();
        var setup = InteractiveBrake.Build(track, 400, 450)!;
        var timeline = InteractiveBrake.NominalTimeline(setup, track);
        Assert.InRange(timeline[0].T, 0, 0.1); // grade de 20 Hz do traçado
        for (int i = 1; i < timeline.Count; i++) Assert.True(timeline[i].T >= timeline[i - 1].T);
        var (start, end) = InteractiveBrake.BrakeWindow(timeline);
        Assert.NotNull(start);
        Assert.NotNull(end);
        Assert.InRange(start!.Value, 4, 8);   // 150 m de janela a ~28 m/s até o início da zona
        Assert.True(end!.Value > start.Value);
    }

    [Fact]
    public void Carro_parado_registra_o_instante_de_parada()
    {
        var car = new CarModel(10, 10, 1000);
        car.Advance(0, 0);
        car.Advance(1, 100);   // 10 m/s, 10 m/s² → para em 1 s
        car.Advance(2, 100);
        Assert.NotNull(car.StoppedAtT);
        Assert.Null(car.ReachedEndT);
        Assert.InRange(car.StoppedAtT!.Value, 0.9, 1.1);
    }

    [Fact]
    public void Quadros_com_pedal_zero_deixam_seu_carro_junto_do_piloto_no_trecho_reto()
    {
        var track = Straight();
        var setup = InteractiveBrake.Build(track, 400, 450)!;
        var samples = Enumerable.Range(0, 300).Select(i => (i * 0.01, 0.0)).ToList();
        var frames = InteractiveBrake.Frames(setup, track, samples);
        Assert.Equal(samples.Count, frames.Count);
        var f = frames.First(x => x.T >= 1.0);
        Assert.InRange(Math.Abs(f.UserM - f.PilotM), 0, 2.0);
        Assert.Equal(0, f.UserPct, 6);
    }

    [Fact]
    public void Quadros_sem_amostras_suficientes_ficam_vazios()
    {
        var track = Straight();
        var setup = InteractiveBrake.Build(track, 400, 450)!;
        Assert.Empty(InteractiveBrake.Frames(setup, track, new List<(double T, double Pct)> { (0, 0) }));
    }
}
