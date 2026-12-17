using System;
using System.IO;
using System.Threading;
using System.Diagnostics;

namespace Lunalo
{
    // Rolling 16 kHz microphone input. No device reset at a turn boundary.
    sealed class Duplex
    {
        readonly MemoryStream audio = new MemoryStream();
        int voiced, quiet, attack;
        double floor = 60;
        public double Level { get; private set; }
        public bool Talking { get; private set; }
        public event Action Started;
        public void Reset()
        {
            audio.SetLength(0);
            voiced = quiet = attack = 0;
            Talking = false;
            Level = 0;
        }

        public bool Push(byte[] pcm, bool automatic)
        {
            if (pcm.Length < 2) return false;
            double energy = 0;
            for (int i = 0; i + 1 < pcm.Length; i += 2)
            {
                double s = BitConverter.ToInt16(pcm, i);
                energy += s * s;
            }
            double rms = Math.Sqrt(energy / (pcm.Length / 2));
            var reference = Playback.Current;
            bool loud = rms > Math.Max(reference == null ? 235 : 340, floor * 3.2);
            bool echo = loud && reference != null && reference.Matches(pcm);
            bool voice = loud && !echo;
            Level = echo ? 0 : Math.Min(1, rms / 3600);
            if (!Talking && !loud) floor = .96 * floor + .04 * rms;
            if (echo) Array.Clear(pcm, 0, pcm.Length);
            audio.Write(pcm, 0, pcm.Length);
            attack = voice ? attack + 1 : 0;
            if (!Talking && attack >= 3)
            {
                Talking = true;
                voiced = attack - 1;
                Started?.Invoke();
            }
            if (Talking)
            {
                if (voice) { voiced++; quiet = 0; }
                else quiet++;
            }
            else if (audio.Length > 12800)
            {
                // Keep enough leading audio for consonants and the onset detector.
                Buffer.BlockCopy(audio.GetBuffer(), (int)audio.Length - 8000, audio.GetBuffer(), 0, 8000);
                audio.SetLength(8000);
                audio.Position = 8000;
            }
            return (automatic && Talking && quiet >= 13) || audio.Length >= 960000;
        }

        public byte[] Take()
        {
            byte[] result = voiced < 3 ? null : Voice.Wav(audio.ToArray());
            Reset();
            return result;
        }
    }

    // Reject correlated speaker leakage. This is an echo gate, not acoustic echo cancellation.
    sealed class Playback : IDisposable
    {
        static volatile Playback current;
        short[] samples;
        volatile int written;
        public Playback()
        {
            samples = new short[16000*15];
            current = this;
        }
        public void Append(byte[] pcm, int bytes)
        {
            int n = bytes / 3;
            int offset = Math.Max(written, (int)clock.ElapsedMilliseconds * 16);
            if (offset + n > samples.Length) Array.Resize(ref samples, Math.Max(offset+n, samples.Length*2));
            for(int j=0; j<n; j++)
                samples[offset+j] = BitConverter.ToInt16(pcm, j*3/2*2);
            written = offset+n;
        }
        readonly Stopwatch clock = Stopwatch.StartNew();
        long ended = -1;
        public static Playback Current
        {
            get
            {
                var p = current;
                if (p == null) return null;
                long t = Interlocked.Read(ref p.ended);
                return t < 0 || p.clock.ElapsedMilliseconds - t < 250 ? p : null;
            }
        }
        public Playback(byte[] wav, int offset, int bytes, int rate)
        {
            samples = new short[(int)((long)bytes * 8000 / rate)];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(wav, offset + 2 * (int)((long)i * rate / 16000));
            written = samples.Length;
            clock.Restart();
            current = this;
        }

        public bool Matches(byte[] pcm)
        {
            int limit = Math.Min(written - pcm.Length / 2, (int)clock.ElapsedMilliseconds * 16 + 480);
            int start = Math.Max(0, limit - 5600);
            if (limit < 0) return false;
            double energy = 0;
            for (int j = 0; j < pcm.Length / 2; j += 8)
            {
                double x = BitConverter.ToInt16(pcm, 2*j);
                energy += x*x;
            }
            for (int i = start; i <= limit; i += 2)
            {
                double xy = 0, yy = 0;
                for (int j = 0; j < pcm.Length / 2; j += 8)
                {
                    double y = samples[i+j];
                    yy += y*y;
                    xy += y*BitConverter.ToInt16(pcm, 2*j);
                }
                if (yy > 0 && xy*xy > .26 * yy * energy) return true;
            }
            return false;
        }
        public void Dispose() => Interlocked.Exchange(ref ended, clock.ElapsedMilliseconds);
    }
}
