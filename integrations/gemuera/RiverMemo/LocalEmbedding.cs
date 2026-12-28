#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace EraTW.Next.GEmuera;

// A fixed, data-only BERT encoder. No Python, pickle, remote code, inference
// service or native plugin. Shapes, WordPiece settings and CLS pooling:
// https://huggingface.co/BAAI/bge-small-zh-v1.5/tree/7999e1d3359715c523056ef9478215996d62a620
internal sealed partial class LocalEmbedding
{
    internal const string Version = "BGE-small-zh-v1.5 · 7999e1d · CLS/L2 · 512 维";
    private const int Width = 512, Intermediate = 2048, Heads = 8, Head = Width / Heads, Positions = 512;
    private const int VocabSize = 21128, Layers = 4;
    private const string ModelHash = "354763B9B1357BC9C44F62C6BE2276321081ED2567773608C0D0785B61D5A026";
    private const string VocabularyBlob = "CA4F9781030019AB9B253C6DCB8C7878B6DC87A5";
    private readonly Dictionary<string, int> _vocabulary;
    private readonly float[] _words, _position, _type;
    private readonly Norm _input;
    private readonly Block[] _blocks;

    private sealed record Norm(float[] Weight, float[] Bias);
    private sealed record Dense(float[] Weight, float[] Bias);
    private sealed record Block(Dense Q, Dense K, Dense V, Dense Projection, Norm Attention,
        Dense Up, Dense Down, Norm Output);

    internal static LocalEmbedding Load(string path, CancellationToken stop)
    {
        string vocab = Path.Combine(Path.GetDirectoryName(path)!, "vocab.txt");
        if (!BitConverter.IsLittleEndian || new FileInfo(vocab).LinkTarget is not null) throw new InvalidDataException();
        static byte[] Read(string file, int size)
        {
            using var stream = File.OpenRead(file);
            if (stream.Length != size) throw new InvalidDataException();
            var bytes = new byte[size];
            stream.ReadExactly(bytes);
            return bytes;
        }
        byte[] lexicon = Read(vocab, 109540);
        // The manifest publishes the vocabulary's Git blob id; the model
        // itself is an LFS object with an independent SHA-256 digest.
        byte[] git = Encoding.ASCII.GetBytes($"blob {lexicon.Length}\0").Concat(lexicon).ToArray();
        if (Convert.ToHexString(SHA1.HashData(git)) != VocabularyBlob) throw new InvalidDataException();
        string[] words = Encoding.UTF8.GetString(lexicon).ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        if (words.Length != VocabSize || words[100] != "[UNK]" || words[101] != "[CLS]" || words[102] != "[SEP]")
            throw new InvalidDataException();
        stop.ThrowIfCancellationRequested();
        var data = Read(path, 95827648);
        if (Convert.ToHexString(SHA256.HashData(data)) != ModelHash) throw new InvalidDataException();
        return new LocalEmbedding(data, words, stop);
    }

    private LocalEmbedding(byte[] bytes, string[] words, CancellationToken stop)
    {
        _vocabulary = new Dictionary<string, int>(VocabSize, StringComparer.Ordinal);
        for (int i = 0; i < words.Length; ++i) _vocabulary.Add(words[i], i);
        int length = checked((int)BinaryPrimitives.ReadInt64LittleEndian(bytes));
        using var doc = JsonDocument.Parse(bytes.AsMemory(8, length));
        var tensors = doc.RootElement;
        string prefix = tensors.TryGetProperty("bert.embeddings.word_embeddings.weight", out _) ? "bert." : "";
        float[] Tensor(string key, params int[] shape)
        {
            stop.ThrowIfCancellationRequested();
            if (!tensors.TryGetProperty(prefix + key, out var tensor) ||
                tensor.GetProperty("dtype").GetString() != "F32" ||
                !tensor.GetProperty("shape").EnumerateArray().Select(v => v.GetInt32()).SequenceEqual(shape))
                throw new InvalidDataException();
            var offsets = tensor.GetProperty("data_offsets");
            int start = offsets[0].GetInt32(), end = offsets[1].GetInt32();
            int count = shape.Aggregate(1, (x, y) => checked(x * y));
            if (end - start != 4 * count || start < 0 || end > bytes.Length - length - 8)
                throw new InvalidDataException();
            float[] data = GC.AllocateUninitializedArray<float>(count);
            Buffer.BlockCopy(bytes, 8 + length + start, data, 0, end - start);
            return data;
        }
        Norm Scale(string key) => new(Tensor(key + ".weight", Width), Tensor(key + ".bias", Width));
        Dense Linear(string key, int from = Width, int to = Width) =>
            new(Tensor(key + ".weight", to, from), Tensor(key + ".bias", to));
        _words = Tensor("embeddings.word_embeddings.weight", VocabSize, Width);
        _position = Tensor("embeddings.position_embeddings.weight", Positions, Width);
        _type = Tensor("embeddings.token_type_embeddings.weight", 2, Width);
        _input = Scale("embeddings.LayerNorm");
        _blocks = new Block[Layers];
        for (int i = 0; i < Layers; ++i)
        {
            string name = $"encoder.layer.{i}.";
            string self = name + "attention.self.";
            _blocks[i] = new(Linear(self + "query"), Linear(self + "key"), Linear(self + "value"),
                Linear(name + "attention.output.dense"), Scale(name + "attention.output.LayerNorm"),
                Linear(name + "intermediate.dense", Width, Intermediate), Linear(name + "output.dense", Intermediate),
                Scale(name + "output.LayerNorm"));
        }
    }

