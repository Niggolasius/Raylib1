using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Slices.Client;

/// <summary>
/// Synthesised, layered combat sound. Events are bundled per kind and flushed at most 30 times a second,
/// so 300 simultaneous hits become one heavier crash instead of noise.
/// </summary>
sealed class Audio
{
    public enum S { Hit, HitCrowd, Heavy, Death, DeathCrowd, Thud, Bow, Swing, Slam, UiOk, UiNo, Coin, CoinGold, Ready, Count }
    const int Rate = 44100, Voices = 5;
    readonly Sound[][] snd = new Sound[(int)S.Count][];
    readonly int[] next = new int[(int)S.Count];
    readonly float[] pend = new float[(int)S.Count];
    readonly Random rng = new();
    double lastFlush;
    public bool Ready, On = true;

    public void Init()
    {
        InitAudioDevice();
        Ready = IsAudioDeviceReady();
        if (!Ready) return;
        Make(S.Hit, b => { Tone(b, 0, 170, 60, .08f, .45f); Noise(b, 0, 2600, 1.2f, .035f, .3f, F.Band); });
        Make(S.HitCrowd, b => Noise(b, .01f, 900, .8f, .12f, .5f, F.Low));
        Make(S.Heavy, b => { Tone(b, 0, 120, 38, .16f, .6f); Noise(b, 0, 1500, 1, .06f, .35f, F.Band); });
        Make(S.Death, b => { Noise(b, 0, 500, 1.4f, .14f, .4f, F.Band); Tone(b, .01f, 240, 90, .1f, .25f, W.Tri); });
        Make(S.DeathCrowd, b => Noise(b, .02f, 300, .7f, .25f, .5f, F.Low));
        Make(S.Thud, b => { Tone(b, 0, 95, 50, .12f, .5f); Noise(b, 0, 700, 2, .05f, .3f, F.Band); });
        Make(S.Bow, b => Noise(b, 0, 3800, 3, .05f, .25f, F.High));
        Make(S.Swing, b => Noise(b, 0, 1200, .7f, .16f, .35f, F.Band));
        Make(S.Slam, b => { Tone(b, 0, 80, 28, .35f, .8f); Noise(b, 0, 400, .6f, .3f, .4f, F.Low); });
        Make(S.UiOk, b => Tone(b, 0, 1400, 900, .05f, .12f, W.Tri));
        Make(S.UiNo, b => { Tone(b, 0, 220, 180, .07f, .18f, W.Sq); Tone(b, .08f, 180, 150, .08f, .14f, W.Sq); });
        Make(S.Coin, b => { Tone(b, 0, 2100, 2050, .06f, .22f, W.Tri); Tone(b, .045f, 2800, 2750, .12f, .2f, W.Tri); });
        Make(S.CoinGold, b => { Tone(b, 0, 1300, 1290, .1f, .25f, W.Tri); Tone(b, .05f, 1950, 1940, .16f, .22f, W.Tri); Tone(b, .1f, 2600, 2590, .22f, .16f, W.Sine); });
        Make(S.Ready, b => { Tone(b, 0, 880, 880, .08f, .16f, W.Sine); Tone(b, .06f, 1320, 1320, .14f, .14f, W.Sine); });
    }

    public void Add(S s, float w) => pend[(int)s] += w;

    public void Ui(bool ok) { if (Ready && On) Play(ok ? S.UiOk : S.UiNo, 0.7f, 1); }

    static float Lg(float c) => MathF.Min(1, .32f + .2f * MathF.Log2(1 + c));

    public void Flush()
    {
        double now = GetTime();
        if (now - lastFlush < 0.033) return;
        lastFlush = now;
        if (Ready && On)
        {
            float p() => 0.9f + (float)rng.NextDouble() * 0.22f;
            float c;
            if ((c = pend[(int)S.Hit]) > 0) { Play(S.Hit, Lg(c), p()); if (c > 6) Play(S.HitCrowd, Lg(c) * .5f, p()); }
            if ((c = pend[(int)S.Heavy]) > 0) Play(S.Heavy, Lg(c), p());
            if ((c = pend[(int)S.Death]) > 0) { Play(S.Death, Lg(c), p()); if (c > 5) Play(S.DeathCrowd, Lg(c) * .5f, p()); }
            if ((c = pend[(int)S.Thud]) > 0) Play(S.Thud, Lg(c), p());
            if ((c = pend[(int)S.Bow]) > 0) Play(S.Bow, Lg(c) * .6f, p());
            if (pend[(int)S.Swing] > 0) Play(S.Swing, .8f, p());
            if ((c = pend[(int)S.Slam]) > 0) Play(S.Slam, Lg(c), p());
            if ((c = pend[(int)S.Coin]) > 0) Play(S.Coin, MathF.Min(1, .45f + .1f * c), 0.97f + MathF.Min(.3f, c * .03f));
            if ((c = pend[(int)S.CoinGold]) > 0) Play(S.CoinGold, .8f, 1);
            if (pend[(int)S.Ready] > 0) Play(S.Ready, .5f, 1);
        }
        Array.Clear(pend);
    }

