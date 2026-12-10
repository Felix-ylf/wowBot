using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.Logging;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using WowBot.Services;

namespace WowBot.Services.Audio;

/// <summary>
/// 用声音判断浮标下沉（咬钩）：先把一段真实咬钩声存成"指纹"，
/// 之后在实时音频流里不断做滑窗比对，相似度连续两帧超阈值就判定咬钩。
/// 完全不看画面。
/// </summary>
public sealed class AudioBiteDetector : IAudioBiteDetector
{
    private readonly ILogger<AudioBiteDetector> _logger;
    private const int HistorySamples = 4 * AudioFeatures.SampleRate; // 4 秒滚动缓存
    private const int MaxFrames = 240;                               // 约 3.8 秒特征帧

    private readonly object _gate = new();
    private readonly ManualResetEventSlim _biteSignal = new(false);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Stopwatch _armClock = Stopwatch.StartNew();
    private double _peakSimilarity;
    private long _peakAtMs;
    private double _baseline = 0.3;

    /// <summary>要求相似度比"平时基线"高出多少才算咬钩，用来排除长期 0.5~0.6 的环境音。</summary>
    public double MinRise { get; set; } = 0.12;
    private long _lastNearMissMs = -5000;

    private AudioLoopback? _loop;
    private readonly float[] _samples = new float[HistorySamples];
    private long _written;
    private long _consumed;

    private readonly float[] _features = new float[MaxFrames * AudioFeatures.BandCount];
    private readonly float[] _frameBuffer = new float[AudioFeatures.FftSize];
    private readonly float[] _frameScratch = new float[AudioFeatures.BandCount];
    private int _frames;

    private float[]? _fingerprint;
    private int _streak;
    private double _levelDb = -100;
    private double _similarity;
    private double _frameDb = -100;
    private double _floorDb = -80;

    public AudioBiteDetector(ILogger<AudioBiteDetector> logger)
    {
        _logger = logger;
        SamplePath = Path.Combine(AppPaths.Root, "autoFishing-bite-sample.wav");
    }

    public string SamplePath { get; }

    public bool IsRunning => _loop is { IsRunning: true };

    public bool HasFingerprint => _fingerprint is not null;

    /// <summary>当前音量（dBFS，平滑后），界面电平条用。</summary>
    public double LevelDb => _levelDb;

    /// <summary>当前与样本的最高相似度，界面显示用。</summary>
    public double Similarity => _similarity;

    /// <summary>当前帧响度（dB），界面显示用。</summary>
    public double FrameDb => _frameDb;

    /// <summary>自适应底噪（dB），界面显示用。</summary>
    public double FloorDb => _floorDb;

    /// <summary>本竿（自 Arm 起）出现过的最高相似度。</summary>
    public double PeakSimilarity => _peakSimilarity;

    /// <summary>本竿最高相似度出现在第几毫秒。</summary>
    public long PeakAtMs => _peakAtMs;

    /// <summary>判定咬钩的相似度阈值。</summary>
    public double MatchThreshold { get; set; } = 0.72;

    public bool EnsureStarted(out string? error)
    {
        if (IsRunning)
        {
            error = null;
            return true;
        }

        _loop = new AudioLoopback();
        _loop.Block += OnBlock;

        if (_loop.Start(out error))
        {
            _logger.LogInformation("音频采集已启动（{DeviceInfo} → 16 kHz 单声道）", _loop.DeviceInfo);
            return true;
        }

        _loop.Block -= OnBlock;
        _loop.Dispose();
        _loop = null;
        _logger.LogDebug("音频设备启动失败：{Reason}", error);
        return false;
    }

    public void Stop()
    {
        if (_loop is null)
        {
            return;
        }

        _loop.Block -= OnBlock;
        _loop.Dispose();
        _loop = null;
        _levelDb = -100;
        _similarity = 0;
    }

