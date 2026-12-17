using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Lunalo
{
    // Close all inference children if Windows terminates the desktop process.
    sealed class Lifetime : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Limits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr MinWorkingSet, MaxWorkingSet;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
            public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeFileHandle CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(SafeFileHandle handle, int key, ref Limits data, int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
        readonly SafeFileHandle job = CreateJobObject(IntPtr.Zero, null);
        public Lifetime()
        {
            var limits = new Limits
            {
                Flags = 0x2000
            };
            if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(Limits))))
                throw new System.ComponentModel.Win32Exception();
        }

        public void Attach(Process p)
        {
            if (!AssignProcessToJobObject(job, p.Handle))
            {
                var error = new System.ComponentModel.Win32Exception();
                if (!p.HasExited)
                    p.Kill();
                throw error;
            }
        }

        public void Dispose() => job.Dispose();
    }
}
