using System.Media;

namespace PatiDesk;

/// <summary>
/// Zero-dependency in-memory PCM WAV synthesizer with 5 selectable sound packs
/// (Mixed, Kitten, Classic, Chirp/Trill, Chonk) and rich natural variation:
/// formant-shaped meows, baby mews, authentic cat trills, breathing purr rumbles,
/// startled yips, and soft woody boops — never repeating the exact same sound twice!
/// </summary>
public sealed class CatAudio
{
    private const int SampleRate = 22050;
    private readonly Random _rng = new();
    private double _lastSoundUtc;
    private int _lastVariant = -1;

    public CatSoundPack Pack { get; set; } = CatSoundPack.Mixed;

    public void PlayMeow(int volumePercent, float pitchScale = 1.0f, bool bypassCooldown = false)
    {
        if (!CanPlay(volumePercent, bypassCooldown ? 0.14 : 0.25)) return;
        float vol = volumePercent / 100f;
        int variant = PickVariant();
        float pJitter = 0.92f + (float)_rng.NextDouble() * 0.16f;
        float durJitter = 0.90f + (float)_rng.NextDouble() * 0.22f;
        float p = pitchScale * pJitter;

        byte[] wav = variant switch
        {
            0 => BuildFormantMeowWav(vol, p * 1.00f, 0.42f * durJitter, breathy: 0.08f),      // warm classic mi-aa-oo
            1 => BuildMewChirpWav(vol, p * 1.30f, 0.30f * durJitter),                         // sweet baby squeak/mew
            2 => BuildTrillChirpWav(vol, p * 1.08f, 0.44f * durJitter),                       // authentic cat brrr-mrrp!
            3 => BuildFormantMeowWav(vol, p * 0.78f, 0.48f * durJitter, breathy: 0.13f),      // cozy deep chonk mraow
            4 => BuildDoubleMewWav(vol, p * 1.16f),                                           // playful two-note mi-mi!
            5 => BuildTrillChirpWav(vol, p * 0.96f, 0.38f * durJitter),                       // soft greeting chirp
            6 => BuildVelvetSighMewWav(vol, p * 0.92f, 0.56f * durJitter),                    // velvety sleepy sigh-mew
            7 => BuildMusicalChimeMewWav(vol, p * 1.00f),                                     // warm lo-fi bell + soft mew
            _ => BuildCuriousQuestionWav(vol, p * 1.05f, 0.42f * durJitter)                   // curious upward "mrr-ew?"
        };
        PlayAsync(wav);
    }

    public void PlayPurr(int volumePercent, bool bypassCooldown = false)
    {
        if (!CanPlay(volumePercent, bypassCooldown ? 0.18 : 0.45)) return;
        float p = Pack switch
        {
            CatSoundPack.Kitten => 1.25f,
            CatSoundPack.Chonk => 0.85f,
            _ => 0.94f + (float)_rng.NextDouble() * 0.16f
        };
        PlayAsync(BuildPurrWav(volumePercent / 100f, p));
    }

    public void PlayBoop(int volumePercent)
    {
        if (!CanPlay(volumePercent, 0.14)) return;
        float vol = volumePercent / 100f;
        if (_rng.Next(2) == 0)
            PlayAsync(BuildWoodBoopWav(vol, 0.90f + (float)_rng.NextDouble() * 0.28f));
        else
            PlayAsync(BuildTinyChimeWav(vol, 0.92f + (float)_rng.NextDouble() * 0.24f));
    }

    public void PlayStartle(int volumePercent)
    {
        if (!CanPlay(volumePercent, 0.25)) return;
        PlayAsync(BuildStartleYipWav(volumePercent / 100f, Pack == CatSoundPack.Chonk ? 0.85f : 1.18f));
    }

    public void PlayTestCycle(int volumePercent)
    {
        if (volumePercent <= 0) return;
        _lastSoundUtc = 0; // always respond immediately on Test button!
        PlayMeow(volumePercent, 1.0f);
    }

