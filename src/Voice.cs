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
        public readonly Duplex Stream = new Duplex();
        int index;
        public double Level => Stream.Level;
        public bool Active => input != IntPtr.Zero;

        public void Start(int id)
        {
            Dispose();
            var f = new Format(16000);
            Check(waveInOpen(out input, id, ref f, IntPtr.Zero, IntPtr.Zero, 0));
            index = 0;
            Stream.Reset();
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
                Check(waveInAddBuffer(input, p, size));
                index = (index + 1) % buffers.Count;
                if (Stream.Push(data, auto)) return true;
            }
            return false;
        }

        public byte[] Finish(bool continuous)
        {
            if (!continuous) Poll(false);
            var wav = Stream.Take();
            if (!continuous) Dispose();
            return wav;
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
            Stream.Reset();
        }

        public static byte[] SystemVoice(string text, string voice)
        {
            using var s = new SpeechSynthesizer();
            var selected = s.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Gender == VoiceGender.Female)
                .Select(v => v.VoiceInfo.Name).OrderByDescending(n => n == voice ? 2 : n.Contains("Hazel") ? 1 : 0).FirstOrDefault();
            if (selected == null) throw new InvalidOperationException("No female Windows voice installed. Select LFM3 in Voice settings.");
            s.SelectVoice(selected);
            using var ms = new MemoryStream();
            s.SetOutputToWaveStream(ms);
            s.Speak(text);
            s.SetOutputToNull();
            return ms.ToArray();
        }

        // Keep a bounded queue of 100 ms packets. Closing a turn resets the actual device.
        public static async Task PlayStream(Stream stream, int id, CancellationToken ct, Action first, bool silent)
        {
            var queue = new Queue<IntPtr>();
            var fmt = new Format(24000);
            var bytes = new byte[4800];
            Check(waveOutOpen(out var output, id, ref fmt, IntPtr.Zero, IntPtr.Zero, 0));
            Playback reference = null;
            void Release()
            {
                var item = queue.Dequeue();
                waveOutUnprepareHeader(output, item, size);
                Free(item);
            }
            try
            {
                using var reg = ct.Register(() => waveOutReset(output));
                bool end = false;
                while (!end)
                {
                    int n = 0;
                    while (n < bytes.Length)
                    {
                        int read = await stream.ReadAsync(bytes, n, bytes.Length-n, ct);
                        if (read == 0) { end = true; break; }
                        n += read;
                    }
                    if (n == 0) break;
                    if (n % 2 != 0) throw new InvalidDataException("Incomplete speech sample.");
                    while (queue.Count >= 5 && (Read(queue.Peek()).flags & 1) == 0) await Task.Delay(8, ct);
                    while (queue.Count > 0 && (Read(queue.Peek()).flags & 1) != 0) Release();
                    ct.ThrowIfCancellationRequested();
                    if (silent) Array.Clear(bytes, 0, n);
                    var item = Buffer(n);
                    queue.Enqueue(item);
                    Marshal.Copy(bytes, 0, Read(item).data, n);
                    Check(waveOutPrepareHeader(output, item, size));
                    if (reference == null) reference = new Playback();
                    reference.Append(bytes, n);
                    Check(waveOutWrite(output, item, size));
                    first?.Invoke();
                    first = null;
                }
                if (reference == null) throw new InvalidDataException("No speech returned.");
                while (queue.Count > 0)
                {
                    if ((Read(queue.Peek()).flags & 1) != 0) Release();
                    else await Task.Delay(10,ct);
                }
            }
            finally
            {
                reference?.Dispose();
                waveOutReset(output);
                while (queue.Count > 0) Release();
                waveOutClose(output);
            }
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
                using var reference = new Playback(wav, offset, len, BitConverter.ToInt32(wav, 24));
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
