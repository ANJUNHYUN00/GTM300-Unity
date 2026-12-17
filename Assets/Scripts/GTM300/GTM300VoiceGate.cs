using System;

namespace Panacea.GTM300
{
    // One RMS value per 20 ms block. A short, steady interval can establish
    // room level. Changing syllables must not train it to ignore the speaker.
    public sealed class GTM300VoiceGate
    {
        private readonly float[] recent = new float[12];
        private int count, next, sinceOnset;
        private float peak;
        public bool Calibrated { get; private set; }
        public float Background { get; private set; }
        public float Threshold { get; private set; }

        public void Reset(float threshold)
        {
            count = next = sinceOnset = 0;
            Calibrated = false;
            peak = Background = 0;
            Threshold = threshold;
        }

        public void EndPhrase()
        {
            peak = 0;
            sinceOnset = 0;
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

        public bool Observe(float rms, float nominal, out bool backgroundOnly)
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
            float speech = Calibrated ? Math.Min(nominal, Math.Max(nominal*.08f, peak*.08f)) : nominal;
            Threshold = Math.Max(Background*1.35f, (float)Math.Sqrt(Background*Background + speech*speech));
            if (sinceOnset > 0) sinceOnset++;
            if (rms < Threshold) return false;
            if (sinceOnset == 0) sinceOnset = 1;
            peak = Math.Max(peak, rms);
            return true;
        }
    }
}
