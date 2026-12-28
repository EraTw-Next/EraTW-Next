#nullable enable
using System;
using System.Collections.Generic;

namespace EraTW.Next.GEmuera;

/// <summary>
/// Immutable source location carried by an actor binding. The path is relative
/// to the owning source root; the range is one-based and inclusive.
/// </summary>
public readonly struct ActorBindingSource : IEquatable<ActorBindingSource>
{
    public ActorBindingSource(string relativePath, int startLine, int endLine)
    {
        RelativePath = NormalizeRelativePath(relativePath);
        if (startLine < 1 || endLine < startLine)
            throw new ActorBindingValidationException("INVALID_SOURCE_RANGE");

        StartLine = startLine;
        EndLine = endLine;
    }

    public string RelativePath { get; }
    public int StartLine { get; }
    public int EndLine { get; }

    public bool Equals(ActorBindingSource other) =>
        string.Equals(RelativePath, other.RelativePath, StringComparison.Ordinal) &&
        StartLine == other.StartLine && EndLine == other.EndLine;

    public override bool Equals(object? obj) => obj is ActorBindingSource other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(RelativePath);
            hash = hash * 31 + StartLine;
            hash = hash * 31 + EndLine;
            return hash;
        }
    }

    private static string NormalizeRelativePath(string value)
    {
        if (value is null || value.Length == 0 || value != value.Trim())
            throw new ActorBindingValidationException("INVALID_SOURCE");

        var normalized = value.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) ||
            (normalized.Length > 1 && normalized[1] == ':'))
            throw new ActorBindingValidationException("ABSOLUTE_SOURCE");

        var parts = normalized.Split('/');
        foreach (var part in parts)
        {
            if (part.Length == 0 || part == "." || part == ".." ||
                part.EndsWith(".", StringComparison.Ordinal) ||
                part.EndsWith(" ", StringComparison.Ordinal) ||
                part.IndexOf(':') >= 0)
                throw new ActorBindingValidationException("INVALID_SOURCE");

            foreach (var character in part)
            {
                if (char.IsControl(character))
                    throw new ActorBindingValidationException("INVALID_SOURCE");
            }
        }

        return normalized;
    }
}

/// <summary>
/// Host-independent W4 actor/source/event binding. It contains no world, RNG,
/// save, SQL, file, network, or presentation references.
/// </summary>
public sealed class ActorBinding : IEquatable<ActorBinding>
{
    public ActorBinding(
        int actorNo,
        string author,
        string eventKey,
        long generation,
        string sourceRelativePath,
        int sourceStartLine,
        int sourceEndLine,
        string scopeToken)
        : this(
            actorNo,
            author,
            eventKey,
            generation,
            new ActorBindingSource(sourceRelativePath, sourceStartLine, sourceEndLine),
            scopeToken)
    {
    }

    public ActorBinding(
        int actorNo,
        string author,
        string eventKey,
        long generation,
        ActorBindingSource source,
        string scopeToken)
    {
        if (actorNo < 1)
            throw new ActorBindingValidationException("INVALID_ACTOR");

        ActorNo = actorNo;
        Author = ValidateIdentity(author, "INVALID_AUTHOR");
        EventKey = ValidateEventKey(eventKey);
        if (generation < 0)
            throw new ActorBindingValidationException("INVALID_GENERATION");

        Generation = generation;
        Source = new ActorBindingSource(source.RelativePath, source.StartLine, source.EndLine);
        ScopeToken = ValidateToken(scopeToken, "INVALID_SCOPE");
    }

    public int ActorNo { get; }
    public string Author { get; }
    public string EventKey { get; }
    public long Generation { get; }
    public ActorBindingSource Source { get; }
    public string SourceRelativePath => Source.RelativePath;
    public int SourceStartLine => Source.StartLine;
    public int SourceEndLine => Source.EndLine;
    public string ScopeToken { get; }

    /// <summary>
    /// Rejects a candidate that belongs to another isolated role, event, or scope.
    /// Generation and source are checked separately by callback validation.
    /// </summary>
    public void EnsureSameRoute(ActorBinding candidate)
    {
        if (candidate is null)
            throw new ActorBindingValidationException("INVALID_BINDING");
        if (candidate.ActorNo != ActorNo ||
            !string.Equals(candidate.Author, Author, StringComparison.Ordinal))
            throw new ActorBindingValidationException("CROSS_ACTOR");
        if (!string.Equals(candidate.EventKey, EventKey, StringComparison.Ordinal))
            throw new ActorBindingValidationException("CROSS_EVENT");
        if (!string.Equals(candidate.ScopeToken, ScopeToken, StringComparison.Ordinal))
            throw new ActorBindingValidationException("CROSS_SCOPE");
    }

