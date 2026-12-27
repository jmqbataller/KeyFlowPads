using NAudio.Dsp;
using NAudio.Wave;

namespace KeyFlowPads.Audio;

public static class SongTools
{
    private const int Rate = PadLibrary.SampleRate;

    public static float[] Load(PreparedMusic file, double a = 0, double b = 0)
    {
        using var wav = MusicLibrary.OpenAudio(file.Path);
        long start = file.Track.FirstFrame + (long)(Rate * a);
        long end = b == 0 ? file.Track.EndFrame : file.Track.FirstFrame + (long)(Rate * b);
        if (a < 0 || end > file.Track.EndFrame || end <= start || end-start > Rate*900)
            throw new InvalidDataException("Choose a valid range of up to 15 minutes. B = 0 means end.");
        wav.Position = start * wav.WaveFormat.BlockAlign;
        float[] data = new float[2*(end-start)];
        MusicLibrary.ReadExactly(wav.ToSampleProvider(), data, data.Length);
        return data;
    }

    // Estimate tonic from a pitch-class histogram, tempo from the onset envelope.
    public static (int Key, bool Minor, int Bpm) Analyze(float[] data)
    {
        const int n = 8192;
        double[] chroma = new double[12];
        var fft = new Complex[n];
        int frames = data.Length / 2;
        for (int k = 0; k < Math.Min(128, frames/n); k++)
        {
            int pos = (int)((long)k * frames / Math.Min(128, frames/n));
            for (int i=0; i<n; i++)
                fft[i] = new Complex { X = (data[2*(pos+i)] + data[2*(pos+i)+1]) *
                    (float)FastFourierTransform.HannWindow(i,n) };
            FastFourierTransform.FFT(true, 13, fft);
            for (int i=12; i<300; i++)
            {
                int note = (int)Math.Round(69 + 12*Math.Log2(i*Rate/(440d*n)));
                chroma[note%12] += Math.Sqrt(fft[i].X*fft[i].X + fft[i].Y*fft[i].Y);
            }
        }
        double[][] profiles = [[6.35,2.23,3.48,2.33,4.38,4.09,2.52,5.19,2.39,3.66,2.29,2.88],
            [6.33,2.68,3.52,5.38,2.6,3.53,2.54,4.75,3.98,2.69,3.34,3.17]];
        double best = 0;
        int key = -1;
        for (int i=0;i<24;i++)
        {
            var p = profiles[i/12];
            double avg = p.Average();
            double score = Enumerable.Range(0,12).Sum(j=>chroma[(j+i)%12]*(p[j]-avg))
                / Math.Sqrt(p.Sum(x=>(x-avg)*(x-avg)));
            if (score > best) { best = score; key = i; }
        }
        var onset = new double[frames/441];
        double last = 0;
        for (int i=0;i<onset.Length;i++)
        {
            double power = 0;
            for (int j=i*882;j<(i+1)*882;j++) power += data[j]*data[j];
            onset[i] = Math.Max(0,Math.Sqrt(power)-last);
            last = Math.Sqrt(power);
        }
        best = 0;
        int bpm = 0;
        for (int lag=30;lag<=100;lag++)
        {
            double score = 0;
            for (int j=lag;j<onset.Length;j++) score += onset[j]*onset[j-lag];
            if (score > best) { best = score; bpm = (int)Math.Round(6000d/lag); }
        }
        return (key%12,key>=12,bpm);
    }

    public static float[] Process(float[] data, int semitones, int tempo, bool normalize)
    {
        if (tempo is < 50 or > 200 || Math.Abs(semitones)>12)
            throw new ArgumentOutOfRangeException(nameof(tempo));
        if (normalize)
        {
            double power = 0;
            float peak = 0;
            foreach (float x in data) { power += x*x; peak = Math.Max(peak,Math.Abs(x)); }
            float gain = (float)Math.Min(.94/Math.Max(.001,peak),.105/Math.Max(.01,Math.Sqrt(power/data.Length)));
            for (int i=0;i<data.Length;i++) data[i] *= gain;
        }
        if (tempo==100 && semitones==0) return data;
        // Overlap-add resampled grains, aligning successive grains by waveform similarity.
        double pitch = Math.Pow(2,semitones/12d);
        int length = data.Length/2;
        float[] result = new float[2*(int)(length*100d/tempo)];
        const int hop=1536, overlap=512;
        for (int at=0;at<result.Length/2;at+=hop)
        {
            int nominal = (int)(at*tempo/100d), start=nominal;
            double best = double.MaxValue;
            if (at>0 && at+overlap<result.Length/2)
            {
                for (int s=Math.Max(0,nominal-320);s<=nominal+320 && s+pitch*overlap<length;s+=4)
                {
                    double diff=0;
                    for (int i=0;i<overlap;i+=8)
                    {
                        float d=result[2*(at+i)]-data[2*(s+(int)(i*pitch))];
                        diff+=d*d;
                    }
                    if (diff<best) { best=diff; start=s; }
                }
            }
            for (int i=0;i<hop+overlap && at+i<result.Length/2;i++)
            {
                double pos=start+i*pitch;
                int index=(int)pos;
                if (index+1>=length) break;
                float t=(float)(pos-index), w=at==0?1:Math.Min(1,i/(float)overlap);
                for (int c=0;c<2;c++)
                {
                    int j=2*index+c, k=2*(at+i)+c;
                    result[k]=result[k]*(1-w)+(data[j]*(1-t)+data[j+2]*t)*w;
                }
            }
        }
        return result;
    }
}
