#nullable enable
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EraTW.Next.GEmuera;

// Linux 6.9+ can address a process group through its original leader's
// pidfd, even after .NET has reaped the leader. Never reuse a numeric
// group ID after exit. Older systems retain the live-leader fallback.
internal sealed class LinuxDecoderGroup : IDisposable
{
    private const uint ProcessGroup = 4;
    private readonly SafeFileHandle _pidfd;

    private LinuxDecoderGroup(SafeFileHandle pidfd) => _pidfd = pidfd;

    internal static LinuxDecoderGroup? Attach(Process leader)
    {
        if (!OperatingSystem.IsLinux() || leader.Id <= 1) return null;
        SafeFileHandle? fd = null;
        try
        {
            int raw = Open(leader.Id, 0);
            if (raw < 0) return null;
            fd = new SafeFileHandle((IntPtr)raw, ownsHandle: true);
            // Verify this descriptor still denotes our child without reaping it.
            // setsid may not have run yet, so a missing group is expected.
            const int PidFd = 3, Exited = 4, NoHang = 1, NoWait = 0x1000000, NoGroup = 3;
            if (WaitId(PidFd, raw, out _, Exited | NoHang | NoWait) != 0 ||
                Send(fd, 0, IntPtr.Zero, ProcessGroup) != 0 && Marshal.GetLastPInvokeError() != NoGroup)
                return null;
            var group = new LinuxDecoderGroup(fd);
            leader.Exited += group.OnExit;
            leader.EnableRaisingEvents = true;
            fd = null;
            return group;
        }
        catch (EntryPointNotFoundException) { return null; }
        finally { fd?.Dispose(); }
    }

    private void OnExit(object? sender, EventArgs args) => Stop();

    internal bool Stop()
    {
        try { return Send(_pidfd, 9, IntPtr.Zero, ProcessGroup) == 0; }
        catch (ObjectDisposedException) { return false; } // Concurrent exit and disposal.
    }

    public void Dispose() => _pidfd.Dispose();

    [StructLayout(LayoutKind.Sequential, Size = 128)]
    private struct SignalInfo { }
    [DllImport("libc", EntryPoint = "waitid")]
    private static extern int WaitId(int kind, int id, out SignalInfo info, int flags);
    [DllImport("libc", EntryPoint = "pidfd_open")]
    private static extern int Open(int pid, uint flags);
    [DllImport("libc", EntryPoint = "pidfd_send_signal", SetLastError = true)]
    private static extern int Send(SafeFileHandle fd, int signal, IntPtr info, uint flags);
}