    /// <summary>
    /// Gentle, lower-volume spontaneous cat voice matching live mood (cozy purr when resting,
    /// varied soft meow/trill/chirp when awake). Never startling!
    /// </summary>
    public void PlayAmbient(int volumePercent, bool isResting)
    {
        int softVol = Math.Max(5, (int)MathF.Round(volumePercent * 0.70f));
        if (isResting)
        {
            PlayPurr(softVol);
            return;
        }
        if (_rng.NextDouble() < 0.28)
            PlayPurr(softVol);
        else
            PlayMeow(softVol, 0.94f + (float)_rng.NextDouble() * 0.14f);
    }

    private int PickVariant()
    {
        if (Pack == CatSoundPack.Kitten) return _rng.Next(2) == 0 ? 1 : 4;
        if (Pack == CatSoundPack.Classic) return 0;
        if (Pack == CatSoundPack.Chirp) return _rng.Next(2) == 0 ? 2 : 5;
        if (Pack == CatSoundPack.Chonk) return 3;
        if (Pack == CatSoundPack.SleepyMew) return 6;
        if (Pack == CatSoundPack.Musical) return 7;
        if (Pack == CatSoundPack.Curious) return 8;

        // Mixed: cycle randomly across all 9 voices, never repeating immediately!
        int next;
        do { next = _rng.Next(9); } while (next == _lastVariant);
        _lastVariant = next;
        return next;
    }

    private bool CanPlay(int vol, double cooldownSec)
    {
        if (vol <= 0) return false;
        double now = Environment.TickCount64 / 1000.0;
        if (now - _lastSoundUtc < cooldownSec) return false;
        _lastSoundUtc = now;
        return true;
    }

