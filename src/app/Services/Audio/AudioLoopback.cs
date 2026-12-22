using NAudio.Wave;

namespace cn.felix.wowBot.Client.Services.Audio;

/// <summary>
/// WASAPI Loopback 采集：抓系统正在播放的声音（游戏输出到扬声器/耳机的混音流），
/// 统一转成 16 kHz 单声道 float，每来一块数据就抛给上层。
/// </summary>
public sealed class AudioLoopback : IDisposable
{
    public const int SampleRate = 16000;

    private WasapiLoopbackCapture? _capture;
    private long _total;
    private volatile bool _running;

    /// <summary>每来一块音频：16 kHz 单声道样本 + 该块起始的绝对样本序号。</summary>
    public event Action<float[], long>? Block;

    public bool IsRunning => _running;

    public string DeviceInfo { get; private set; } = string.Empty;

    public bool Start(out string? error)
    {
        error = null;

        try
        {
            _capture = new WasapiLoopbackCapture();
            var deviceName = "默认播放设备";
            try
            {
                deviceName = _capture.WaveFormat.Encoding.ToString() + " / " + GetDeviceName();
            }
            catch
            {
                // 设备名拿不到不影响采集
            }

            DeviceInfo = $"{_capture.WaveFormat.SampleRate} Hz / {_capture.WaveFormat.Channels} ch（{deviceName}）";
            _capture.DataAvailable += OnDataAvailable;
            _capture.StartRecording();
            _running = true;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Dispose();
            return false;
        }
    }

    /// <summary>当前默认播放设备的名字，出问题时便于确认到底在监听哪块声卡。</summary>
    private static string GetDeviceName()
    {
        using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        var device = enumerator.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
        return device?.FriendlyName ?? "默认播放设备";
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!_running || _capture is null || e.BytesRecorded <= 0)
        {
            return;
        }

        try
        {
            var blocks = Convert(e.Buffer, e.BytesRecorded, _capture.WaveFormat);
            if (blocks.Length == 0)
            {
                return;
            }

            var start = _total;
            _total += blocks.Length;
            Block?.Invoke(blocks, start);
        }
        catch
        {
            // 采集回调里不允许异常外泄
        }
    }

    /// <summary>任意声道/采样率 → 16 kHz 单声道（按 3 倍左右的比值做均值降采样）。</summary>
    private static float[] Convert(byte[] buffer, int bytes, WaveFormat format)
    {
        var bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample <= 0 || format.Channels <= 0)
        {
            return [];
        }

        var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat && format.BitsPerSample == 32;
        var isPcm16 = format.Encoding == WaveFormatEncoding.Pcm && format.BitsPerSample == 16;

        if (!isFloat && !isPcm16)
        {
            return [];
        }

        var frames = bytes / (bytesPerSample * format.Channels);
        if (frames <= 0)
        {
            return [];
        }

        var step = (double)format.SampleRate / SampleRate;
        var outCount = (int)(frames / step);

        if (outCount <= 0)
        {
            return [];
        }

        var result = new float[outCount];
        var window = Math.Max(1, (int)Math.Round(step));

        for (var i = 0; i < outCount; i++)
        {
            var source = (int)(i * step);
            var sum = 0.0;
            var count = 0;

            for (var k = 0; k < window; k++)
            {
                var frame = Math.Min(frames - 1, source + k);

                for (var c = 0; c < format.Channels; c++)
                {
                    var offset = (frame * format.Channels + c) * bytesPerSample;
                    if (offset + bytesPerSample > bytes)
                    {
                        break;
                    }

                    sum += isFloat
                        ? BitConverter.ToSingle(buffer, offset)
                        : BitConverter.ToInt16(buffer, offset) / 32768.0;
                    count++;
                }
            }

            result[i] = count == 0 ? 0 : (float)(sum / count);
        }

        return result;
    }

    public void Dispose()
    {
        _running = false;

        try
        {
            if (_capture is not null)
            {
                _capture.DataAvailable -= OnDataAvailable;
                _capture.StopRecording();
            }
        }
        catch
        {
            // ignore
        }

        try
        {
            _capture?.Dispose();
        }
        catch
        {
            // ignore
        }

        _capture = null;
    }
}