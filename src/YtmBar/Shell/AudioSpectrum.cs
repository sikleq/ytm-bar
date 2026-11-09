using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Спектр звука самого YTM Bar (WASAPI process loopback по процессу WebView2), без Discord и системных звуков.
/// Если захват недоступен, полоски переходят на случайную анимацию.
/// </summary>
/// <param name="targetProcessId">
/// Процесс браузера WebView2. Захват по YtmBar.exe с «деревом процессов» проверен 30.10.2026: тишина,
/// по процессу WebView2 звук есть.
/// </param>
[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class AudioSpectrum(Func<uint?> targetProcessId) : IDisposable
{
    private const int FftExponent = 11; // 2^11 = 2048 отсчётов, ~46 мс при 44,1 кГц
    private const int FftSize = 1 << FftExponent;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SignalTimeout = TimeSpan.FromMilliseconds(500);

    private readonly object _gate = new();
    private readonly float[] _ring = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly double[] _magnitudes = new double[FftSize / 2];
    private readonly double[] _window = Enumerable.Range(0, FftSize)
        .Select(i => 0.5 * (1 - Math.Cos(2 * Math.PI * i / (FftSize - 1)))).ToArray();
    private WasapiRecorder? _recorder;
    private bool _starting;
    private string? _lastFailure;
    private int _ringPos;
    private int _sampleRate = 44100;
    private int _channels = 2;
    private DateTime _nextTry = DateTime.MinValue;
    private long _lastSoundTicks;
    private double _referenceDb = -30;
    private readonly BandContrast _contrast = new();
    private bool _disposed;

    /// <summary>Звук идёт: не нулевые данные приходили за последние полсекунды.</summary>
    public bool HasSignal => DateTime.UtcNow.Ticks - Interlocked.Read(ref _lastSoundTicks) < SignalTimeout.Ticks;

    /// <summary>Заполнить уровни 0..1 для полос. false: звука нет или захват недоступен.</summary>
    public bool TryGetLevels(Span<double> levels)
    {
        EnsureCapture();
        if (!HasSignal || levels.Length == 0)
            return false;
        // Полоски рисуются 60 раз в секунду, а сдвиги шкал в BandContrast и NextReference рассчитаны на 30 замеров в секунду.
        // Чаще замерять незачем (окно FFT ~46 мс), а образец стиля в меню читает тот же звук: он получает тот же замер.
        var now = Stopwatch.GetTimestamp();
        if (_cached.Length == levels.Length && Stopwatch.GetElapsedTime(_cachedAt, now) < MeasureEvery)
        {
            _cached.CopyTo(levels);
            return true;
        }
        lock (_gate)
        {
            for (var i = 0; i < FftSize; i++)
            {
                _fft[i].X = (float)(_ring[(_ringPos + i) % FftSize] * _window[i]);
                _fft[i].Y = 0;
            }
        }
        FastFourierTransform.FFT(true, FftExponent, _fft);
        for (var i = 0; i < _magnitudes.Length; i++)
            _magnitudes[i] = Math.Sqrt(_fft[i].X * _fft[i].X + _fft[i].Y * _fft[i].Y);

        Span<double> bandsDb = stackalloc double[levels.Length];
        SpectrumMath.ToBandsDb(_magnitudes, _sampleRate, FftSize, bandsDb);
        var loudest = double.MinValue;
        foreach (var db in bandsDb)
            loudest = Math.Max(loudest, db);
        _referenceDb = SpectrumMath.NextReference(_referenceDb, loudest);
        _contrast.Apply(bandsDb, _referenceDb, levels);
        if (_cached.Length != levels.Length)
            _cached = new double[levels.Length];
        levels.CopyTo(_cached);
        _cachedAt = now;
        return true;
    }

    private static readonly TimeSpan MeasureEvery = TimeSpan.FromMilliseconds(30);
    private double[] _cached = [];
    private long _cachedAt;

    /// <summary>
    /// Форма звука для осциллографа: <see cref="ScopeWindow"/> отсчётов (~23 мс) от подъёма через ноль, сжатые в точки.
    /// Возвращает самый большой размах; false — звука нет.
    /// </summary>
    public bool TryGetWaveform(Span<double> points, out double peak)
    {
        peak = 0;
        EnsureCapture();
        if (!HasSignal || points.Length == 0)
            return false;
        lock (_gate)
        {
            for (var i = 0; i < FftSize; i++)
                _ordered[i] = _ring[(_ringPos + i) % FftSize];
        }
        peak = Waveform.Triggered(_ordered, ScopeWindow, points);
        return true;
    }

    private const int ScopeWindow = 1024;
    private readonly float[] _ordered = new float[FftSize];

    private void EnsureCapture()
    {
        if (_recorder is not null || _starting || _disposed || DateTime.UtcNow < _nextTry)
            return;
        if (targetProcessId() is not { } pid)
            return; // WebView2 ещё не запустился
        _starting = true;
        _nextTry = DateTime.UtcNow + RetryAfter;
        _ = StartAsync(pid);
    }

    private async Task StartAsync(uint pid)
    {
        try
        {
            // Дерево процессов: сам звук играет в служебном процессе audio под процессом браузера WebView2.
            var recorder = await new WasapiRecorderBuilder()
                .WithProcessLoopback(pid, ProcessLoopbackMode.IncludeTargetProcessTree)
                .BuildAsync();
            if (recorder.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat || recorder.WaveFormat.BitsPerSample != 32)
            {
                Log.Warn($"Захват звука: неожиданный формат {recorder.WaveFormat}, полоски без реакции на звук");
                recorder.Dispose();
                return;
            }
            _sampleRate = recorder.WaveFormat.SampleRate;
            _channels = recorder.WaveFormat.Channels;
            recorder.DataAvailable += OnData;
            recorder.RecordingStopped += (_, e) =>
            {
                if (e.Exception is not null)
                    Log.Warn($"Захват звука остановился: {e.Exception.Message}");
                if (ReferenceEquals(_recorder, recorder))
                    _recorder = null; // через 5 секунд подключимся снова
                recorder.Dispose();
            };
            // Поле заполняется раньше запуска: при мгновенной остановке оно иначе осталось бы с закрытым объектом, и повторов бы не было.
            _recorder = recorder;
            try
            {
                recorder.StartRecording();
            }
            catch
            {
                _recorder = null;
                recorder.Dispose();
                throw;
            }
            if (_disposed)
                recorder.StopRecording();
        }
        catch (Exception ex)
        {
            // Любая ошибка NAudio, не только известные: попытка повторится через 5 с, в журнал — один раз на причину.
            var reason = $"{ex.GetType().Name}: {ex.Message}";
            if (reason != _lastFailure)
                Log.Warn($"Захват звука недоступен, полоски без реакции на звук: {reason}");
            _lastFailure = reason;
        }
        finally
        {
            _starting = false;
        }
    }

    // Буфер WASAPI: 32-битные float, каналы чередуются. Складываем в моно и пишем по кругу.
    private void OnData(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        if ((flags & AudioClientBufferFlags.Silent) != 0)
            return;
        var samples = MemoryMarshal.Cast<byte, float>(buffer);
        var channels = _channels;
        var any = false;
        lock (_gate)
        {
            for (var i = 0; i + channels <= samples.Length; i += channels)
            {
                var sum = 0f;
                for (var c = 0; c < channels; c++)
                    sum += samples[i + c];
                var mono = sum / channels;
                any |= mono != 0;
                _ring[_ringPos] = mono;
                _ringPos = (_ringPos + 1) % FftSize;
            }
        }
        if (!any)
            return;
        if (Interlocked.Exchange(ref _lastSoundTicks, DateTime.UtcNow.Ticks) == 0)
            Log.Info("Захват звука для полосок работает");
    }

    public void Dispose()
    {
        _disposed = true;
        _recorder?.StopRecording();
    }
}
