namespace KeyFlowPads.Audio;

// One WASAPI endpoint. Only the render thread moves playheads and envelopes.
public sealed class ServiceBus
{
    public sealed class Clip(float[] stereo, bool loop, double fade, float gain = 1)
    {
        internal readonly float[] Samples = stereo;
        internal readonly bool Loop = loop;
        internal readonly float Gain = gain;
        internal readonly int Frames = Math.Max(1, (int)(fade * PadLibrary.SampleRate));
        internal int At;
        public volatile bool Finished;
    }

    public sealed class Lane
    {
        public volatile float Level = 1;
        public volatile bool Mute, Solo;
        public volatile Clip? Source;
        private Clip? current, previous;
        private float mix, step, oldGain, level = 1;

        internal void Reset()
        {
            current = previous = null;
            mix = 0;
        }

        internal void Render(bool anySolo, ref float l, ref float r)
        {
            float target = Mute || anySolo && !Solo ? 0 : Level;
            level += Math.Clamp(target - level, -.001f, .001f);
            var next = Source;
            if (current != next)
            {
                previous = current;
                oldGain = mix;
                step = 1f / (next?.Frames ?? previous?.Frames ?? 1);
                current = next;
                mix = 0;
            }
            mix = Math.Min(1, mix + step);
            if (mix >= 1) previous = null;
            Add(previous, (1 - mix) * oldGain * level, ref l, ref r);
            Add(current, mix * level, ref l, ref r);
        }

        private static void Add(Clip? clip, float gain, ref float l, ref float r)
        {
            if (clip == null || clip.Finished) return;
            var data = clip.Samples;
            if (data.Length < 2) { clip.Finished = true; return; }
            gain *= clip.Gain;
            int remaining = (data.Length - clip.At) / 2;
            if (!clip.Loop) gain *= Math.Min(1f, remaining / (float)clip.Frames);
            int overlap = clip.Loop ? Math.Min(2205, data.Length / 8) : 0;
            if (remaining <= overlap)
            {
                int start = (overlap - remaining) * 2;
                float part = remaining / (float)overlap;
                l += data[start] * gain * (1-part);
                r += data[start+1] * gain * (1-part);
                gain *= part;
            }
            l += data[clip.At++] * gain;
            r += data[clip.At++] * gain;
            if (clip.At >= data.Length)
            {
                if (clip.Loop) clip.At = overlap * 2;
                else clip.Finished = true;
            }
        }

        internal float LiveGain => level;
    }

    public Lane Pads { get; } = new();
    public Lane Tracks { get; } = new();
    public Lane Effects { get; } = new();
    public volatile bool Paused;
    public volatile float Master = .65f, Duck = 1, FadeSeconds = 1;
    private float master, duck = 1;
    private int reset;
    public void Clear(bool immediate)
    {
        Pads.Source = Tracks.Source = Effects.Source = null;
        if (immediate || Paused) Interlocked.Exchange(ref reset, 1);
        Paused = false;
    }

    internal void Mix(float[] buffer, int offset, int count, bool music)
    {
        if (Interlocked.Exchange(ref reset, 0) != 0)
        {
            Pads.Reset(); Tracks.Reset(); Effects.Reset();
            master = 0;
        }
        bool solo = Pads.Solo || Tracks.Solo || Effects.Solo;
        float delta = 1 / (Math.Max(.02f, FadeSeconds) * PadLibrary.SampleRate);
        for (int i = offset; i < offset + count; i += 2)
        {
            float l = 0, r = 0;
            if (!Paused)
            {
                Pads.Render(solo, ref l, ref r);
                Tracks.Render(solo, ref l, ref r);
                Effects.Render(solo, ref l, ref r);
            }
            master += Math.Clamp(Master-master, -.001f, .001f);
            duck += Math.Clamp(Duck-duck, -delta, delta);
            float gain = (music ? Tracks : Pads).LiveGain;
            buffer[i] = Math.Clamp((l + buffer[i]*gain)*master*duck, -1, 1);
            buffer[i+1] = Math.Clamp((r + buffer[i+1]*gain)*master*duck, -1, 1);
        }
    }
}
