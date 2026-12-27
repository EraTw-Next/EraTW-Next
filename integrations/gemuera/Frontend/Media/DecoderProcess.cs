#nullable enable
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace EraTW.Next.GEmuera;

internal sealed class DecoderProcess : IDisposable
{
    private readonly Process? _child;
    private readonly LinuxDecoderGroup? _group;
    internal bool HasGroupHandle => _group != null;
    private readonly SafeFileHandle? _job;
    private sealed class ProcessExit : WaitHandle
    {
        public ProcessExit(nint process) => SafeWaitHandle = new SafeWaitHandle(process, ownsHandle: true);
    }
    private readonly ProcessExit? _handle;
    private readonly RegisteredWaitHandle? _exitWatch;
    private int _disposed;
    internal int? SupervisorId { get; }

    public int Id { get; }
    public Stream Output { get; }
    public Stream Error { get; }

    private DecoderProcess(Process child, Stream output, Stream error, int? decoderId, bool isolate)
    {
        _child = child;
        Id = decoderId ?? child.Id;
        SupervisorId = decoderId.HasValue ? child.Id : null;
        Output = output;
        Error = error;
        if (isolate || decoderId.HasValue) _group = LinuxDecoderGroup.Attach(child, decoderId);
    }

    private DecoderProcess(SafeFileHandle job, ProcessInfo info, Stream output, Stream error)
    {
        _job = job;
        _handle = new ProcessExit(info.Process);
        // A helper may inherit stdout and outlive the decoder. Close its job
        // on leader exit so readers see buffered bytes and EOF before Dispose.
        // Keep the process handle for WaitForExit and the original exit code.
        try
        {
            _exitWatch = ThreadPool.RegisterWaitForSingleObject(_handle,
                static (state, _) => ((SafeFileHandle)state!).Dispose(), job, Timeout.Infinite, executeOnlyOnce: true);
        }
        catch
        {
            _handle.Dispose();
            throw;
        }
        Id = info.ProcessId;
        Output = output;
        Error = error;
    }

    public static DecoderProcess Start(string executable, params string[] arguments) =>
        StartCore(executable, arguments, allowSupervisor: true);

    internal static DecoderProcess StartCore(string executable, string[] arguments, bool allowSupervisor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        if (OperatingSystem.IsWindows()) return StartWindows(executable, arguments);

        bool local = Path.IsPathFullyQualified(executable) && File.Exists(executable);
        bool supervise = allowSupervisor && local && LinuxDecoderSupervisor.Supported;
        const string setsid = LinuxDecoderSupervisor.Setsid;
        bool isolate = !supervise && local && LinuxDecoderSupervisor.CanExecute(setsid);
        var request = supervise ? LinuxDecoderSupervisor.Request(executable) :
            new ProcessStartInfo(isolate ? setsid : executable);
        request.UseShellExecute = false;
        request.CreateNoWindow = true;
        request.RedirectStandardInput = request.RedirectStandardOutput = request.RedirectStandardError = true;
        if (isolate)
        {
            request.ArgumentList.Add("--");
            request.ArgumentList.Add(executable);
        }
        foreach (string arg in arguments) request.ArgumentList.Add(arg);
        return AttachChild(Process.Start(request)!, supervise, isolate);
    }

    internal static DecoderProcess AttachChild(Process child, bool supervise, bool isolate)
    {
        Stream? output = null, error = null;
        try
        {
            output = child.StandardOutput.BaseStream;
            error = child.StandardError.BaseStream;
            int? decoderId = supervise ? LinuxDecoderSupervisor.ReadIdentity(output) : null;
            if (!supervise) child.StandardInput.Close();
            return new DecoderProcess(child, output, error, decoderId, isolate);
        }
        catch
        {
            // Process.Dispose leaves synchronous redirected readers to their caller.
            try { Stop(child, supervise, failedHandshake: supervise); }
            finally
            {
                output?.Dispose();
                error?.Dispose();
            }
            throw;
        }
    }