    // This vocabulary preserves case and accents, separates CJK characters
    // and punctuation, and uses greedy longest-match continuation pieces.
    private IEnumerable<int> Pieces(string text, CancellationToken stop)
    {
        var word = new StringBuilder();
        IEnumerable<int> Flush()
        {
            if (word.Length == 0) yield break;
            string token = word.ToString();
            word.Clear();
            if (token.EnumerateRunes().Count() > 100) { yield return 100; yield break; }
            var parts = new List<int>();
            for (int i = 0; i < token.Length;)
            {
                int end = token.Length;
                while (end > i)
                {
                    if (_vocabulary.TryGetValue((i == 0 ? "" : "##") + token[i..end], out int id))
                    {
                        parts.Add(id);
                        break;
                    }
                    --end;
                }
                if (i == end) { yield return 100; yield break; }
                i = end;
            }
            foreach (int part in parts) yield return part;
        }

        foreach (var rune in text.Normalize().EnumerateRunes())
        {
            stop.ThrowIfCancellationRequested();
            int c = rune.Value;
            bool space = Rune.IsWhiteSpace(rune);
            if (c is 0 or 0xfffd || !space && (Rune.IsControl(rune) ||
                Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.Format)) continue;
            bool separate = Rune.IsPunctuation(rune) || c is >= 33 and <= 47 or >= 58 and <= 64 or
                >= 91 and <= 96 or >= 123 and <= 126 or >= 0x3400 and <= 0x4dbf or >= 0x4e00 and <= 0x9fff or
                >= 0xf900 and <= 0xfaff or >= 0x20000 and <= 0x2a6df or >= 0x2a700 and <= 0x2b73f or
                >= 0x2b740 and <= 0x2b81f or >= 0x2b820 and <= 0x2ceaf or >= 0x2f800 and <= 0x2fa1f;
            if (!space && !separate) { word.Append(rune.ToString()); continue; }
            foreach (int id in Flush()) yield return id;
            if (separate) yield return _vocabulary.GetValueOrDefault(rune.ToString(), 100);
        }
        foreach (int id in Flush()) yield return id;
    }

    // The encoder window is independent of the chat budget. Every fragment
    // points back to the complete, unmodified event held by the caller.
    internal IEnumerable<float[]> Fragments(string text, CancellationToken stop)
    {
        foreach (var fragment in Pieces(text, stop).Chunk(Positions - 2))
        {
            if (!fragment.Any(i => i != 100)) continue;
            yield return Encode([101, ..fragment, 102], stop);
        }
    }

    internal float[]? Direction(string text, CancellationToken stop)
    {
        var sum = new float[Width];
        foreach (var part in Fragments(text, stop))
            for (int i = 0; i < Width; ++i) sum[i] += part[i];
        return Normalize(sum) ? sum : null;
    }

    private static bool Normalize(float[] row)
    {
        float length = MathF.Sqrt(Dot(row, row));
        if (!float.IsFinite(length) || length < 1e-10f) return false;
        for (int i = 0; i < row.Length; ++i) row[i] /= length;
        return true;
    }

