#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

/// <summary>One UTF-8 stdio child per connection. Project files are data, never launch code.</summary>
internal sealed class PythonAuthoringWorkbenchHost(string? repoRoot = null) : IAuthoringWorkbenchHost
{
    private const string Bridge = "tools/authoring/workbench_bridge.py";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private Session? _session;
    private Task _retiring = Task.CompletedTask;
    public bool Connected => _session?.Online == true;

    public Task<AuthorProject> ConnectAsync(string workspace)
    {
        Disconnect();
        var session = new Session();
        _session = session;
        return session.Call<AuthorProject>(new { action = "list" }, token => Start(repoRoot, workspace, token));
    }

    private Session Current => _session ?? throw new InvalidOperationException("请先连接本地作者服务。");

    public Task<AuthorStory> OpenAsync(string path) =>
        Current.Call<AuthorStory>(new { action = "open", path });

    public Task<AuthorAnalysis> ReviewAsync(AuthorStory baseline, string text) =>
        Current.Call<AuthorAnalysis>(new { action = "review", root = baseline.Root, path = baseline.Path, revision = baseline.Revision, text });

    public Task<AuthorStory> SaveAsync(AuthorStory baseline, string text, string proposal) =>
        Current.Call<AuthorStory>(new { action = "apply", root = baseline.Root, path = baseline.Path, revision = baseline.Revision, text, proposal },
            writing: true);

    public void Disconnect()
    {
        if (Interlocked.Exchange(ref _session, null) is not { } session) return;
        var closing = session.CloseAsync();
        _retiring = _retiring.IsCompletedSuccessfully ? closing : Task.WhenAll(_retiring, closing);
    }

    public Task DrainAsync()
    {
        Disconnect();
        return _retiring;
    }

    public void Dispose() => DrainAsync().GetAwaiter().GetResult();

