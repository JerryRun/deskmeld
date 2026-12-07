using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using EasyWindowsTerminalControl.Internals;

// Pass the complete STARTUPINFOEX to CreateProcessW. Keep an owned process handle so even
// very short-lived children can be waited on, without looking them up again by process ID.
internal sealed class TerminalProcessFactory : IProcessFactory
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size; public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharacterWidth, CharacterHeight, FillAttribute, Flags;
        public short ShowWindow, ReservedSize; public IntPtr ReservedData, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)] private struct StartupInfoEx { public StartupInfo Info; public IntPtr Attributes; }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    [StructLayout(LayoutKind.Sequential)] private struct BasicLimits
    {
        public long ProcessTime, JobTime; public uint Flags; public UIntPtr MinWorkingSet, MaxWorkingSet; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes; }
    [StructLayout(LayoutKind.Sequential)] private struct ExtendedLimits
    {
        public BasicLimits Basic; public IoCounters Io; public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, UIntPtr attribute, IntPtr value, UIntPtr size, IntPtr previous, IntPtr returned);
    [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CreateProcessW(string application, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string directory, ref StartupInfoEx startup, out ProcessInfo process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateJobObject(IntPtr security, string name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool TerminateJobObject(IntPtr job, uint code);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, uint code);

    public IProcess Start(string command, UIntPtr attributes, PseudoConsole console, string workingDirectory = null)
    {
        IntPtr size = IntPtr.Zero; InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        if (size == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        IntPtr list = Marshal.AllocHGlobal(size); bool initialized = false;
        IntPtr job = IntPtr.Zero; var info = new ProcessInfo();
        try
        {
            if (!InitializeProcThreadAttributeList(list, 1, 0, ref size)) throw new Win32Exception(Marshal.GetLastWin32Error());
            initialized = true;
            if (!UpdateProcThreadAttribute(list, 0, attributes, console.GetDangerousHandle, new UIntPtr((uint)IntPtr.Size), IntPtr.Zero, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
            job = CreateJobObject(IntPtr.Zero, null); if (job == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            var limits = new ExtendedLimits(); limits.Basic.Flags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(ExtendedLimits)))) throw new Win32Exception(Marshal.GetLastWin32Error());
            // Null standard handles prevent inheritance of a parent console or redirected pipes.
            var startup = new StartupInfoEx { Info = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfoEx)), Flags = 0x100 }, Attributes = list };
            if (!CreateProcessW(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, 0x00080004, IntPtr.Zero, workingDirectory, ref startup, out info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!AssignProcessToJobObject(job, info.Process)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (ResumeThread(info.Thread) == UInt32.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(info.Thread); info.Thread = IntPtr.Zero;
            var result = new OwnedProcess(info.Process, job); info.Process = job = IntPtr.Zero; return result;
        }
        finally
        {
            if (info.Process != IntPtr.Zero) { TerminateProcess(info.Process, 1); CloseHandle(info.Process); }
            if (info.Thread != IntPtr.Zero) CloseHandle(info.Thread);
            if (job != IntPtr.Zero) CloseHandle(job);
            if (initialized) DeleteProcThreadAttributeList(list); Marshal.FreeHGlobal(list);
        }
    }
    private sealed class OwnedProcess : IProcess
    {
        private readonly object gate = new object();
        private IntPtr process, job;
        public OwnedProcess(IntPtr child, IntPtr group) { process = child; job = group; }
        public bool HasExited { get { lock (gate) return process == IntPtr.Zero || WaitForSingleObject(process, 0) == 0; } }
        public void WaitForExit()
        {
            IntPtr handle; lock (gate) handle = process;
            if (handle != IntPtr.Zero) WaitForSingleObject(handle, UInt32.MaxValue);
        }
        public void Kill(bool EntireProcessTree = false) { lock (gate) { if (job != IntPtr.Zero) TerminateJobObject(job, 1); } }
        public void Dispose()
        {
            lock (gate)
            {
                if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; }
                if (process != IntPtr.Zero) { CloseHandle(process); process = IntPtr.Zero; }
            }
        }
    }
}
