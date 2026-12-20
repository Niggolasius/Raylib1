using Raylib_cs;
using static Raylib_cs.Raylib;

namespace Arpg.Client;

/// <summary>
/// Synthesised, layered combat sound. Events are bundled per kind and flushed at most 30 times a second,
/// so 300 simultaneous hits become one heavier crash instead of noise.
/// </summary>
sealed class Audio
{
    public enum S { Zap, Fire, Boom, Frost, Shatter, Comet, CometImpact, Hit, Crit, Death, Trigger, LootMagic, LootRare, LootUnique, LootGem, Coin, PlayerHit, Slam, EnemyCast, UiOk, UiNo, Ult, Clear, Flask, Chain, Count }
    const int Rate = 44100, Voices = 6;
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
        Make(S.Zap, b => { Noise(b, 0, 5200, 2.5f, .06f, .35f, F.Band); Tone(b, 0, 1900, 700, .05f, .14f, W.Sq); });
        Make(S.Chain, b => { Noise(b, 0, 6500, 3f, .05f, .3f, F.High); Tone(b, 0, 2600, 1200, .04f, .1f, W.Sq); });
        Make(S.Fire, b => { Noise(b, 0, 900, .7f, .22f, .4f, F.Low); Noise(b, 0, 2400, 1f, .1f, .2f, F.Band); });
        Make(S.Boom, b => { Tone(b, 0, 110, 36, .32f, .8f); Noise(b, 0, 700, .6f, .35f, .55f, F.Low); Noise(b, 0, 2600, 1f, .08f, .25f, F.Band); });
        Make(S.Frost, b => { Noise(b, 0, 7000, 4f, .18f, .3f, F.High); Tone(b, 0, 3100, 2900, .2f, .08f, W.Sine); Tone(b, .03f, 4200, 4000, .16f, .06f, W.Sine); });
        Make(S.Shatter, b => { for (int k = 0; k < 6; k++) Tone(b, k * .018f, 2600 + k * 420, 2300 + k * 300, .09f, .12f, W.Tri); Noise(b, 0, 6000, 2f, .12f, .35f, F.High); });
        Make(S.Comet, b => Noise(b, 0, 1400, .5f, .36f, .3f, F.Band));
        Make(S.CometImpact, b => { Tone(b, 0, 80, 26, .5f, 1f); Noise(b, 0, 500, .5f, .45f, .6f, F.Low); Noise(b, 0, 5000, 2f, .2f, .3f, F.High); });
        Make(S.Hit, b => { Tone(b, 0, 210, 80, .06f, .4f); Noise(b, 0, 2800, 1.2f, .03f, .28f, F.Band); });
        Make(S.Crit, b => { Tone(b, 0, 160, 50, .12f, .6f); Noise(b, 0, 3600, 1.5f, .05f, .35f, F.Band); Tone(b, 0, 2400, 1800, .07f, .15f, W.Tri); });
        Make(S.Death, b => { Noise(b, 0, 520, 1.2f, .16f, .45f, F.Band); Tone(b, .01f, 200, 70, .14f, .3f, W.Tri); });
        Make(S.Trigger, b => { Tone(b, 0, 660, 660, .09f, .2f, W.Sine); Tone(b, .05f, 990, 990, .12f, .2f, W.Sine); Tone(b, .1f, 1320, 1320, .2f, .18f, W.Sine); });
        Make(S.LootMagic, b => { Tone(b, 0, 1200, 1200, .12f, .2f, W.Sine); Tone(b, .05f, 1800, 1800, .15f, .14f, W.Sine); });
        Make(S.LootRare, b => { Tone(b, 0, 880, 880, .16f, .25f, W.Tri); Tone(b, .07f, 1320, 1320, .2f, .22f, W.Tri); Tone(b, .14f, 1760, 1760, .28f, .2f, W.Sine); });
        Make(S.LootUnique, b => { Tone(b, 0, 440, 440, .3f, .3f, W.Tri); Tone(b, .08f, 660, 660, .3f, .26f, W.Tri); Tone(b, .16f, 880, 880, .34f, .24f, W.Sine); Tone(b, .24f, 1320, 1320, .4f, .2f, W.Sine); });
        Make(S.LootGem, b => { Tone(b, 0, 1568, 1568, .1f, .2f, W.Sine); Tone(b, .06f, 2093, 2093, .14f, .18f, W.Sine); Tone(b, .12f, 2637, 2637, .25f, .16f, W.Sine); });
        Make(S.Coin, b => { Tone(b, 0, 2100, 2050, .05f, .2f, W.Tri); Tone(b, .04f, 2800, 2750, .1f, .18f, W.Tri); });
        Make(S.PlayerHit, b => { Tone(b, 0, 140, 60, .14f, .6f, W.Tri); Noise(b, 0, 900, 1f, .08f, .35f, F.Band); });
        Make(S.Slam, b => { Tone(b, 0, 70, 30, .35f, .85f); Noise(b, 0, 380, .6f, .3f, .45f, F.Low); });
        Make(S.EnemyCast, b => { Tone(b, 0, 500, 900, .12f, .14f, W.Tri); Noise(b, 0, 1800, 2f, .1f, .12f, F.Band); });
        Make(S.UiOk, b => Tone(b, 0, 1400, 900, .05f, .12f, W.Tri));
        Make(S.UiNo, b => { Tone(b, 0, 220, 180, .07f, .18f, W.Sq); Tone(b, .08f, 180, 150, .08f, .14f, W.Sq); });
        Make(S.Ult, b => { Tone(b, 0, 220, 880, .35f, .4f, W.Tri); Noise(b, 0, 3000, 1f, .3f, .2f, F.Band); });
        Make(S.Clear, b => { Tone(b, 0, 523, 523, .25f, .25f, W.Tri); Tone(b, .12f, 659, 659, .25f, .22f, W.Tri); Tone(b, .24f, 784, 784, .35f, .22f, W.Tri); Tone(b, .36f, 1046, 1046, .4f, .2f, W.Sine); });
        Make(S.Flask, b => { Tone(b, 0, 600, 1100, .2f, .2f, W.Sine); Noise(b, 0, 3000, 2f, .15f, .1f, F.Band); });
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
            float p() => 0.92f + (float)rng.NextDouble() * 0.18f;
            for (int i = 0; i < (int)S.Count; i++)
            {
                float c = pend[i]; if (c <= 0) continue;
                var s = (S)i;
                float vol = s is S.LootMagic or S.LootRare or S.LootUnique or S.LootGem or S.Trigger or S.Clear or S.Ult ? 0.75f : Lg(c);
                Play(s, vol, s is S.Trigger or S.Clear or S.LootRare or S.LootUnique or S.LootGem ? 1 : p());
            }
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
        var buf = new float[Rate * 3 / 4];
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
