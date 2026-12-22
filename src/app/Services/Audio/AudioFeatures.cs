namespace cn.felix.wowBot.Client.Services.Audio;

/// <summary>
/// 音频特征：512 点 FFT → 24 个对数频段 → dB → 帧内去均值（抵掉音量差异）。
/// 每 16 ms 一帧，24 帧构成约 0.4 秒的"声音指纹"。
/// </summary>
public static class AudioFeatures
{
    public const int SampleRate = AudioLoopback.SampleRate;
    public const int FftSize = 512;
    public const int Hop = 256;          // 16 ms
    public const int BandCount = 24;
    public const int FrameCount = 48;    // 48 × 16 ms ≈ 0.77 秒，覆盖"起音 + 衰减"完整包络
    public const int FeatureLength = BandCount * FrameCount;

    private static readonly float[] Hann = BuildHann();
    private static readonly (int Start, int End)[] Bands = BuildBands();
    private static readonly int[] Reversal = BuildReversal();
    private static readonly float[] CosTable = BuildCos();
    private static readonly float[] SinTable = BuildSin();

    private static float[] BuildHann()
    {
        var w = new float[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            w[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftSize - 1)));
        }

        return w;
    }

    private static (int Start, int End)[] BuildBands()
    {
        const double low = 200;
        const double high = 6000;
        var binHz = (double)SampleRate / FftSize;
        var result = new (int, int)[BandCount];

        for (var b = 0; b < BandCount; b++)
        {
            var f0 = low * Math.Pow(high / low, (double)b / BandCount);
            var f1 = low * Math.Pow(high / low, (double)(b + 1) / BandCount);
            var s = Math.Max(1, (int)Math.Floor(f0 / binHz));
            var e = Math.Max(s + 1, (int)Math.Ceiling(f1 / binHz));
            result[b] = (s, Math.Min(e, FftSize / 2 - 1));
        }

        return result;
    }

    private static int[] BuildReversal()
    {
        var bits = (int)Math.Log2(FftSize);
        var table = new int[FftSize];

        for (var i = 0; i < FftSize; i++)
        {
            var v = 0;
            for (var b = 0; b < bits; b++)
            {
                if ((i & (1 << b)) != 0)
                {
                    v |= 1 << (bits - 1 - b);
                }
            }

            table[i] = v;
        }

        return table;
    }

    private static float[] BuildCos()
    {
        var t = new float[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            t[i] = (float)Math.Cos(2 * Math.PI * i / FftSize);
        }

        return t;
    }

    private static float[] BuildSin()
    {
        var t = new float[FftSize];
        for (var i = 0; i < FftSize; i++)
        {
            t[i] = (float)Math.Sin(2 * Math.PI * i / FftSize);
        }

        return t;
    }

    /// <summary>
    /// 计算一帧的频段特征（各频段平均幅度转 dB，保留绝对音量），写入 dest[0..BandCount)。
    /// samples 需要从 offset 起至少 FftSize 个样本。返回这帧的峰值 dB。
    /// 音量包络必须保留——咬钩声最显著的特征就是"突然很响、然后快速衰减"。
    /// </summary>
    public static double BandsOf(float[] samples, int offset, float[] dest)
    {
        Span<float> re = stackalloc float[FftSize];
        Span<float> im = stackalloc float[FftSize];

        for (var i = 0; i < FftSize; i++)
        {
            re[i] = samples[offset + i] * Hann[i];
        }

        im.Clear();
        Fft(re, im);

        var linearSum = 0.0;

        for (var b = 0; b < BandCount; b++)
        {
            var (start, end) = Bands[b];
            var acc = 0.0;

            for (var k = start; k < end; k++)
            {
                acc += MathF.Sqrt(re[k] * re[k] + im[k] * im[k]);
            }

            acc /= end - start;
            linearSum += acc;
            dest[b] = (float)(20 * Math.Log10(acc + 1e-7));
        }

        // 整帧响度（不是"最大频段"，那个会被噪声顶平）：用它判断"这帧到底有多响"
        return 20 * Math.Log10(linearSum / BandCount + 1e-9);
    }

    private static void Fft(Span<float> re, Span<float> im)
    {
        const int n = FftSize;

        for (var i = 0; i < n; i++)
        {
            var j = Reversal[i];
            if (j <= i)
            {
                continue;
            }

            (re[i], re[j]) = (re[j], re[i]);
            (im[i], im[j]) = (im[j], im[i]);
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var half = len >> 1;
            var step = n / len;

            for (var i = 0; i < n; i += len)
            {
                for (var k = 0; k < half; k++)
                {
                    var cos = CosTable[k * step];
                    var sin = -SinTable[k * step];
                    var a = i + k;
                    var b = a + half;

                    var tr = re[b] * cos - im[b] * sin;
                    var ti = re[b] * sin + im[b] * cos;

                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                }
            }
        }
    }

    /// <summary>
    /// 把指定窗口（frames 帧）归一化：整窗去均值 + 单位长度。
    /// 去均值抵掉整体音量差异，保留"哪一帧多响"的时间包络——这正是咬钩声的特征。
    /// </summary>
    public static void NormalizeWindow(float[] grid, int startFrame, float[] dest)
    {
        var count = FrameCount * BandCount;
        var baseIndex = startFrame * BandCount;

        double mean = 0;
        for (var i = 0; i < count; i++)
        {
            mean += grid[baseIndex + i];
        }

        mean /= count;

        double norm = 0;
        for (var i = 0; i < count; i++)
        {
            var v = grid[baseIndex + i] - mean;
            dest[i] = (float)v;
            norm += v * v;
        }

        norm = Math.Sqrt(norm);
        if (norm < 1e-3)
        {
            Array.Clear(dest);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            dest[i] = (float)(dest[i] / norm);
        }
    }

    /// <summary>滑窗相似度：把 grid 从 startFrame 起的 FrameCount 帧归一化后与指纹做内积。</summary>
    public static double Similarity(float[] grid, int startFrame, float[] fingerprint)
    {
        var count = FeatureLength;
        var baseIndex = startFrame * BandCount;

        double mean = 0;
        for (var i = 0; i < count; i++)
        {
            mean += grid[baseIndex + i];
        }

        mean /= count;

        double dot = 0;
        double norm = 0;

        for (var i = 0; i < count; i++)
        {
            var v = grid[baseIndex + i] - mean;
            dot += v * fingerprint[i];
            norm += v * v;
        }

        norm = Math.Sqrt(norm);
        if (norm < 1e-3)
        {
            return 0;
        }

        return dot / norm;
    }

    /// <summary>
    /// 从一段音频里切出最响的 24 帧作为指纹（自动对齐到咬钩声最集中的位置）。
    /// </summary>
    public static float[]? BuildFingerprint(float[] samples)
    {
        if (samples.Length < FftSize + Hop * FrameCount)
        {
            return null;
        }

        var frameTotal = (samples.Length - FftSize) / Hop + 1;
        var grid = new float[frameTotal * BandCount];
        var peaks = new double[frameTotal];
        var scratch = new float[BandCount];

        for (var f = 0; f < frameTotal; f++)
        {
            peaks[f] = BandsOf(samples, f * Hop, scratch);
            Array.Copy(scratch, 0, grid, f * BandCount, BandCount);
        }

        // dB 越大越响，所以直接求和找"最响的那 24 帧"
        var bestStart = 0;
        var bestScore = double.MinValue;

        for (var s = 0; s <= frameTotal - FrameCount; s++)
        {
            var sum = 0.0;
            for (var f = 0; f < FrameCount; f++)
            {
                sum += peaks[s + f];
            }

            if (sum > bestScore)
            {
                bestScore = sum;
                bestStart = s;
            }
        }

        var result = new float[FeatureLength];
        NormalizeWindow(grid, bestStart, result);

        // 太平的一段（几乎没起伏）不能当指纹
        double energy = 0;
        foreach (var v in result)
        {
            energy += Math.Abs(v);
        }

        return energy < 1e-3 ? null : result;
    }
}