    public bool WaitForExit(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(milliseconds, -1);
        if (_child != null) return _child.WaitForExit(milliseconds);
        return WaitForSingleObject(_handle!.SafeWaitHandle, milliseconds) switch
        {
            0 => true,
            258 => false, // WAIT_TIMEOUT
            _ => throw new Win32Exception()
        };
    }

    public int ExitCode
    {
        get
        {
            if (_child != null) return _child.ExitCode;
            if (!WaitForExit(0)) throw new InvalidOperationException("Decoder is still running.");
            if (!GetExitCodeProcess(_handle!.SafeWaitHandle, out int code)) throw new Win32Exception();
            return code;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        // Release writers first. A worker may be blocked in either synchronous pipe read.
        try
        {
            _exitWatch?.Unregister(null);
            _job?.Dispose();
            // Closing the job requests termination. Give Windows a bounded chance to
            // release the source handle before the user reopens or replaces the clip.
            if (_handle != null)
            {
                WaitForSingleObject(_handle.SafeWaitHandle, 50);
                _handle.Dispose();
            }
            if (_child != null) Stop(_child, SupervisorId.HasValue, _group);
        }
        finally
        {
            _group?.Dispose();
            Output.Dispose();
            Error.Dispose();
        }
    }

    private static void Stop(Process child, bool supervised, LinuxDecoderGroup? group = null,
        bool failedHandshake = false)
    {
        try
        {
            if (supervised)
            {
                try
                {
                    child.StandardInput.Close();
                    if (!child.WaitForExit(50) && failedHandshake)
                    {
                        // No group identity was accepted. Terminate only the
                        // process tree we started, never a PID from the header.
                        child.Kill(entireProcessTree: true);
                        child.WaitForExit(500);
                    }
                }
                finally
                {
                    // A stalled supervisor cannot act on EOF. The pidfd still identifies our group.
                    group?.Stop();
                }
                return;
            }
            if (group?.Stop() == true)
            {
                child.WaitForExit(50);
                return;
            }
            if (child.HasExited) return;
            // Avoid a /proc traversal race with a helper fork. Fall back for
            // early cancellation, hosts without setsid, and other Unix systems.
            const int SigKill = 9;
            if (!OperatingSystem.IsLinux() || child.Id <= 1 || GetProcessGroup(child.Id) != child.Id ||
                Signal(-child.Id, SigKill) != 0)
                child.Kill(entireProcessTree: true);
            child.WaitForExit(50);
        }
        catch (InvalidOperationException) { } // Exited between HasExited and Kill.
        finally { child.Dispose(); }
    }

    [DllImport("libc", EntryPoint = "getpgid")]
    private static extern int GetProcessGroup(int pid);
    [DllImport("libc", EntryPoint = "kill")]
    private static extern int Signal(int pid, int signal);

    private static DecoderProcess StartWindows(string executable, string[] arguments)
    {
        var command = BuildCommandLine(executable, arguments);
        var job = CreateJobObjectW(0, 0);
        if (job.IsInvalid) throw new Win32Exception();
        AnonymousPipeServerStream? output = null, error = null;
        try
        {
            const int JobObjectExtendedLimitInformation = 9;
            const uint KillOnJobClose = 0x2000;
            var limits = new JobLimits { Flags = KillOnJobClose };
            if (!SetInformationJobObject(job, JobObjectExtendedLimitInformation, ref limits, Marshal.SizeOf<JobLimits>()))
                throw new Win32Exception();

            using var input = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
            // A 4K RGBA frame is ~32 MiB. Tiny default pipe buffers stall both
            // FFmpeg outputs on Windows even with an idle decoder and GPU.
            output = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable, 256 * 1024);
            error = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            // Close all local copies of the client ends immediately after CreateProcess, even on failure.
            using var stdin = input.ClientSafePipeHandle;
            using var stdout = output.ClientSafePipeHandle;
            using var stderr = error.ClientSafePipeHandle;
            var startup = new StartupInfoEx
            {
                Size = Marshal.SizeOf<StartupInfoEx>(), Flags = 0x100, // STARTF_USESTDHANDLES
                Input = stdin.DangerousGetHandle(), Output = stdout.DangerousGetHandle(),
                Error = stderr.DangerousGetHandle()
            };
            var info = Launch(command, job, ref startup);
            using var thread = new SafeWaitHandle(info.Thread, ownsHandle: true);
            return new DecoderProcess(job, info, output, error);
        }
        catch
        {
            job.Dispose();
            output?.Dispose();
            error?.Dispose();
            throw;
        }
    }

