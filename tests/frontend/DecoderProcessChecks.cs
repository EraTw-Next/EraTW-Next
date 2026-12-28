using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using EraTW.Next.GEmuera;

internal static class DecoderProcessChecks
{
    private const string TestHost = "ERATW_DECODER_TEST_HOST";
    private const string TrickyArgument = "\u97f3 \u753b \\\"end\\";
    private static readonly string Executable = Environment.ProcessPath!;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // Support both a self-contained apphost and "dotnet checks.dll".
    private static string[] Arguments(params string[] args) =>
        Path.GetFileNameWithoutExtension(Executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? [Assembly.GetEntryAssembly()!.Location, .. args] : args;

    private static Process Spawn(string role, bool redirectAll = false, bool inheritOutput = false)
    {
        var info = new ProcessStartInfo(Executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = !inheritOutput,
            RedirectStandardInput = redirectAll || inheritOutput, RedirectStandardError = redirectAll
        };
        info.Environment[TestHost] = "1";
        foreach (var argument in Arguments(role)) info.ArgumentList.Add(argument);
        return Process.Start(info)!;
    }

    public static void Run()
    {
        if (Environment.GetEnvironmentVariable(TestHost) == "1")
        {
            RunChild(Environment.GetCommandLineArgs());
            Environment.Exit(0);
        }

        using var host = Spawn("host");
        try
        {
            string? ready = ReadLine(host.StandardOutput);
            if (!OperatingSystem.IsWindows())
            {
                Check(ready == "ok" && host.WaitForExit(3000) && host.ExitCode == 0, "Decoder process checks failed.");
                return;
            }

            Check(ready != null, "Decoder test host exited before creating its tree.");
            string[] ids = ready!.Split(' ');
            using var decoder = Process.GetProcessById(int.Parse(ids[0]));
            using var descendant = Process.GetProcessById(int.Parse(ids[1]));
            try
            {
                Check(!decoder.HasExited && !descendant.HasExited, "Test tree exited early.");
                host.Kill(); // Deliberately leave its entire child tree to JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
                Check(host.WaitForExit(3000) && decoder.WaitForExit(3000) && descendant.WaitForExit(3000),
                    "Decoder or descendant survived abrupt host termination.");
            }
            finally
            {
                StopTestProcess(descendant);
                StopTestProcess(decoder);
            }
        }
        finally { StopTestProcess(host); }
    }

    private static void CheckFailedHandshake()
    {
        using var child = Spawn("no-header", redirectAll: true);
        using var output = child.StandardOutput.BaseStream;
        using var error = child.StandardError.BaseStream;
        try
        {
            using var unexpected = DecoderProcess.AttachChild(child, supervise: true, isolate: false);
            throw new InvalidOperationException("Missing supervisor identity accepted.");
        }
        catch (EndOfStreamException)
        {
            foreach (var pipe in new[] { output, error })
            {
                try { pipe.ReadByte(); }
                catch (ObjectDisposedException) { continue; }
                throw new InvalidOperationException("Failed handshake retained decoder pipe.");
            }
        }
    }

    private static void CheckRejectedSupervisor()
    {
        using var child = Spawn("invalid-header", redirectAll: true);
        using var witness = Process.GetProcessById(child.Id);
        try
        {
            using var unexpected = DecoderProcess.AttachChild(child, supervise: true, isolate: false);
            throw new InvalidOperationException("Invalid supervisor identity accepted.");
        }
        catch (InvalidDataException)
        {
            Check(witness.WaitForExit(1500), "Rejected supervisor survived the failed handshake.");
        }
        finally { StopTestProcess(witness); }
    }

    private static void RunChild(string[] args)
    {
        switch (args[1])
        {
            case "pipes":
                Check(args.Length == 4 && args[2] == TrickyArgument && args[3] == "", "Argument corruption.");
                Check(Console.OpenStandardInput().ReadByte() == -1, "Decoder stdin must be closed.");
                Console.OpenStandardOutput().Write([0, 255, 13, 10]);
                Console.OpenStandardError().Write([254, 0, 10, 13]);
                Environment.Exit(23);
                break;
            case "noisy-probe":
                Console.OpenStandardError().Write(new byte[2 * 1024 * 1024]);
                Console.Write("""{"streams":[{"codec_type":"video","width":16,"height":16}],"format":{"format_name":"gif"}}""");
                return;
            case "no-header": return;
            case "invalid-header":
                Console.OpenStandardOutput().Write(new byte[4]);
                // A failed starter may ignore the lifetime pipe entirely.
                Thread.Sleep(30000);
                return;
            case "sleep":
                Thread.Sleep(30000);
                break;
            case "abandon":
            case "abandon-paused":
                using (var tree = args[1] == "abandon-paused" ? PausableTree() :
                    DecoderProcess.Start(Executable, Arguments("tree")))
                using (var reader = new StreamReader(tree.Output))
                {
                    string? leafPid = ReadLine(reader);
                    if (args[1] == "abandon-paused") PauseSupervisor(tree.SupervisorId!.Value);
                    Console.WriteLine($"{tree.SupervisorId} {tree.Id} {leafPid}");
                    Thread.Sleep(30000);
                }
                break;
            case "inherited-pipe":
                using (var helper = Spawn("sleep", inheritOutput: true))
                {
                    Console.WriteLine(helper.Id);
                    Console.Write("complete");
                    Console.Out.Flush();
                    Environment.Exit(17);
                }
                break;
            case "leave":
            case "tree":
                using (var leaf = Spawn("sleep"))
                {
                    Console.WriteLine(leaf.Id);
                    if (args[1] == "leave") Environment.Exit(17);
                    Thread.Sleep(30000);
                }
                break;
            case "host":
                CheckMissing();
                CheckPipes();
                CheckProbeDiagnostics();
                CheckDispose();
                if (OperatingSystem.IsWindows() || LinuxDecoderSupervisor.Supported) CheckInheritedPipe();
                if (OperatingSystem.IsLinux())
                {
                    CheckFailedHandshake();
                    CheckRejectedSupervisor();
                    CheckHelperPermissions();
                    if (LinuxDecoderSupervisor.Supported || LinuxDecoderSupervisor.CanExecute(LinuxDecoderSupervisor.Setsid))
                        CheckLinuxGroup();
                }
                if (!OperatingSystem.IsWindows()) { Console.WriteLine("ok"); return; }
                using (var tree = DecoderProcess.Start(Executable, Arguments("tree")))
                using (var reader = new StreamReader(tree.Output))
                {
                    Console.WriteLine($"{tree.Id} {ReadLine(reader)}");
                    Thread.Sleep(30000);
                }
                break;
            default: throw new InvalidOperationException("Unknown decoder test role.");
        }
    }

    [DllImport("libc", EntryPoint = "getpgid")]
    private static extern int GetProcessGroup(int pid);
    [DllImport("libc", EntryPoint = "prctl", SetLastError = true)]
    private static extern int SetProcessOption(int option, nuint value, nuint a, nuint b, nuint c);
    [DllImport("libc", EntryPoint = "waitpid")]
    private static extern int WaitChild(int pid, out int status, int options);

    private static void CheckHelperPermissions()
    {
        if (!OperatingSystem.IsLinux()) return;
        string file = Path.GetTempFileName();
        try
        {
            File.SetUnixFileMode(file, UnixFileMode.UserRead);
            Check(!LinuxDecoderSupervisor.CanExecute(file), "Read-only helper was selected for launch.");
            Check(LinuxDecoderSupervisor.CanExecute(Executable), "Test host lost execute permission.");
        }
        finally { File.Delete(file); }
        Check(!LinuxDecoderSupervisor.CanExecute(file), "Missing helper was selected for launch.");
    }

    private static void CheckLinuxGroup()
    {
        // Only the disposable test host adopts grandchildren. Reap the leaf
        // here even in containers whose PID 1 never waits for orphans.
        const int SetChildSubreaper = 36, NoHang = 1;
        if (SetProcessOption(SetChildSubreaper, 1, 0, 0, 0) != 0) throw new Win32Exception();
        if (LinuxDecoderSupervisor.CanExecute(LinuxDecoderSupervisor.Setsid))
        {
            CheckSetsidExit(leaderExits: true);
            CheckSetsidExit(leaderExits: false);
        }
        using var tree = DecoderProcess.Start(Executable, Arguments("tree"));
        using var reader = new StreamReader(tree.Output);
        int leaf = int.Parse(ReadLine(reader)!);
        Check(tree.Id != GetProcessGroup(Environment.ProcessId) && GetProcessGroup(tree.Id) == tree.Id &&
            GetProcessGroup(leaf) == tree.Id, "Decoder tree inherited the Linux host group.");
        if (LinuxDecoderSupervisor.Supported)
            Check(tree.SupervisorId is int owner && GetProcessGroup(owner) == owner &&
                owner != GetProcessGroup(Environment.ProcessId) && owner != tree.Id,
                "Linux supervisor must survive loss of the host process group.");
        tree.Dispose();
        if (LinuxDecoderSupervisor.Supported)
        {
            Check(SpinWait.SpinUntil(() => !Directory.Exists($"/proc/{leaf}"), 3000),
                "Supervisor failed to reap the leaf on dispose.");
            using var early = DecoderProcess.Start(Executable, Arguments("leave"));
            using var pipe = new StreamReader(early.Output);
            int abandoned = int.Parse(ReadLine(pipe)!);
            Check(early.WaitForExit(3000) && early.ExitCode == 17 && !Directory.Exists($"/proc/{abandoned}"),
                "Leader exit lost status or left an orphan.");
            using (var decoder = DecoderProcess.Start(Executable, Arguments("sleep")))
            using (var supervisor = Process.GetProcessById(decoder.SupervisorId!.Value))
            {
                supervisor.Kill();
                int result = 0;
                Check(decoder.WaitForExit(3000) &&
                    SpinWait.SpinUntil(() => WaitChild(decoder.Id, out result, NoHang) == decoder.Id, 3000) &&
                    (result & 127) == 9, "Direct decoder survived loss of its Linux supervisor.");
            }
            CheckInheritedPipe(polling: true);
            using (var polling = PollingTree("tree"))
            using (var output = new StreamReader(polling.Output))
            {
                int helper = int.Parse(ReadLine(output)!);
                polling.Dispose();
                Check(SpinWait.SpinUntil(() => !Directory.Exists($"/proc/{helper}"), 3000),
                    "Polling supervisor failed to reap the helper on dispose.");
            }
            CheckSupervisorTreeExit();
            CheckPausedSupervisor();
            foreach (string role in new[] { "abandon", "abandon-paused" })
            {
                using var host = Spawn(role);
                try
                {
                    var ids = Array.ConvertAll(ReadLine(host.StandardOutput)!.Split(' '), int.Parse);
                    Check(ids.Length == 3 && GetProcessGroup(ids[2]) == ids[1], "Invalid supervised group.");
                    if (role == "abandon-paused")
                        Check(State(ids[0]) == 'T', "Supervisor resumed before host loss.");
                    host.Kill();
                    Check(host.WaitForExit(3000) &&
                        SpinWait.SpinUntil(() => WaitChild(ids[0], out _, NoHang) == ids[0], 3000) &&
                        !Directory.Exists($"/proc/{ids[1]}") && !Directory.Exists($"/proc/{ids[2]}"),
                        "Decoder tree survived abrupt Linux host termination.");
                }
                finally { StopTestProcess(host); }
            }
            return;
        }
        int status = 0;
        Check(SpinWait.SpinUntil(() => WaitChild(leaf, out status, NoHang) == leaf, 3000) &&
            (status & 127) == 9, "Linux decoder descendant survived disposal.");
    }

    [DllImport("libc", EntryPoint = "kill")]
    private static extern int SignalTestChild(int pid, int signal);

    private static DecoderProcess PausableTree()
    {
        // Only this test sends SIGSTOP. If the test runner dies before its
        // finally block, the kernel must resume the subreaper to handle EOF.
        return SupervisorTree("tree", """
            import ctypes, signal
            if ctypes.CDLL(None).prctl(1, signal.SIGCONT, 0, 0, 0) != 0:
                raise OSError("PR_SET_PDEATHSIG")
            """);
    }

    private static DecoderProcess PollingTree(string role) => SupervisorTree(role, """
        import os
        def unavailable(pid):
            raise OSError("pidfd unavailable")
        os.pidfd_open = unavailable
        """);

    private static DecoderProcess SupervisorTree(string role, string prelude)
    {
        var request = LinuxDecoderSupervisor.Request(Executable);
        int script = request.ArgumentList.IndexOf("-c") + 1;
        Check(script > 0, "Missing Linux supervisor script.");
        request.ArgumentList[script] = prelude + "\n" + request.ArgumentList[script];
        foreach (var arg in Arguments(role)) request.ArgumentList.Add(arg);
        request.UseShellExecute = false;
        request.RedirectStandardInput = request.RedirectStandardOutput = request.RedirectStandardError = true;
        return DecoderProcess.AttachChild(Process.Start(request)!, supervise: true, isolate: false);
    }

    private static char State(int pid)
    {
        string stat = File.ReadAllText($"/proc/{pid}/stat");
        return stat[stat.LastIndexOf(')') + 2];
    }

    private static void PauseSupervisor(int pid)
    {
        const int Stop = 19;
        Check(SignalTestChild(pid, Stop) == 0, "Could not suspend test supervisor.");
        Check(SpinWait.SpinUntil(() => State(pid) == 'T', 3000), "Supervisor did not pause.");
    }

    private static void CheckPausedSupervisor()
    {
        using var decoder = PausableTree();
        using var reader = new StreamReader(decoder.Output);
        int leaf = int.Parse(ReadLine(reader)!);
        if (!decoder.HasGroupHandle) return;
        using var supervisor = Process.GetProcessById(decoder.SupervisorId!.Value);
        const int Continue = 18;
        try
        {
            PauseSupervisor(supervisor.Id);
            decoder.Dispose();
            decoder.Dispose();
            // A paused subreaper cannot wait yet. Both workers must already
            // have exited before their parent gets another scheduling turn.
            Check(SpinWait.SpinUntil(() => State(decoder.Id) == 'Z' && State(leaf) == 'Z', 1500),
                "Paused supervisor left its decoder group running after disposal.");
        }
        finally
        {
            SignalTestChild(supervisor.Id, Continue);
            Check(supervisor.WaitForExit(3000) && !Directory.Exists($"/proc/{leaf}"),
                "Resumed supervisor failed to reap its group.");
        }
    }

    private static void CheckSupervisorTreeExit()
    {
        using var decoder = DecoderProcess.Start(Executable, Arguments("tree"));
        using var reader = new StreamReader(decoder.Output);
        int leaf = int.Parse(ReadLine(reader)!);
        Console.Error.WriteLine($"Linux supervised group handle: {decoder.HasGroupHandle}");
        if (!decoder.HasGroupHandle) return; // Unsupported kernel, libc or procfs.
        bool reaped = false;
        try
        {
            using var supervisor = Process.GetProcessById(decoder.SupervisorId!.Value);
            supervisor.Kill();
            Check(decoder.WaitForExit(3000), "Supervisor did not exit.");
            Check(SpinWait.SpinUntil(() => WaitChild(decoder.Id, out _, 1) == decoder.Id, 3000),
                "Direct decoder survived supervisor termination.");
            int status = 0;
            reaped = SpinWait.SpinUntil(() => WaitChild(leaf, out status, 1) == leaf, 3000);
            Check(reaped && (status & 127) == 9, "Decoder helper survived supervisor termination.");
        }
        finally
        {
            decoder.Dispose();
            if (!reaped && WaitChild(leaf, out _, 1) == 0)
            {
                using var orphan = Process.GetProcessById(leaf);
                orphan.Kill();
                SpinWait.SpinUntil(() => WaitChild(leaf, out _, 1) == leaf, 3000);
            }
        }
    }

    private static void CheckSetsidExit(bool leaderExits)
    {
        using var decoder = DecoderProcess.StartCore(Executable,
            Arguments(leaderExits ? "leave" : "tree"), allowSupervisor: false);
        using var reader = new StreamReader(decoder.Output);
        int leaf = int.Parse(ReadLine(reader)!);
        bool reaped = false;
        try
        {
            Check(decoder.SupervisorId == null && GetProcessGroup(leaf) == decoder.Id &&
                decoder.Id != GetProcessGroup(Environment.ProcessId), "Invalid setsid isolation.");
            if (leaderExits)
            {
                Check(decoder.WaitForExit(3000) && decoder.ExitCode == 17, "setsid lost its exit status.");
                Console.Error.WriteLine($"Linux setsid group handle: {decoder.HasGroupHandle}");
                if (!decoder.HasGroupHandle) return; // Older libc or kernel.
            }
            else
            {
                using var readers = new CountdownEvent(2);
                var output = Task.Run(() => ReadUntilStopped(decoder.Output, readers));
                var error = Task.Run(() => ReadUntilStopped(decoder.Error, readers));
                Check(readers.Wait(3000) && !decoder.WaitForExit(20), "setsid readers were not blocked.");
                decoder.Dispose();
                decoder.Dispose();
                Check(Task.WaitAll([output, error], 3000), "setsid cancellation left a pipe open.");
            }
            int status = 0;
            reaped = SpinWait.SpinUntil(() => WaitChild(leaf, out status, 1) == leaf, 3000);
            Check(reaped && (status & 127) == 9, "setsid descendant survived cleanup.");
        }
        finally
        {
            decoder.Dispose();
            if (!reaped && WaitChild(leaf, out _, 1) == 0)
            {
                using var orphan = Process.GetProcessById(leaf);
                orphan.Kill();
                SpinWait.SpinUntil(() => WaitChild(leaf, out _, 1) == leaf, 3000);
            }
        }
    }

    private static void CheckMissing()
    {
        string file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N") + ".exe");
        try { using var process = DecoderProcess.Start(file); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 2) { return; }
        throw new InvalidOperationException("Missing decoder must report file not found.");
    }

    private static void CheckProbeDiagnostics()
    {
        using var child = DecoderProcess.Start(Executable, Arguments("noisy-probe"));
        var read = Task.Run(() => FfmpegTools.Probe(child));
        Check(read.Wait(3000), "Probe blocked on a full diagnostic pipe.");
        Check(read.Result is { Width: 16, Height: 16, Format: "gif" }, "Probe mixed diagnostics into JSON.");
    }

    private static void CheckPipes()
    {
        using var child = DecoderProcess.Start(Executable, Arguments("pipes", TrickyArgument, ""));
        Check(child.WaitForExit(5000) && child.ExitCode == 23, "Decoder arguments, stdin or exit code failed.");
        Span<byte> bytes = stackalloc byte[4];
        child.Output.ReadExactly(bytes);
        Check(bytes.SequenceEqual(new byte[] { 0, 255, 13, 10 }) && child.Output.ReadByte() == -1, "Invalid stdout.");
        child.Error.ReadExactly(bytes);
        Check(bytes.SequenceEqual(new byte[] { 254, 0, 10, 13 }) && child.Error.ReadByte() == -1, "Invalid stderr.");
    }

    private static void CheckInheritedPipe(bool polling = false)
    {
        using var child = polling ? PollingTree("inherited-pipe") : DecoderProcess.Start(Executable, Arguments("inherited-pipe"));
        using var reader = new StreamReader(child.Output);
        int leaf = int.Parse(ReadLine(reader)!);
        string payload = reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
        Check(payload == "complete" && child.WaitForExit(3000) && child.ExitCode == 17,
            "Leader exit lost buffered bytes, EOF or status.");
        try
        {
            using var helper = Process.GetProcessById(leaf);
            Check(helper.WaitForExit(3000), "A helper kept the decoder pipe alive.");
        }
        catch (ArgumentException) { } // Already reaped.
    }

    private static void CheckDispose()
    {
        using var child = DecoderProcess.Start(Executable, Arguments("sleep"));
        using var observer = Process.GetProcessById(child.Id);
        using var readers = new CountdownEvent(2);
        var output = Task.Run(() => ReadUntilStopped(child.Output, readers));
        var error = Task.Run(() => ReadUntilStopped(child.Error, readers));
        Check(readers.Wait(3000), "Pipe readers did not start.");
        Check(!child.WaitForExit(50), "Decoder exited before cancellation.");
        var elapsed = Stopwatch.StartNew();
        child.Dispose();
        Check(elapsed.ElapsedMilliseconds < 1000, "Dispose blocked on readers.");
        Check(observer.WaitForExit(3000) && Task.WaitAll([output, error], 3000), "Decoder or pipe reader leaked.");
    }

    private static void ReadUntilStopped(Stream pipe, CountdownEvent readers)
    {
        readers.Signal();
        try { Check(pipe.ReadByte() == -1, "Unexpected output while idle."); }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    }

    private static void StopTestProcess(Process process)
    {
        if (process.HasExited) return;
        process.Kill(entireProcessTree: true);
        process.WaitForExit(3000);
    }

    private static string? ReadLine(StreamReader reader) =>
        reader.ReadLineAsync().WaitAsync(Timeout).GetAwaiter().GetResult();

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