    void Play(S s, float vol, float pitch)
    {
        var arr = snd[(int)s]; if (arr == null) return;
        var v = arr[next[(int)s]++ % arr.Length];
        SetSoundVolume(v, vol); SetSoundPitch(v, pitch); PlaySound(v);
    }

    // ---------- synthesis ----------
    enum W { Sine, Tri, Sq }
    enum F { Band, Low, High }

    void Make(S s, Action<float[]> build)
    {
        var buf = new float[Rate * 2 / 5];
        build(buf);
        int len = buf.Length; while (len > 1 && MathF.Abs(buf[len - 1]) < 1e-4f) len--;
        float peak = 0.0001f; for (int i = 0; i < len; i++) peak = MathF.Max(peak, MathF.Abs(buf[i]));
        float g = MathF.Min(1, 0.9f / peak);
        var wav = new byte[44 + len * 2];
        void W32(int o, int v) { wav[o] = (byte)v; wav[o + 1] = (byte)(v >> 8); wav[o + 2] = (byte)(v >> 16); wav[o + 3] = (byte)(v >> 24); }
        void W16(int o, int v) { wav[o] = (byte)v; wav[o + 1] = (byte)(v >> 8); }
        "RIFF"u8.CopyTo(wav.AsSpan(0)); W32(4, 36 + len * 2); "WAVEfmt "u8.CopyTo(wav.AsSpan(8)); W32(16, 16); W16(20, 1); W16(22, 1);
        W32(24, Rate); W32(28, Rate * 2); W16(32, 2); W16(34, 16); "data"u8.CopyTo(wav.AsSpan(36)); W32(40, len * 2);
        for (int i = 0; i < len; i++) W16(44 + i * 2, (short)Math.Clamp(buf[i] * g * 32767, -32768, 32767));
        var wave = LoadWaveFromMemory(".wav", wav);
        var baseSound = LoadSoundFromWave(wave);
        UnloadWave(wave);
        var arr = new Sound[Voices]; arr[0] = baseSound;
        for (int k = 1; k < Voices; k++) arr[k] = LoadSoundAlias(baseSound);
        snd[(int)s] = arr;
    }

    static float Env(float t, float dur) => t < 0.004f ? t / 0.004f : MathF.Exp(-(t - 0.004f) / (dur * 0.28f));

    static void Tone(float[] b, float start, float f0, float f1, float dur, float g, W w = W.Sine)
    {
        int s0 = (int)(start * Rate), n = (int)((dur + 0.02f) * Rate); double ph = 0;
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float t = i / (float)Rate, f = f0 * MathF.Pow(f1 / f0, MathF.Min(1, t / dur));
            ph += f / Rate; float x = (float)(ph % 1.0);
            float v = w == W.Sine ? MathF.Sin(x * MathF.Tau) : w == W.Tri ? 1 - 4 * MathF.Abs(x - 0.5f) : (x < 0.5f ? 0.6f : -0.6f);
            b[s0 + i] += v * g * Env(t, dur);
        }
    }

    void Noise(float[] b, float start, float freq, float q, float dur, float g, F type)
    {
        // RBJ biquad
        float w0 = MathF.Tau * freq / Rate, cs = MathF.Cos(w0), al = MathF.Sin(w0) / (2 * q);
        float b0, b1, b2, a0 = 1 + al, a1 = -2 * cs, a2 = 1 - al;
        if (type == F.Band) { b0 = al; b1 = 0; b2 = -al; }
        else if (type == F.Low) { b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; }
        else { b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = (1 + cs) / 2; }
        float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        int s0 = (int)(start * Rate), n = (int)((dur + 0.02f) * Rate);
        float norm = type == F.Band ? 2.5f : 1;
        for (int i = 0; i < n && s0 + i < b.Length; i++)
        {
            float x = (float)rng.NextDouble() * 2 - 1;
            float y = (b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2) / a0;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            b[s0 + i] += y * norm * g * Env(i / (float)Rate, dur);
        }
    }
}