    private static float Dot(ReadOnlySpan<float> x, ReadOnlySpan<float> y)
    {
        var sum = Vector<float>.Zero;
        int i = 0;
        for (; i <= x.Length - Vector<float>.Count; i += Vector<float>.Count)
            sum += new Vector<float>(x[i..]) * new Vector<float>(y[i..]);
        float total = Vector.Sum(sum);
        for (; i < x.Length; ++i) total += x[i] * y[i];
        return total;
    }

    private static void Project(float[] x, float[] y, int count, Dense layer, CancellationToken stop)
    {
        int from = x.Length / count, to = layer.Bias.Length;
        for (int j = 0; j < to; j++)
        {
            if ((j & 15) == 0) stop.ThrowIfCancellationRequested();
            var w = layer.Weight.AsSpan(j * from, from);
            for (int i = 0; i < count; i++)
                y[i * to + j] = Dot(w, x.AsSpan(i * from, from)) + layer.Bias[j];
        }
    }

    private static void LayerNorm(float[] x, Norm norm, float[]? add = null)
    {
        for (int start = 0; start < x.Length; start += Width)
        {
            var row = x.AsSpan(start, Width);
            double mean = 0, variance = 0;
            for (int i = 0; i < Width; ++i)
            {
                if (add is not null) row[i] += add[start + i];
                mean += row[i];
            }
            mean /= Width;
            for (int i = 0; i < Width; ++i) variance += (row[i] - mean) * (row[i] - mean);
            double scale = 1 / Math.Sqrt(variance / Width + 1e-12);
            for (int i = 0; i < Width; ++i)
                row[i] = (float)((row[i] - mean) * scale) * norm.Weight[i] + norm.Bias[i];
        }
    }

    // Normal CDF via A&S 7.1.26, maximum erf approximation error 1.5e-7.
    private static float Gelu(float x)
    {
        double z = Math.Abs(x) / Math.Sqrt(2), t = 1 / (1 + .3275911 * z);
        double tail = (((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t -
            .284496736) * t + .254829592) * t) * Math.Exp(-z * z);
        return (float)(.5 * x * (x < 0 ? tail : 2 - tail));
    }

    private static void Attention(int count, float[] q, float[] k, float[] v, float[] result, CancellationToken stop)
    {
        var weights = new float[count];
        for (int head = 0; head < Heads; ++head)
        for (int i = 0; i < count; ++i)
        {
            stop.ThrowIfCancellationRequested();
            int offset = i * Width + head * Head;
            float max = float.NegativeInfinity;
            for (int j = 0; j < count; ++j)
            {
                weights[j] = Dot(q.AsSpan(offset, Head), k.AsSpan(j * Width + head * Head, Head)) / MathF.Sqrt(Head);
                max = Math.Max(max, weights[j]);
            }
            float total = 0;
            for (int j = 0; j < count; ++j) total += weights[j] = MathF.Exp(weights[j] - max);
            var row = result.AsSpan(offset, Head);
            row.Clear();
            for (int j = 0; j < count; ++j)
            {
                var value = v.AsSpan(j * Width + head * Head, Head);
                float weight = weights[j] / total;
                for (int d = 0; d < Head; ++d) row[d] += weight * value[d];
            }
        }
    }

    private float[] Encode(int[] ids, CancellationToken stop)
    {
        int count = ids.Length, size = count * Width;
        var state = new float[size];
        for (int i = 0; i < count; ++i)
        for (int d = 0; d < Width; ++d)
            state[i * Width + d] = _words[ids[i] * Width + d] + _type[d] + _position[i * Width + d];
        LayerNorm(state, _input);
        var q = new float[size];
        var k = new float[size];
        var v = new float[size];
        var mixed = new float[size];
        var expanded = new float[count * Intermediate];
        foreach (var block in _blocks)
        {
            Project(state, q, count, block.Q, stop);
            Project(state, k, count, block.K, stop);
            Project(state, v, count, block.V, stop);
            Attention(count, q, k, v, mixed, stop);
            Project(mixed, q, count, block.Projection, stop);
            LayerNorm(state, block.Attention, q);
            Project(state, expanded, count, block.Up, stop);
            for (int i = 0; i < expanded.Length; ++i) expanded[i] = Gelu(expanded[i]);
            Project(expanded, q, count, block.Down, stop);
            LayerNorm(state, block.Output, q);
        }
        var cls = state[..Width];
        if (!Normalize(cls)) throw new InvalidDataException();
        return cls;
    }
}