    private static string Local(string value)
    {
        if (!Path.IsPathFullyQualified(value) || value.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("请选择本地绝对路径。");
        return Path.GetFullPath(value);
    }

    private static bool Contains(string root, string candidate)
    {
        string relative = Path.GetRelativePath(root, candidate);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void IndependentProject(string workspace, CancellationToken token)
    {
        static void Check(FileSystemInfo entry)
        {
            if (entry.Name.Equals("eraTW4.981-261127-SHISHASOSEI-ref", StringComparison.OrdinalIgnoreCase) ||
                (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("请选择与游戏原件分离且不含目录联接或符号链接的作者工程。");
        }

        var project = new DirectoryInfo(workspace);
        if (!project.Exists) throw new DirectoryNotFoundException("找不到选择的作者工程目录。");
        for (var parent = project; parent != null; parent = parent.Parent) Check(parent);
        foreach (string name in new[] { "PA_SOURCE", "ERATW_MEDIA_ROOT" })
        {
            string? value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) ||
                value.Replace('\\', '/').StartsWith("//", StringComparison.Ordinal)) continue;
            var configured = new DirectoryInfo(value);
            string source = configured.Exists && (configured.Attributes & FileAttributes.ReparsePoint) != 0
                ? configured.ResolveLinkTarget(true)!.FullName : configured.FullName;
            if (Contains(workspace, source) || Contains(source, workspace))
                throw new ArgumentException($"作者工程不能与 {name} 重叠。");
        }

        // Inspect each child before descent, including hidden author metadata.
        var pending = new Stack<DirectoryInfo>();
        pending.Push(project);
        while (pending.TryPop(out var directory))
            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                Check(item);
                if (item is DirectoryInfo folder) pending.Push(folder);
            }
    }

    private static Process Start(string? root, string workspace, CancellationToken token)
    {
        workspace = Local(workspace);
        IndependentProject(workspace, token);
        root ??= Environment.GetEnvironmentVariable("ERATW_AUTHORING_ROOT");
        if (string.IsNullOrWhiteSpace(root))
        {
            for (var parent = new DirectoryInfo(AppContext.BaseDirectory); parent != null; parent = parent.Parent)
                if (File.Exists(Path.Combine(parent.FullName, Bridge))) { root = parent.FullName; break; }
        }
        if (string.IsNullOrWhiteSpace(root) || !File.Exists(Path.Combine(Local(root), Bridge)))
            throw new FileNotFoundException("未找到编辑服务。请将 ERATW_AUTHORING_ROOT 指向含 tools/authoring 的安装目录。");
        var python = Environment.GetEnvironmentVariable("ERATW_AUTHOR_PYTHON");
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo
        {
            FileName = !string.IsNullOrWhiteSpace(python) ? Local(python) : OperatingSystem.IsWindows() ? "python.exe" : "python3",
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = utf8, StandardOutputEncoding = utf8, StandardErrorEncoding = utf8
        };
        foreach (string arg in new[] { "-I", "-B", "-X", "utf8", Path.Combine(root, Bridge),
            "--workspace", workspace, "--allow-write" })
            start.ArgumentList.Add(arg);
        token.ThrowIfCancellationRequested();
        try { return Process.Start(start) ?? throw new IOException("本地编辑服务未启动。"); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new IOException("无法启动 Python 3。请安装 Python 或设置 ERATW_AUTHOR_PYTHON。 " + ex.Message, ex);
        }
    }

    private sealed class Session
    {
        private readonly SemaphoreSlim _serial = new(1);
        private readonly CancellationTokenSource _closing = new();
        // A queued request may first run after CloseAsync has disposed its source.
        private readonly CancellationToken _stop;
        public Session() => _stop = _closing.Token;
        private volatile Process? _process;
        private volatile bool _publishing;
        private Task<string>? _error;
        public bool Online
        {
            get
            {
                var child = _process;
                try { return child is { HasExited: false }; }
                catch (InvalidOperationException) when (child != _process) { return false; }
            }
        }

        // Serialize request/reply pairs off the UI thread. Reconnecting detaches this
        // session immediately, without routing a late response into the new child.
        public Task<T> Call<T>(object payload, Func<CancellationToken, Process>? launch = null, bool writing = false) => Task.Run(async () =>
        {
            await _serial.WaitAsync(_stop);
            try
            {
                // Mark a reviewed write before checking cancellation. Shutdown
                // must never kill a service halfway through publishing a save.
                _publishing = writing;
                _stop.ThrowIfCancellationRequested();
                if (launch != null)
                {
                    _process = launch(_stop);
                    _error = _process.StandardError.ReadToEndAsync();
                    _process.Exited += OnExit;
                    _process.EnableRaisingEvents = true;
                }
                var child = _process ?? throw new IOException("编辑服务已断开，请重新连接。");
                var input = JsonSerializer.Serialize(payload);
                var token = writing ? CancellationToken.None : _stop;
                await child.StandardInput.WriteLineAsync(input.AsMemory(), token);
                await child.StandardInput.FlushAsync(token);
                var line = await child.StandardOutput.ReadLineAsync(token);
                if (line == null)
                {
                    var error = (await _error!).Trim();
                    throw new IOException(error.Length == 0 ? "编辑服务已退出，请重新连接。" : error);
                }
                using var doc = JsonDocument.Parse(line);
                var reply = doc.RootElement;
                if (!reply.GetProperty("ok").GetBoolean())
                {
                    string? code = reply.GetProperty("code").GetString();
                    if (code is "conflict" or "WRITE_CONFLICT" or "conflict_after_publish")
                        throw new AuthorRevisionConflictException();
                    throw new InvalidOperationException($"{code}: {reply.GetProperty("error")}");
                }
                return reply.GetProperty("result").Deserialize<T>(Json)
                    ?? throw new InvalidDataException("作者服务未返回结果。");
            }
            finally { _publishing = false; _serial.Release(); }
        });

        // A hidden editor does not poll Connected. Only retire the pipes
        // after the active request has consumed its last buffered reply.
        private void OnExit(object? sender, EventArgs args) => _ = RetireExitedAsync();

        private async Task RetireExitedAsync()
        {
            await _serial.WaitAsync().ConfigureAwait(false);
            try { await ReleaseProcessAsync().ConfigureAwait(false); }
            finally { _serial.Release(); }
        }

        public Task CloseAsync()
        {
            _closing.Cancel();
            return Task.Run(async () =>
            {
                // A stalled reader can fill stdin before a reply is requested.
                // Include that write in the shutdown deadline, not just process exit.
                if (!await _serial.WaitAsync(TimeSpan.FromSeconds(2)))
                {
                    if (!_publishing && _process is { } stalled)
                    {
                        try { stalled.Kill(entireProcessTree: true); }
                        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
                        { /* Process exited while the pipe was blocked. */ }
                    }
                    await _serial.WaitAsync();
                }
                try { await ReleaseProcessAsync(); }
                finally
                {
                    _serial.Release();
                    _closing.Dispose();
                }
            });
        }

        private async Task ReleaseProcessAsync()
        {
            try
            {
                using var child = _process;
                _process = null;
                _error = null;
                if (child == null) return;
                child.Exited -= OnExit;
                // Redirected streams accessed directly belong to the caller,
                // even when the service has already exited.
                using var output = child.StandardOutput;
                using var error = child.StandardError;
                // Every complete request is explicitly flushed. Never retry
                // a cancelled partial request by flushing a closing writer.
                child.StandardInput.BaseStream.Close();
                if (child.HasExited) return;
                try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)); }
                catch (TimeoutException)
                {
                    child.Kill(entireProcessTree: true);
                    await child.WaitForExitAsync();
                }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { /* Child already exited or closed its pipes. */ }
        }
    }
}
