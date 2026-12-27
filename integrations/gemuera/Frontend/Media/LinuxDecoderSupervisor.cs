#nullable enable
using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace EraTW.Next.GEmuera;

// The editor and the player can use the same Linux process owner. Only
// launch known system Python, with no site packages, PYTHONPATH or shell.
// Stdin is a lifetime pipe, never forwarded to the media tool.
internal static class LinuxDecoderSupervisor
{
    private const string Python = "/usr/bin/python3";
    internal const string Setsid = "/usr/bin/setsid";
    internal static bool Supported => CanExecute(Python);
    internal static bool CanExecute(string path) =>
        OperatingSystem.IsLinux() && File.Exists(path) && Access(path, 1) == 0; // X_OK, including noexec mounts

    [DllImport("libc", EntryPoint = "access")]
    private static extern int Access(string path, int mode);

    internal static ProcessStartInfo Request(string executable)
    {
        var info = new ProcessStartInfo(Python);
        foreach (string arg in new[] { "-I", "-S", "-c", Watch, executable }) info.ArgumentList.Add(arg);
        return info;
    }

    internal static int ReadIdentity(Stream pipe)
    {
        byte[] header = new byte[4];
        pipe.ReadExactlyAsync(header).AsTask().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        int pid = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (pid <= 1) throw new InvalidDataException("Missing decoder group identity.");
        return pid;
    }

    // Only the supervisor signals a numeric process group. The host can
    // retain a verified group pidfd if this supervisor dies unexpectedly. It
    // retains the leader (WNOWAIT) until after signalling, even on natural
    // exit, so the number cannot have been recycled by the kernel.
    private const string Watch = """
        import ctypes, os, select, signal, sys
        # A terminal hangup can target the entire host group. Detach before
        # forking so the owner survives long enough to observe pipe closure.
        os.setsid()
        libc = ctypes.CDLL(None)
        if libc.prctl(36, 1, 0, 0, 0) != 0:  # PR_SET_CHILD_SUBREAPER
            sys.exit(125)
        poll = select.poll()
        poll.register(0, select.POLLIN | select.POLLHUP)
        if poll.poll(0):
            sys.exit(0)
        owner = os.getpid()
        pid = os.fork()
        if not pid:
            try:
                # If the supervisor itself dies, stop the direct decoder.
                # Check ppid after prctl to cover death between fork and arm.
                if libc.prctl(1, signal.SIGKILL, 0, 0, 0) != 0 or os.getppid() != owner:
                    os._exit(125)  # PR_SET_PDEATHSIG
                os.setsid()
                os.dup2(os.open(os.devnull, os.O_RDONLY), 0)
                os.write(1, os.getpid().to_bytes(4, "little"))
                signal.signal(signal.SIGPIPE, signal.SIG_DFL)
                os.execv(sys.argv[1], sys.argv[1:])
            finally:
                os._exit(127)
        os.close(1)
        os.close(2)
        try:
            try:
                poll.register(os.pidfd_open(pid), select.POLLIN)
                poll.poll()
            except (AttributeError, OSError):
                while not poll.poll(50):
                    if os.waitid(os.P_PID, pid, os.WEXITED | os.WNOHANG | os.WNOWAIT):
                        break
        finally:
            # The lifetime pipe may close before setsid has run.
            for target in (pid, -pid):
                try:
                    os.kill(target, signal.SIGKILL)
                except ProcessLookupError:
                    pass
            _, status = os.waitpid(pid, 0)
            try:
                while True:
                    os.wait()
            except ChildProcessError:
                pass
        # waitstatus_to_exitcode, like pidfd_open, requires Python 3.9.
        os._exit(os.WEXITSTATUS(status) if os.WIFEXITED(status) else 128 + os.WTERMSIG(status))
        """;
}