    /// <summary>取最近 N 秒的音频样本（用于存样本）。</summary>
    public float[] Snapshot(double seconds)
    {
        var count = Math.Min(HistorySamples, (int)(seconds * AudioFeatures.SampleRate));

        lock (_gate)
        {
            if (_written < count)
            {
                count = (int)Math.Max(0, _written);
            }

            var result = new float[count];
            var start = _written - count;

            for (var i = 0; i < count; i++)
            {
                result[i] = _samples[(start + i) % HistorySamples];
            }

            return result;
        }
    }

    /// <summary>把最近几秒的音频存成咬钩样本，并用它自动生成指纹。</summary>
    public bool SaveRecentAsSample(double seconds, out string message)
    {
        var samples = Snapshot(seconds);

        if (samples.Length < AudioFeatures.FftSize + AudioFeatures.Hop * AudioFeatures.FrameCount)
        {
            message = "录音太短，先让音频跑一会儿再按";
            return false;
        }

        var fingerprint = AudioFeatures.BuildFingerprint(samples);
        if (fingerprint is null)
        {
            message = "这段音频里没有明显的声音，没法建指纹";
            return false;
        }

        // 自检：如果整段录音的最大帧响度都低于 -55 dBFS，说明当时根本没收到游戏声音，
        // 这时候存下来只会得到一个"永远匹配不上"的指纹，不如直接拒绝掉
        var peakDb = PeakFrameDb(samples);
        if (peakDb < -55)
        {
            message = $"这段录音几乎是静音（峰值 {peakDb:F0} dBFS），没采到游戏声音。" +
                      "确认游戏声音走的是默认播放设备，并关掉游戏里的“独占模式/环绕声”后重录";
            return false;
        }

        try
        {
            WriteWav(SamplePath, samples);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "保存声音样本失败：{SamplePath}", SamplePath);
            message = "保存样本失败：" + ex.Message;
            return false;
        }

        lock (_gate)
        {
            _fingerprint = fingerprint;
            _streak = 0;
        }