    // Associate the job at creation, before the decoder can spawn anything or the host can die.
    // Only the three pipe ends are inherited, even when other media streams start concurrently.
    private static ProcessInfo Launch(StringBuilder command, SafeFileHandle job, ref StartupInfoEx startup)
    {
        const int HandleList = 0x20002, JobList = 0x2000D;
        const int ExtendedStartupInfoPresent = 0x80000, CreateNoWindow = 0x8000000;
        nuint size = 0;
        InitializeProcThreadAttributeList(0, 2, 0, ref size);
        if (size == 0) throw new Win32Exception();

        // Attribute values must outlive the list. Store both arrays directly after its buffer.
        int bytes = checked((int)size);
        nint list = Marshal.AllocHGlobal(checked(bytes + 4 * IntPtr.Size));
        try
        {
            if (!InitializeProcThreadAttributeList(list, 2, 0, ref size)) throw new Win32Exception();
            try
            {
                startup.Attributes = list;
                nint pipes = list + bytes, jobs = pipes + 3 * IntPtr.Size;
                Marshal.WriteIntPtr(pipes, startup.Input);
                Marshal.WriteIntPtr(pipes, IntPtr.Size, startup.Output);
                Marshal.WriteIntPtr(pipes, 2 * IntPtr.Size, startup.Error);
                Marshal.WriteIntPtr(jobs, job.DangerousGetHandle());
                if (!UpdateProcThreadAttribute(list, 0, HandleList, pipes, 3 * IntPtr.Size, 0, 0) ||
                    !UpdateProcThreadAttribute(list, 0, JobList, jobs, IntPtr.Size, 0, 0) ||
                    !CreateProcessW(0, command, 0, 0, true, ExtendedStartupInfoPresent | CreateNoWindow,
                        0, 0, ref startup, out var info))
                    throw new Win32Exception();
                return info;
            }
            finally { DeleteProcThreadAttributeList(list); }
        }
        finally { Marshal.FreeHGlobal(list); }
    }

    // Quote each argv element per the Windows C runtime, including empty args and trailing backslashes.
    private static StringBuilder BuildCommandLine(string executable, string[] arguments)
    {
        if (executable.Contains('"') || executable.Contains('\0')) throw new ArgumentException(nameof(executable));
        var command = new StringBuilder().Append('"').Append(executable).Append('"');
        foreach (string arg in arguments)
        {
            command.Append(" \"");
            int slashes = 0;
            foreach (char c in arg)
            {
                if (c == '\0') throw new ArgumentException(nameof(arguments));
                if (c == '\\') { slashes++; continue; }
                command.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
                slashes = 0;
            }
            command.Append('\\', slashes * 2).Append('"');
        }
        return command;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinimumSet, MaximumSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public uint X, Y, Width, Height, XChars, YChars, Fill, Flags;
        public ushort Show, ReservedSize;
        public nint ReservedData, Input, Output, Error, Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int type, ref JobLimits limits, int size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nuint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint list, int flags, nint attribute, nint value,
        nint size, nint previous, nint returned);
    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateProcessW(nint application, StringBuilder command, nint processAttributes,
        nint threadAttributes, bool inherit, int flags, nint environment, nint directory,
        ref StartupInfoEx startup, out ProcessInfo info);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int WaitForSingleObject(SafeWaitHandle handle, int milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeWaitHandle handle, out int exitCode);
}