    private static void PlayAsync(byte[] wav)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                using var ms = new MemoryStream(wav);
                using var sp = new SoundPlayer(ms);
                sp.PlaySync();
            }
            catch (Exception ex) { PatiLog.Warn("CatAudio.PlayAsync", ex); }
        });
    }

    public string AnalyzeVoicesForAudit()
    {
        static (float PeakPct, double RmsDb, double DurMs) Measure(byte[] wav)
        {
            int n = (wav.Length - 44) / 2;
            short maxAbs = 0;
            double sumSq = 0;
            for (int i = 0; i < n; i++)
            {
                short s = BitConverter.ToInt16(wav, 44 + i * 2);
                short a = s == short.MinValue ? short.MaxValue : Math.Abs(s);
                if (a > maxAbs) maxAbs = a;
                double d = s / 32768.0;
                sumSq += d * d;
            }
            double rms = n > 0 ? Math.Sqrt(sumSq / n) : 0.0;
            double db = rms > 1e-6 ? 20.0 * Math.Log10(rms) : -99.0;
            return (maxAbs / 327.67f, db, (n * 1000.0) / SampleRate);
        }

        var m40 = Measure(BuildFormantMeowWav(0.40f, 1f, 0.42f, 0.08f));
        var t40 = Measure(BuildTrillChirpWav(0.40f, 1.08f, 0.44f));
        var p40 = Measure(BuildPurrWav(0.40f, 1f));
        var m100 = Measure(BuildFormantMeowWav(1.00f, 1f, 0.42f, 0.08f));
        var p100 = Measure(BuildPurrWav(1.00f, 1f));
        return $"Meow40=(peak={m40.PeakPct:F0}%,rms={m40.RmsDb:F1}dB,{m40.DurMs:F0}ms) " +
               $"Trill40=(peak={t40.PeakPct:F0}%,rms={t40.RmsDb:F1}dB,{t40.DurMs:F0}ms) " +
               $"Purr40=(peak={p40.PeakPct:F0}%,rms={p40.RmsDb:F1}dB,{p40.DurMs:F0}ms) " +
               $"Meow100=(peak={m100.PeakPct:F0}%,rms={m100.RmsDb:F1}dB) " +
               $"Purr100=(peak={p100.PeakPct:F0}%,rms={p100.RmsDb:F1}dB)";
    }

    private byte[] BuildFormantMeowWav(float vol, float pitch, float durSec, float breathy)
    {
        int samples = (int)(SampleRate * durSec);
        var buf = new double[samples];
        double phase = 0, vibratoPhase = 0;
        double lastNoise = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.58) * Math.PI) * (1.0 - 0.10 * t);
            vibratoPhase += 2.0 * Math.PI * 6.5 / SampleRate;
            double vib = Math.Sin(vibratoPhase) * 14.0 * Math.Sin(t * Math.PI);

            // Natural rising-then-falling cat vowel pitch contour: m-ee -> aa -> oo
            double baseFreq = 490.0 + Math.Sin(Math.Pow(t, 0.78) * Math.PI) * 320.0 - t * 150.0;
            double freq = (baseFreq + vib) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;

            // Blend harmonics mimicking shifting mouth formant opening & closing
            double open = Math.Sin(t * Math.PI);
            double voice = Math.Sin(phase) * (0.58 - 0.10 * open)
                         + Math.Sin(phase * 2.0) * (0.24 + 0.16 * open)
                         + Math.Sin(phase * 3.0) * (0.08 + 0.12 * open * open)
                         + Math.Sin(phase * 4.0) * 0.06 * open;

            double rawN = _rng.NextDouble() * 2.0 - 1.0;
            lastNoise = lastNoise * 0.80 + rawN * 0.20;
            buf[i] = (voice + lastNoise * breathy) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.84f, leadInMs: 65);
    }

    private byte[] BuildMewChirpWav(float vol, float pitch, float durSec)
    {
        int samples = (int)(SampleRate * durSec);
        var buf = new double[samples];
        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.52) * Math.PI);
            double freq = (650.0 + Math.Sin(t * Math.PI * 0.85) * 430.0) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            buf[i] = (Math.Sin(phase) * 0.70 + Math.Sin(phase * 2.0) * 0.22 + Math.Sin(phase * 3.0) * 0.08) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.82f, leadInMs: 65);
    }

    private byte[] BuildTrillChirpWav(float vol, float pitch, float durSec)
    {
        int samples = (int)(SampleRate * durSec);
        var buf = new double[samples];
        double phase = 0, trillPhase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.60) * Math.PI);
            trillPhase += 2.0 * Math.PI * 27.0 / SampleRate;
            double trillMod = 1.0 + 0.14 * Math.Sin(trillPhase) * (1.0 - 0.50 * t);
            double freq = (420.0 + Math.Pow(t, 0.88) * 350.0) * trillMod * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double am = 0.70 + 0.30 * Math.Sin(trillPhase);
            buf[i] = (Math.Sin(phase) * 0.64 + Math.Sin(phase * 2.0) * 0.26 + Math.Sin(phase * 3.0) * 0.10) * am * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.84f, leadInMs: 65);
    }

    private byte[] BuildDoubleMewWav(float vol, float pitch)
    {
        int samples = (int)(SampleRate * 0.48);
        var buf = new double[samples];
        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = 0;
            double freq = 600.0;
            if (t < 0.38)
            {
                double u = t / 0.38;
                env = Math.Sin(u * Math.PI) * 0.90;
                freq = (560.0 + u * 270.0) * pitch;
            }
            else if (t > 0.46)
            {
                double u = (t - 0.46) / 0.54;
                env = Math.Sin(Math.Pow(u, 0.68) * Math.PI);
                freq = (640.0 + Math.Sin(u * Math.PI) * 340.0 - u * 110.0) * pitch;
            }
            phase += 2.0 * Math.PI * freq / SampleRate;
            buf[i] = (Math.Sin(phase) * 0.68 + Math.Sin(phase * 2.0) * 0.22 + Math.Sin(phase * 3.0) * 0.10) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.84f, leadInMs: 65);
    }

    private byte[] BuildStartleYipWav(float vol, float pitch)
    {
        int samples = (int)(SampleRate * 0.19);
        var buf = new double[samples];
        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.45) * Math.PI);
            double freq = (540.0 + Math.Pow(t, 0.6) * 580.0) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            buf[i] = (Math.Sin(phase) * 0.72 + Math.Sin(phase * 2.0) * 0.24) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.78f, leadInMs: 55);
    }

    private byte[] BuildPurrWav(float vol, float pitch)
    {
        // Rich, warm, Bluetooth/laptop-speaker-friendly purr (~0.95s):
        // adds 118/236/354 Hz upper body harmonics + gentle breathy rumble so small speakers actually reproduce it!
        int samples = (int)(SampleRate * 0.95);
        var buf = new double[samples];
        double phase = 0, lastNoise = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double breathEnv = Math.Pow(Math.Sin(t * Math.PI), 0.72);
            double rumble = 0.38 + 0.62 * Math.Pow(0.5 + 0.5 * Math.Sin(2.0 * Math.PI * 24.5 * (i / (double)SampleRate)), 0.85);
            phase += 2.0 * Math.PI * ((118.0 + Math.Sin(t * 6.0) * 10.0) * pitch) / SampleRate;
            double rawN = _rng.NextDouble() * 2.0 - 1.0;
            lastNoise = lastNoise * 0.82 + rawN * 0.18;
            double tone = Math.Sin(phase) * 0.52
                        + Math.Sin(phase * 2.0) * 0.38
                        + Math.Sin(phase * 3.0) * 0.18
                        + lastNoise * 0.28;
            buf[i] = tone * rumble * breathEnv;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.72f, leadInMs: 65);
    }

    private static byte[] BuildWoodBoopWav(float vol, float pitch)
    {
        int samples = (int)(SampleRate * 0.12);
        var buf = new double[samples];
        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Pow(1.0 - t, 2.0);
            double freq = (360.0 + t * 300.0) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            buf[i] = (Math.Sin(phase) * 0.82 + Math.Sin(phase * 2.0) * 0.18) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.62f, leadInMs: 45);
    }

    private static byte[] BuildTinyChimeWav(float vol, float pitch)
    {
        int samples = (int)(SampleRate * 0.15);
        var buf = new double[samples];
        double phase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Pow(1.0 - t, 2.2);
            double freq = (780.0 + Math.Sin(t * Math.PI) * 140.0) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            buf[i] = (Math.Sin(phase) * 0.72 + Math.Sin(phase * 2.0) * 0.28) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.56f, leadInMs: 45);
    }

    private byte[] BuildVelvetSighMewWav(float vol, float pitch, float durSec)
    {
        // Warm, velvety downward sigh-mew layered with whisper-soft breath — ultra soothing!
        int samples = (int)(SampleRate * durSec);
        var buf = new double[samples];
        double phase = 0, lastNoise = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.48) * Math.PI) * (1.0 - 0.18 * t);
            double freq = (420.0 + 170.0 * Math.Sin(t * Math.PI * 0.72) - 185.0 * t * t) * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double rawN = _rng.NextDouble() * 2.0 - 1.0;
            lastNoise = lastNoise * 0.88 + rawN * 0.12;
            double voice = Math.Sin(phase) * 0.74
                         + Math.Sin(phase * 2.0) * 0.18 * (1.0 - 0.5 * t)
                         + Math.Sin(phase * 3.0) * 0.04;
            buf[i] = (voice + lastNoise * 0.16) * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.76f, leadInMs: 65);
    }

    private static byte[] BuildMusicalChimeMewWav(float vol, float pitch)
    {
        // Adorable lo-fi pentatonic two-note bell + soft cat hum (C5 -> E5 -> G5 warm marimba feel!)
        int samples = (int)(SampleRate * 0.56);
        var buf = new double[samples];
        double p1 = 0, p2 = 0, p3 = 0;
        for (int i = 0; i < samples; i++)
        {
            double sec = i / (double)SampleRate;
            double s = 0;
            // Note 1: warm C5 (523 Hz)
            double e1 = Math.Exp(-sec * 6.5) * Math.Min(1.0, sec / 0.012);
            p1 += 2.0 * Math.PI * (523.25 * pitch) / SampleRate;
            s += (Math.Sin(p1) * 0.75 + Math.Sin(p1 * 2.0) * 0.18) * e1;
            // Note 2: sweet E5 (659 Hz)
            if (sec >= 0.11)
            {
                double u = sec - 0.11;
                double e2 = Math.Exp(-u * 6.0) * Math.Min(1.0, u / 0.012);
                p2 += 2.0 * Math.PI * (659.25 * pitch) / SampleRate;
                s += (Math.Sin(p2) * 0.72 + Math.Sin(p2 * 2.0) * 0.18) * e2;
            }
            // Note 3: airy G5 (784 Hz)
            if (sec >= 0.22)
            {
                double u = sec - 0.22;
                double e3 = Math.Exp(-u * 5.2) * Math.Min(1.0, u / 0.014);
                p3 += 2.0 * Math.PI * (783.99 * pitch) / SampleRate;
                s += (Math.Sin(p3) * 0.70 + Math.Sin(p3 * 2.0) * 0.16) * e3;
            }
            buf[i] = s;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.72f, leadInMs: 55);
    }

    private byte[] BuildCuriousQuestionWav(float vol, float pitch, float durSec)
    {
        // Playful upward-rising "prr-ew?" questioning cat greeting!
        int samples = (int)(SampleRate * durSec);
        var buf = new double[samples];
        double phase = 0, trillPhase = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)samples;
            double env = Math.Sin(Math.Pow(t, 0.56) * Math.PI);
            trillPhase += 2.0 * Math.PI * 24.0 / SampleRate;
            double trill = t < 0.45 ? (1.0 + 0.11 * Math.Sin(trillPhase) * (1.0 - t / 0.45)) : 1.0;
            double freq = (370.0 + Math.Pow(t, 1.35) * 460.0) * trill * pitch;
            phase += 2.0 * Math.PI * freq / SampleRate;
            double s = Math.Sin(phase) * 0.66 + Math.Sin(phase * 2.0) * 0.24 + Math.Sin(phase * 3.0) * 0.08;
            buf[i] = s * env;
        }
        return NormalizeAndWrapWav(buf, vol, targetPeak: 0.80f, leadInMs: 65);
    }

    private static byte[] NormalizeAndWrapWav(double[] buf, float vol, float targetPeak, int leadInMs)
    {
        double maxAbs = 0.0;
        for (int i = 0; i < buf.Length; i++)
        {
            double a = Math.Abs(buf[i]);
            if (a > maxAbs) maxAbs = a;
        }
        int leadSamples = Math.Max(0, (SampleRate * leadInMs) / 1000);
        int totalSamples = leadSamples + buf.Length;
        var pcm = new short[totalSamples];
        if (maxAbs > 1e-6 && vol > 0f)
        {
            double gain = (Math.Clamp(targetPeak * vol, 0f, 0.92f) * 32767.0) / maxAbs;
            for (int i = 0; i < buf.Length; i++)
                pcm[leadSamples + i] = (short)Math.Clamp(buf[i] * gain, short.MinValue, short.MaxValue);
        }
        return WrapWav(pcm);
    }

    private static byte[] WrapWav(short[] pcm)
    {
        using var ms = new MemoryStream(44 + pcm.Length * 2);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + pcm.Length * 2);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(pcm.Length * 2);
        for (int i = 0; i < pcm.Length; i++) bw.Write(pcm[i]);
        return ms.ToArray();
    }
}