        message = $"已保存咬钩样本：{SamplePath}（{samples.Length / (double)AudioFeatures.SampleRate:F1} 秒，峰值 {peakDb:F0} dBFS）";
        return true;
    }

    /// <summary>整段音频里最响那一帧的响度（dBFS），用来判断到底有没有录到声音。</summary>
    private static double PeakFrameDb(float[] samples)
    {
        var max = -120.0;

        for (var start = 0; start + AudioFeatures.FftSize <= samples.Length; start += AudioFeatures.Hop)
        {
            double sum = 0;
            for (var i = 0; i < AudioFeatures.FftSize; i++)
            {
                var s = samples[start + i];
                sum += s * s;
            }

            var db = 20 * Math.Log10(Math.Sqrt(sum / AudioFeatures.FftSize) + 1e-9);
            if (db > max)
            {
                max = db;
            }
        }

        return max;
    }

    /// <summary>启动时自动加载上次录好的样本。</summary>
    public bool LoadSample()
    {
        if (!File.Exists(SamplePath))
        {
            return false;
        }

        try
        {
            var samples = ReadWav(SamplePath);
            var fingerprint = AudioFeatures.BuildFingerprint(samples);
            if (fingerprint is null)
            {
                return false;
            }

            lock (_gate)
            {
                _fingerprint = fingerprint;
            }

            _logger.LogInformation("已加载咬钩样本：{SampleFile}", Path.GetFileName(SamplePath));
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "加载咬钩样本失败：{SamplePath}", SamplePath);
            return false;
        }
    }

    public bool InitializeSample(out string message)
    {
        const string resourceName = "WowBot.Configuration.autoFishing-bite-sample.wav";
        try
        {
            using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (resource is null)
            {
                message = "找不到内置初始化样本";
                _logger.LogError("内置咬钩样本资源不存在：{ResourceName}", resourceName);
                return false;
            }

            using (var destination = File.Create(SamplePath))
                resource.CopyTo(destination);

            if (!LoadSample())
            {
                message = "内置样本无法加载";
                _logger.LogError("内置咬钩样本加载失败：{SamplePath}", SamplePath);
                return false;
            }

            message = $"已初始化咬钩样本：{SamplePath}";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            message = "初始化样本失败：" + ex.Message;
            _logger.LogError(ex, "初始化咬钩样本失败：{SamplePath}", SamplePath);
            return false;
        }
    }

    /// <summary>
    /// 每次抛竿后调用：清掉上一竿的咬钩信号，并把"本竿最高相似度"归零。
    /// 从新收到的音频开始匹配，避免上一竿的水花或拾取声触发本竿收杆。
    /// </summary>
    public void Arm()
    {
        lock (_gate)
        {
            _biteSignal.Reset();
            _streak = 0;
            _peakSimilarity = 0;
            _peakAtMs = 0;
            _frames = 0;
            _consumed = _written;
        }

        _armClock.Restart();
    }

    /// <summary>阻塞等待一次咬钩判定，或在超时、取消时退出。</summary>
    public bool WaitBite(int timeoutMs, CancellationToken token)
    {
        var stopwatch = Stopwatch.StartNew();
        var lastBeat = 0L;

        while (stopwatch.ElapsedMilliseconds < timeoutMs)
        {
            if (token.IsCancellationRequested)
            {
                return false;
            }

            if (_biteSignal.Wait(40))
            {
                return true;
            }

            // 每 5 秒打一行心跳：能立刻看出"没声音 / 有声音但不像 / 采集没跑"这三种情况
            if (stopwatch.ElapsedMilliseconds - lastBeat >= 5000)
            {
                lastBeat = stopwatch.ElapsedMilliseconds;
                var state = IsRunning ? "采集中" : "未采集";
                var hint = _levelDb < -100 ? "（没收到音频数据：检查游戏输出设备是否为默认播放设备）" : string.Empty;
                _logger.LogDebug("监听中（{AudioState}）：电平 {LevelDb:F0} dBFS，整帧 {FrameDb:F0} dB，底噪 {FloorDb:F0} dB，相似度 {Similarity:F2}，本竿最高 {PeakSimilarity:F2} / 阈值 {Threshold:F2}{Hint}",
                    state, _levelDb, _frameDb, _floorDb, _similarity, _peakSimilarity, MatchThreshold, hint);
            }
        }

        return false;
    }

    private void OnBlock(float[] block, long startIndex)
    {
        var frameReady = false;

        lock (_gate)
        {
            foreach (var sample in block)
            {
                _samples[_written % HistorySamples] = sample;
                _written++;
            }

            double sum = 0;
            foreach (var sample in block)
            {
                sum += sample * sample;
            }

            var db = 20 * Math.Log10(Math.Sqrt(sum / Math.Max(1, block.Length)) + 1e-9);
            _levelDb = _levelDb * 0.75 + db * 0.25;

            while (_written - _consumed >= AudioFeatures.FftSize)
            {
                CopyRing(_samples, _consumed, _frameBuffer);
                _frameDb = AudioFeatures.BandsOf(_frameBuffer, 0, _frameScratch);

                // 自适应底噪：掉下去立刻跟随，抬升慢慢来
                if (_frameDb < _floorDb)
                {
                    _floorDb = _frameDb;
                }
                else
                {
                    _floorDb = _floorDb * 0.995 + _frameDb * 0.005;
                }

                if (_frames == MaxFrames)
                {
                    Array.Copy(_features, AudioFeatures.BandCount, _features, 0,
                        (MaxFrames - 1) * AudioFeatures.BandCount);
                    _frames--;
                }

                Array.Copy(_frameScratch, 0, _features, _frames * AudioFeatures.BandCount,
                    AudioFeatures.BandCount);
                _frames++;

                _consumed += AudioFeatures.Hop;
                frameReady = true;
            }

            if (frameReady && _fingerprint is not null)
            {
                Evaluate();
            }
        }
    }

    private void Evaluate()
    {
        if (_frames < AudioFeatures.FrameCount || _fingerprint is null)
        {
            return;
        }

        var best = 0.0;

        // 声音可能落在窗口内任意位置，±4 帧（±64 ms）滑一下对齐
        for (var shift = -4; shift <= 4; shift++)
        {
            var start = _frames - AudioFeatures.FrameCount + shift;
            if (start < 0 || start + AudioFeatures.FrameCount > _frames)
            {
                continue;
            }

            var score = AudioFeatures.Similarity(_features, start, _fingerprint);
            if (score > best)
            {
                best = score;
            }
        }

        _similarity = best;

        if (best > _peakSimilarity)
        {
            _peakSimilarity = best;
            _peakAtMs = _armClock.ElapsedMilliseconds;
        }

        // 环境音（水声、音乐）会长期停在 0.5~0.6，真正咬钩是一次陡升的尖峰。
        // 用一个很慢的基线记住"平时的水平"，要求当前值明显高于基线才算咬钩。
        var rise = best - _baseline;
        _baseline += (best - _baseline) * 0.002;

        // 静音时特征几乎平直，相似度会自然掉到 0.1 以下；这里再加一道能量门槛防误判：
        // 当前帧要比自适应底噪高出 8 dB 才算"有响声"
        var loudEnough = _frameDb > _floorDb + 8;
        var sharpEnough = rise >= MinRise;

        if (best >= MatchThreshold && loudEnough && sharpEnough)
        {
            _streak++;

            if (_streak >= 2)
            {
                _streak = 0;
                _biteSignal.Set();
            }
        }
        else
        {
            _streak = 0;

            // 诊断：分数够高但被别的门限卡住时，说明差在哪一项，值得记一笔
            if (_clock.ElapsedMilliseconds - _lastNearMissMs > 800)
            {
                if (best >= MatchThreshold && !loudEnough)
                {
                    _lastNearMissMs = _clock.ElapsedMilliseconds;
                    _logger.LogDebug("相似度 {Similarity:F2} 达标但声音太小（{FrameDb:F0} dB，底噪 {FloorDb:F0} dB），已忽略",
                        best, _frameDb, _floorDb);
                }
                else if (best >= MatchThreshold && !sharpEnough)
                {
                    _lastNearMissMs = _clock.ElapsedMilliseconds;
                    _logger.LogDebug("相似度 {Similarity:F2} 达标但不够突然（高出基线 {Rise:F2} < {MinRise:F2}），疑似环境音，已忽略",
                        best, rise, MinRise);
                }
                else if (best >= 0.45)
                {
                    _lastNearMissMs = _clock.ElapsedMilliseconds;
                    _logger.LogDebug("接近命中：相似度 {Similarity:F2}（阈值 {Threshold:F2}，基线 {Baseline:F2}），电平 {FrameDb:F0} dB",
                        best, MatchThreshold, _baseline, _frameDb);
                }
            }
        }
    }

    private static void CopyRing(float[] ring, long absoluteStart, float[] dest)
    {
        var ringIndex = (int)(absoluteStart % HistorySamples);

        for (var i = 0; i < dest.Length; i++)
        {
            dest[i] = ring[(ringIndex + i) % HistorySamples];
        }
    }

    private static void WriteWav(string path, float[] samples)
    {
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);

        var rate = AudioFeatures.SampleRate;
        var dataBytes = samples.Length * 2;

        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(dataBytes);

        foreach (var sample in samples)
        {
            writer.Write((short)Math.Clamp(sample * 32767, -32768, 32767));
        }
    }

    private static float[] ReadWav(string path)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider provider = reader;

        if (provider.WaveFormat.Channels == 2)
        {
            provider = new StereoToMonoSampleProvider(provider) { LeftVolume = 0.5f, RightVolume = 0.5f };
        }

        if (provider.WaveFormat.SampleRate != AudioFeatures.SampleRate)
        {
            provider = new WdlResamplingSampleProvider(provider, AudioFeatures.SampleRate);
        }

        var buffer = new List<float>();
        var chunk = new float[4096];
        int read;

        while ((read = provider.Read(chunk, 0, chunk.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                buffer.Add(chunk[i]);
            }
        }

        return buffer.ToArray();
    }

    public void Dispose()
    {
        Stop();
        _biteSignal.Dispose();
    }
}
