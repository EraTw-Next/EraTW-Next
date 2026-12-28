#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.Tokenizers;

namespace EraTW.Next.GEmuera;

// Only this packaged revision is supported. See tools/yuan for its frozen
// source, tokenizer, graph, quantization recipe and licenses. No download,
// discovery of user files, Python, GPU provider or remote inference.
internal sealed class LocalEmbedding(string folder) : IDisposable
{
    internal const string Version = "Yuan-embedding-2.0-zh · fb4ab1e · INT8 · 1792 维";
    private const string GraphSha = "f0e2cbe35631fcc453122a761a8f70e0f11b22984876858251291cadaa94b3b1";
    private const string VocabSha = "45bbac6b341c319adc98a532532882e91a9cefc0329aa57bac9ae761c27b291c";
    private const int Width = 1792, Segment = 512 - 2;
    private readonly object _gate = new();
    private readonly string _graph = Path.Combine(folder, "yuan-zh.int8.onnx");
    private readonly string _vocab = Path.Combine(folder, "vocab.txt");
    private volatile string _status = "内置 Yuan · 按需加载";
    internal string Status => _status;
    private Cpu? _cpu;
    private bool _disposed;
    private (long Graph, long Vocab)? _stamp;

    // Called on a worker only. Serialize all use, including session replacement,
    // so one query cannot mix model versions. Failed loads are retried only
    // after a file change or a new lifetime.
    internal bool Encode(Action<Cpu, double> work, CancellationToken stop)
    {
        lock (_gate)
        {
            stop.ThrowIfCancellationRequested();
            if (_disposed) return false;
            (long, long)? attempted = null;
            try
            {
                var stamp = (Stamp(_graph, 401193659), Stamp(_vocab, 109540));
                attempted = stamp;
                double loadMs = 0;
                if (_stamp != stamp)
                {
                    Reset();
                    var load = Stopwatch.StartNew();
                    _status = "正在校验内置 Yuan";
                    Verify(_graph, GraphSha, stop);
                    Verify(_vocab, VocabSha, stop);
                    stop.ThrowIfCancellationRequested();
                    _cpu = new Cpu(_graph, _vocab);
                    if (stamp != (Stamp(_graph, 401193659), Stamp(_vocab, 109540)))
                        throw new InvalidDataException();
                    loadMs = load.Elapsed.TotalMilliseconds;
                    _stamp = stamp;
                }
                if (_cpu is null) return false;
                _status = "内置 Yuan · 本机就绪";
                stop.ThrowIfCancellationRequested();
                work(_cpu, loadMs);
                return true;
            }
            catch (OperationCanceledException)
            {
                if (_cpu is null) _status = "内置 Yuan · 按需加载";
                throw;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                TypeInitializationException or TypeLoadException or BadImageFormatException or DllNotFoundException or
                EntryPointNotFoundException or InvalidOperationException or ArgumentException or NotSupportedException ||
                error.GetType().Namespace == "Microsoft.ML.OnnxRuntime")
            {
                stop.ThrowIfCancellationRequested();
                Reset();
                _stamp = attempted;
                _status = error is FileNotFoundException or DirectoryNotFoundException ?
                    "缺少内置模型或运行库" : "内置模型校验或推理失败";
                return false;
            }
        }
    }

    private static long Stamp(string name, long size)
    {
        var file = new FileInfo(name);
        if (!file.Exists) throw new FileNotFoundException();
        if (file.Length != size || file.LinkTarget is not null || file.Directory?.LinkTarget is not null)
            throw new InvalidDataException();
        return file.LastWriteTimeUtc.Ticks;
    }

