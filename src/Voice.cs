using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Speech.Synthesis;

namespace Lunalo
{
    sealed class Voice : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format
        {
            public ushort Tag, Channels;
            public uint Rate, Bytes;
            public ushort Align, Bits, Extra;
            public Format(int rate)
            {
                Tag = 1;
                Channels = 1;
                Rate = (uint)rate;
                Bytes = Rate * 2;
                Align = 2;
                Bits = 16;
                Extra = 0;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr data;
            public uint length, used;
            public UIntPtr user;
            public uint flags, loops;
            public IntPtr next, reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Caps
        {
            public ushort mid, pid;
            public int version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string name;
            public uint formats;
            public ushort channels, reserved;
            public int support;
        }

        [DllImport("winmm.dll")]
        static extern int waveInGetNumDevs();
        [DllImport("winmm.dll")]
        static extern int waveOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int waveInGetDevCapsW(int id, out Caps c, int size);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int waveOutGetDevCapsW(int id, out Caps c, int size);
        [DllImport("winmm.dll")]
        static extern int waveInOpen(out IntPtr h, int id, ref Format f, IntPtr cb, IntPtr instance, int flags);
        [DllImport("winmm.dll")]
        static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")]
        static extern int waveInPrepareHeader(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveInAddBuffer(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")]
        static extern int waveInUnprepareHeader(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveInClose(IntPtr h);
        [DllImport("winmm.dll")]
        static extern int waveOutOpen(out IntPtr h, int id, ref Format f, IntPtr cb, IntPtr instance, int flags);
        [DllImport("winmm.dll")]
        static extern int waveOutPrepareHeader(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutWrite(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")]
        static extern int waveOutUnprepareHeader(IntPtr h, IntPtr p, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutClose(IntPtr h);
        static readonly int size = Marshal.SizeOf(typeof(Header));
        static void Check(int code)
        {
            if (code != 0)
                throw new Exception("Windows audio error " + code + ". Check the device and microphone privacy settings.");
        }

        static IntPtr Buffer(int n)
        {
            var p = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new Header { data = Marshal.AllocHGlobal(n), length = (uint)n }, p, false);
            return p;
        }

        static Header Read(IntPtr p) => Marshal.PtrToStructure<Header>(p);
        static void Free(IntPtr p)
        {
            Marshal.FreeHGlobal(Read(p).data);
            Marshal.FreeHGlobal(p);
        }

        public static string[] Devices(bool mic)
        {
            var list = new List<string>
            {
                "Windows default"
            };
            for (int i = 0; i < (mic ? waveInGetNumDevs() : waveOutGetNumDevs()); i++)
            {
                Caps c;
                var n = Marshal.SizeOf(typeof(Caps));
                int code = mic ? waveInGetDevCapsW(i, out c, n - 4) : waveOutGetDevCapsW(i, out c, n);
                list.Add(code == 0 ? c.name : "Device " + i);
            }

            return list.ToArray();
        }

        public static byte[] Wav(byte[] pcm)
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms);
            w.Write(0x46464952);
            w.Write(36 + pcm.Length);
            w.Write(0x45564157);
            w.Write(0x20746d66);
            w.Write(16);
            w.Write(65537);
            w.Write(16000);
            w.Write(32000);
            w.Write(1048578);
            w.Write(0x61746164);
            w.Write(pcm.Length);
            w.Write(pcm);
            return ms.ToArray();
        }

        readonly List<IntPtr> buffers = new List<IntPtr>();
        IntPtr input;
        readonly MemoryStream audio = new MemoryStream();
        int index, quiet, spoken;
        public double Level;
        public bool Active => input != IntPtr.Zero;

        public void Start(int id)
        {
            Dispose();
            var f = new Format(16000);
            Check(waveInOpen(out input, id, ref f, IntPtr.Zero, IntPtr.Zero, 0));
            index = quiet = spoken = 0;
            audio.SetLength(0);
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    var p = Buffer(1280);
                    buffers.Add(p);
                    Check(waveInPrepareHeader(input, p, size));
                    Check(waveInAddBuffer(input, p, size));
                }

                Check(waveInStart(input));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool Poll(bool auto)
        {
            while (Active)
            {
                var p = buffers[index];
                var h = Read(p);
                if ((h.flags & 1) == 0)
                    break;
                var data = new byte[h.used];
                Marshal.Copy(h.data, data, 0, data.Length);
                audio.Write(data, 0, data.Length);
                double sum = 0;
                for (int j = 0; j + 1 < data.Length; j += 2)
                {
                    double a = BitConverter.ToInt16(data, j);
                    sum += a * a;
                }

                Level = Math.Min(1, Math.Sqrt(sum / Math.Max(1, data.Length / 2)) / 5000);
                if (Level > .11)
                {
                    spoken++;
                    quiet = 0;
                }
                else
                    quiet++;
                Check(waveInAddBuffer(input, p, size));
                index = (index + 1) % buffers.Count;
                if (auto && spoken == 0 && audio.Length > 16000)
                {
                    var bytes = audio.ToArray();
                    audio.SetLength(0);
                    audio.Write(bytes, bytes.Length - 6400, 6400);
                }

                if (auto && quiet >= 19 && spoken >= 4 || audio.Length >= 960000)
                    return true;
            }

            return false;
        }

        public byte[] Finish()
        {
            Poll(false);
            Dispose();
            return audio.Length < 4000 || spoken < 2 ? null : Wav(audio.ToArray());
        }

        public void Dispose()
        {
            if (!Active)
                return;
            waveInReset(input);
            foreach (var p in buffers)
            {
                waveInUnprepareHeader(input, p, size);
                Free(p);
            }

            buffers.Clear();
            waveInClose(input);
            input = IntPtr.Zero;
            Level = 0;
        }

        public static byte[] SystemVoice(string text, string voice)
        {
            using var s = new SpeechSynthesizer();
            if (voice != "")
                s.SelectVoice(voice);
            using var ms = new MemoryStream();
            s.SetOutputToWaveStream(ms);
            s.Speak(text);
            s.SetOutputToNull();
            return ms.ToArray();
        }

        public static async Task Play(byte[] wav, int id, CancellationToken ct)
        {
            int offset = 12, len = 0;
            for (; offset + 8 < wav.Length;)
            {
                len = BitConverter.ToInt32(wav, offset + 4);
                offset += 8;
                if (BitConverter.ToInt32(wav, offset - 8) == 0x61746164)
                    break;
                offset += len + (len & 1);
            }

            if (len <= 0 || offset + len > wav.Length || BitConverter.ToInt16(wav, 22) != 1 || BitConverter.ToInt16(wav, 34) != 16)
                throw new Exception("Unsupported speech audio.");
            var fmt = new Format(BitConverter.ToInt32(wav, 24));
            ct.ThrowIfCancellationRequested();
            Check(waveOutOpen(out var output, id, ref fmt, IntPtr.Zero, IntPtr.Zero, 0));
            var p = Buffer(len);
            try
            {
                Marshal.Copy(wav, offset, Read(p).data, len);
                Check(waveOutPrepareHeader(output, p, size));
                ct.ThrowIfCancellationRequested();
                Check(waveOutWrite(output, p, size));
                using var reg = ct.Register(() => waveOutReset(output));
                while ((Read(p).flags & 1) == 0)
                    await Task.Delay(15, ct);
            }
            finally
            {
                waveOutReset(output);
                waveOutUnprepareHeader(output, p, size);
                Free(p);
                waveOutClose(output);
            }
        }
    }
}
