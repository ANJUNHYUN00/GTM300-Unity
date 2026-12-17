using System;

namespace Panacea.GTM300
{
    // One RMS value per 20 ms block. A short, steady interval can establish
    // room level. Changing syllables must not train it to ignore the speaker.
    public sealed class GTM300VoiceGate
    {
        private readonly float[] recent = new float[12];
        private readonly float[] pitchFrame = new float[320];
        private int candidate, hold, pending;
        internal int LeadBlocks { get; private set; }
        private int count, next, sinceOnset;
        private float peak;
        public bool Calibrated { get; private set; }
        public float Background { get; private set; }
        public float Threshold { get; private set; }

        public void Reset(float threshold)
        {
            count = next = 0;
            EndPhrase();
            Calibrated = false;
            Background = 0;
            Threshold = threshold;
        }

        public void EndPhrase()
        {
            peak = 0;
            sinceOnset = candidate = hold = pending = LeadBlocks = 0;
        }

        // Decoder copy only, at 16 kHz. Look for one dominant low tone in
        // 200 ms of pre-roll, then verify its phase and level in the real tail.
        // Never learn a noise profile from the middle of a spoken instruction.
        public static bool ReduceSteadyTone(float[] mono)
        {
            const int window = 3200, tail = 1600;
            int end = mono.Length;
            while (end > 0 && mono[end-1] == 0) end--; // omit decoder padding
            if (end < window*2) return false;
            double energy = 0;
            for (int i = 0; i < window; i++) energy += mono[i]*mono[i];
            if (energy < window*.004*.004) return false;

            // A full number of periods fits the window for each 5 Hz bin.
            for (int hz = 40; hz <= 200; hz += 5)
            {
                double w = 2*Math.PI*hz/16000;
                double cos = Math.Cos(w), sin = Math.Sin(w);
                double x = 1, y = 0, a = 0, b = 0;
                for (int i = 0; i < window; i++)
                {
                    a += mono[i]*x;
                    b += mono[i]*y;
                    double next = x*cos - y*sin;
                    y = x*sin + y*cos;
                    x = next;
                }
                if (2*(a*a+b*b) < .85*window*energy) continue;
                var tone = new float[window];
                for (int i = 0; i < window; i++)
                    tone[i] = (float)(2*(a*Math.Cos(w*i) + b*Math.Sin(w*i))/window);
                double residual = 0;
                for (int i = end-tail; i < end; i++)
                {
                    double diff = mono[i] - tone[i%window];
                    residual += diff*diff;
                }
                if (residual*window > .1*energy*tail) return false;
                for (int i = 0; i < end; i++) mono[i] -= tone[i%window];
                return true;
            }
            return false;
        }

        // Require pitch at speech onset. Two periodic blocks in a short
        // window reject individual taps. The ring's pre-roll keeps the consonants
        // before the first vowel, and the rest of the word can be unvoiced.
        private bool HasPitch(float[] block, int rate, int channels)
        {
            // Average down to roughly 8 kHz. Pre-emphasis reduces rumble. Use
            // the energy of the whole frame so a single impulse cannot pass.
            int stride = Math.Max(1, rate / 8000) * channels;
            int n = block.Length / stride;
            double energy = 0;
            float previous = 0;
            for (int i = 0; i < n; i++)
            {
                float sample = 0;
                for (int j = 0; j < stride; j++) sample += block[i*stride+j];
                float value = i == 0 ? 0 : sample - .9f*previous;
                previous = sample;
                pitchFrame[i] = value;
                energy += value*value;
            }
            if (energy <= 0 || IsSingleTone(n)) return false;
            // A 20 ms block contains 1.5 to 8 periods at 75–400 Hz.
            for (int lag = n/8; lag <= n*2/3; ++lag)
            {
                double sum = 0;
                for (int i = lag; i < n; ++i) sum += pitchFrame[i] * pitchFrame[i-lag];
                if (sum > .29*energy) return true;
            }
            return false;
        }

        // A beep or mains buzz can also repeat at a voice lag. For a sinusoid
        // the sum of samples 1 ms either side is a constant times the centre.
        // Reject only a very close fit so harmonics in vowels still qualify.
        private bool IsSingleTone(int n)
        {
            int offset = n/20;
            double centre = 0, sides = 0, cross = 0;
            for (int i = offset+1; i < n-offset; i++)
            {
                double a = pitchFrame[i], b = pitchFrame[i-offset] + pitchFrame[i+offset];
                centre += a*a;
                sides += b*b;
                cross += a*b;
            }
            return centre > 0 && sides - cross*cross/centre < .02*centre;
        }

        public bool Observe(float rms, float nominal, out bool backgroundOnly,
                            float[] block = null, int rate = 16000, int channels = 1)
        {
            recent[next] = rms;
            next = (next+1) % recent.Length;
            if (count < recent.Length) count++;
            backgroundOnly = false;
            if (count == recent.Length)
            {
                float low = float.MaxValue, high = 0, sum = 0;
                foreach (float value in recent)
                {
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                    sum += value;
                }
                // A sustained vowel can be as steady as a fan. Once we have
                // speech, do not raise the floor in the middle of a word.
                if (high <= low*1.35f + .00025f && (sinceOnset < recent.Length || high <= Background))
                {
                    Background = sum / recent.Length;
                    Calibrated = true;
                    // A fan already running when the input opens can exceed
                    // the nominal threshold for the entire initial window.
                    backgroundOnly = peak <= Background*1.35f + .00025f;
                }
            }

            // In a quiet room, lower the onset threshold. Follow the speaker's
            // peak within the phrase to keep trailing breaths out of the tail.
            if (candidate > 0) candidate--;
            if (hold > 0) hold--;
            float floor = hold > 0 ? .08f : .12f;
            float speech = Calibrated ? Math.Min(nominal, Math.Max(nominal*floor, peak*.08f)) : nominal;
            Threshold = Math.Max(Background*1.35f, (float)Math.Sqrt(Background*Background + speech*speech));
            if (sinceOnset > 0) sinceOnset++;
            LeadBlocks = 0;
            if (rms < Threshold) { pending = 0; return false; }
            if (block != null)
            {
                if (HasPitch(block, rate, channels))
                {
                    if (hold == 0 && candidate == 0) candidate = 6;
                    else
                    {
                        hold = 9; // 160 ms for soft or unvoiced syllables.
                        candidate = 0;
                    }
                }
                // Preserve the original start of a confirmed word. Moving the
                // decoder window forward can drop its first consonant.
                if (hold == 0) { pending = Math.Min(6, pending+1); return false; }
                LeadBlocks = pending;
                pending = 0;
            }
            if (sinceOnset == 0) sinceOnset = 1;
            peak = Math.Max(peak, rms);
            return true;
        }
    }
}