    private static void Verify(string path, string expected, CancellationToken stop)
    {
        using var input = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[65536];
        for (int n; (n = input.Read(buffer)) != 0;)
        {
            stop.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, n);
        }
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != expected) throw new InvalidDataException();
    }

    private void Reset()
    {
        _cpu?.Dispose();
        _cpu = null;
        _stamp = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Reset();
        }
    }

    internal sealed class Cpu : IDisposable
    {
        internal readonly object Identity = new();
        private readonly BertTokenizer _tokenizer;
        private readonly InferenceSession _session;
        // The default .NET word regex joins underscores and drops some
        // Unicode symbols. HF BertPreTokenizer splits all ASCII punctuation,
        // including symbols, and Unicode P*. Leave the rest for WordPiece.
        private const string Punctuation = @"\p{P}\x21-\x2F\x3A-\x40\x5B-\x60\x7B-\x7E";
        private static readonly Regex Words = new($"[{Punctuation}]|[^\\s{Punctuation}]+",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        private static readonly Regex Special = new(@"\[(?:PAD|UNK|CLS|SEP|MASK)\]",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        private static readonly string[] Inputs = ["input_ids", "attention_mask"], Outputs = ["embedding"];

        internal Cpu(string graph, string vocab)
        {
            _tokenizer = BertTokenizer.Create(vocab, new BertOptions {
                LowerCaseBeforeTokenization = true, ApplyBasicTokenization = true,
                IndividuallyTokenizeCjk = true, RemoveNonSpacingMarks = true,
                PreTokenizer = new RegexPreTokenizer(Words, null)
            });
            if (_tokenizer.ClassificationTokenId != 101 || _tokenizer.SeparatorTokenId != 102 ||
                _tokenizer.PaddingTokenId != 0 || _tokenizer.MaskingTokenId != 103 ||
                _tokenizer.UnknownTokenId != 100 || _tokenizer.MaxInputCharsPerWord != 100)
                throw new InvalidDataException();
            // The official Windows runtime otherwise enables platform telemetry.
            OrtEnv.Instance().DisableTelemetryEvents();
            using var options = new SessionOptions {
                IntraOpNumThreads = Environment.ProcessorCount >= 4 ? 2 : 1, InterOpNumThreads = 1,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL, EnableCpuMemArena = false,
                EnableMemoryPattern = false, LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            };
            options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            // Avoid retaining a second packed representation of the matrices.
            options.AddSessionConfigEntry("session.disable_prepacking", "1");
            _session = new InferenceSession(graph, options);
        }

        public void Dispose()
        {
            _session.Dispose();
            // glibc retained hundreds of MiB of unused ORT pages per worker
            // arena after closing the preview. Return free pages only when
            // unloading the entire model on a worker, never per query.
            if (OperatingSystem.IsLinux())
            {
                try { TrimHeap(0); }
                catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
            }
        }

        [DllImport("libc.so.6", EntryPoint = "malloc_trim")]
        private static extern int TrimHeap(nuint padding);

        // tokenizer.json matches added tokens before normalization. Lowercase
        // text such as "[sep]" must still go through basic tokenization.
        private IReadOnlyList<int> Tokenize(string text, CancellationToken stop)
        {
            if (!text.Contains('[')) return _tokenizer.EncodeToIds(text, addSpecialTokens: false);
            var ids = new List<int>();
            int at = 0;
            foreach (var match in Special.EnumerateMatches(text))
            {
                stop.ThrowIfCancellationRequested();
                if (match.Index > at)
                    ids.AddRange(_tokenizer.EncodeToIds(text.AsSpan(at, match.Index - at), addSpecialTokens: false));
                ids.AddRange(_tokenizer.EncodeToIds(text.AsSpan(match.Index, match.Length), addSpecialTokens: false,
                    considerPreTokenization: false, considerNormalization: false));
                at = match.Index + match.Length;
            }
            if (at < text.Length) ids.AddRange(_tokenizer.EncodeToIds(text.AsSpan(at), addSpecialTokens: false));
            return ids;
        }

        // Keep all fragments. Only the model input has a 512 WordPiece limit.
        // A single item per run also avoids batch-dependent activation scales.
        internal IEnumerable<float[]> Fragments(string text, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            var tokens = Tokenize(text, stop);
            for (int start = 0; start < tokens.Count; start += Segment)
            {
                stop.ThrowIfCancellationRequested();
                int count = Math.Min(Segment, tokens.Count - start);
                long[] ids = new long[count + 2];
                ids[0] = _tokenizer.ClassificationTokenId;
                for (int j = 0; j < count; ++j) ids[j + 1] = tokens[start + j];
                ids[^1] = _tokenizer.SeparatorTokenId;
                if (ids.AsSpan(1, count).ContainsAnyExcept(100L)) yield return Run(ids, stop);
            }
        }

        // Queries and labels need one shared direction, even across segments.
        internal float[]? Direction(string text, CancellationToken stop)
        {
            float[]? sum = null;
            int count = 0;
            foreach (var piece in Fragments(text, stop))
            {
                if (sum is null) sum = piece;
                else for (int i = 0; i < Width; ++i) sum[i] += piece[i];
                ++count;
            }
            if (sum is null || count == 1) return sum;
            double norm = Math.Sqrt(sum.Sum(x => (double)x * x));
            if (!double.IsFinite(norm) || norm < 1e-8) return null;
            for (int i = 0; i < Width; ++i) sum[i] = (float)(sum[i] / norm);
            return sum;
        }

        private float[] Run(long[] ids, CancellationToken stop)
        {
            long[] shape = [1, ids.Length], mask = new long[ids.Length];
            Array.Fill(mask, 1L);
            using var inputIds = OrtValue.CreateTensorValueFromMemory(ids, shape);
            using var attention = OrtValue.CreateTensorValueFromMemory(mask, shape);
            using var run = new RunOptions();
            using var registration = stop.Register(() => run.Terminate = true);
            using var values = _session.Run(run, Inputs, [inputIds, attention], Outputs);
            stop.ThrowIfCancellationRequested();
            var output = values.Single().GetTensorDataAsSpan<float>().ToArray();
            double norm = output.Sum(v => (double)v * v);
            if (output.Length != Width || !double.IsFinite(norm) || Math.Abs(norm - 1) > .001)
                throw new InvalidDataException();
            return output;
        }
    }
}