    /// <summary>
    /// Returns true only for the exact immutable binding in the active generation.
    /// Old, future, cross-role, cross-event, cross-scope, and cross-source callbacks
    /// are all rejected without touching any host state.
    /// </summary>
    public bool IsCurrentCallback(ActorBinding? callback, long currentGeneration)
    {
        return callback is not null &&
               Generation == currentGeneration &&
               callback.Generation == currentGeneration &&
               ActorNo == callback.ActorNo &&
               string.Equals(Author, callback.Author, StringComparison.Ordinal) &&
               string.Equals(EventKey, callback.EventKey, StringComparison.Ordinal) &&
               string.Equals(ScopeToken, callback.ScopeToken, StringComparison.Ordinal) &&
               Source.Equals(callback.Source);
    }

    public bool IsOldGenerationCallback(ActorBinding? callback, long currentGeneration) =>
        callback is not null &&
        callback.Generation < currentGeneration &&
        ActorNo == callback.ActorNo &&
        string.Equals(Author, callback.Author, StringComparison.Ordinal) &&
        string.Equals(EventKey, callback.EventKey, StringComparison.Ordinal) &&
        string.Equals(ScopeToken, callback.ScopeToken, StringComparison.Ordinal) &&
        Source.Equals(callback.Source);

    /// <summary>
    /// Enforces one binding per isolated scope and generation. A second binding
    /// in that slot is rejected; a different role/event is reported explicitly.
    /// </summary>
    public static void EnsureSameGenerationUnique(IEnumerable<ActorBinding> bindings)
    {
        if (bindings is null)
            throw new ArgumentNullException(nameof(bindings));

        var seen = new Dictionary<GenerationKey, ActorBinding>();
        foreach (var binding in bindings)
        {
            if (binding is null)
                throw new ActorBindingValidationException("INVALID_BINDING");

            var key = new GenerationKey(binding.ScopeToken, binding.Generation);
            if (seen.TryGetValue(key, out var previous))
            {
                previous.EnsureSameRoute(binding);
                throw new ActorBindingValidationException("DUPLICATE_GENERATION");
            }

            seen.Add(key, binding);
        }
    }

    public bool Equals(ActorBinding? other)
    {
        return other is not null &&
               ActorNo == other.ActorNo &&
               string.Equals(Author, other.Author, StringComparison.Ordinal) &&
               string.Equals(EventKey, other.EventKey, StringComparison.Ordinal) &&
               Generation == other.Generation &&
               Source.Equals(other.Source) &&
               string.Equals(ScopeToken, other.ScopeToken, StringComparison.Ordinal);
    }

    public override bool Equals(object? obj) => obj is ActorBinding other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var hash = 17;
            hash = hash * 31 + ActorNo;
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(Author);
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(EventKey);
            hash = hash * 31 + Generation.GetHashCode();
            hash = hash * 31 + Source.GetHashCode();
            hash = hash * 31 + StringComparer.Ordinal.GetHashCode(ScopeToken);
            return hash;
        }
    }

    private static string ValidateIdentity(string value, string code)
    {
        if (value is null || value.Length == 0 || value != value.Trim())
            throw new ActorBindingValidationException(code);

        foreach (var character in value)
        {
            if (char.IsControl(character) || character == '/' || character == '\\' || character == ':')
                throw new ActorBindingValidationException(code);
        }

        return value;
    }

    private static string ValidateEventKey(string value)
    {
        if (value is null || value.Length == 0 || value.Length > 512)
            throw new ActorBindingValidationException("INVALID_EVENT");

        foreach (var character in value)
        {
            if (!char.IsLetterOrDigit(character) && character != '_')
                throw new ActorBindingValidationException("INVALID_EVENT");
        }

        return value;
    }

    private static string ValidateToken(string value, string code)
    {
        if (value is null || value.Length == 0 || value.Length > 255 || value != value.Trim())
            throw new ActorBindingValidationException(code);

        foreach (var character in value)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character) ||
                character == '/' || character == '\\' || character == ':')
                throw new ActorBindingValidationException(code);
        }

        return value;
    }

    private readonly struct GenerationKey : IEquatable<GenerationKey>
    {
        public GenerationKey(string scopeToken, long generation)
        {
            ScopeToken = scopeToken;
            Generation = generation;
        }

        private string ScopeToken { get; }
        private long Generation { get; }

        public bool Equals(GenerationKey other) =>
            Generation == other.Generation &&
            string.Equals(ScopeToken, other.ScopeToken, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is GenerationKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (StringComparer.Ordinal.GetHashCode(ScopeToken) * 31) + Generation.GetHashCode();
            }
        }
    }
}

public sealed class ActorBindingValidationException : ArgumentException
{
    public ActorBindingValidationException(string code)
        : base(code)
    {
        Code = code;
    }

    public string Code { get; }
}
