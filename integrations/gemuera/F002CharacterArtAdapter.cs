#nullable enable
using System;

namespace EraTW.Next.GEmuera;

/// <summary>UI-thread adapter for an already selected FONT_AA_49 literal group.</summary>
internal sealed class F002CharacterArtAdapter : IDisposable
{
    public const string ResourceKey = "F002";
    private const string Source = "ERB/口上・メッセージ関連/個人口上/049 Satori [さとり]/天空录觉/FONT_AA(通用字符画).erb";
    private const string SourceSha256 = "468ccdd062de132c80746b8cbc42b881f8204e090ee562dad82c32160379eb85";

    private readonly CharacterArtPopup _popup = new();
    private ActorBinding? _binding;
    private int _eventArgument, _page;

    public long Generation => _popup.Generation;
    public bool IsVisible => _popup.IsVisible;
    public string? PopupText => _popup.Text;

    /// <summary>
    /// Owner only. Reserve a strictly newer generation before requesting the resource.
    /// The host supplies the trusted source identity and executed span, not a CASE guess.
    /// Returns a one-based resource page, or null on rejection (including UNVERIFIED).
    /// </summary>
    public int? Begin(ActorBinding binding, int eventArgument, string sourceSha256)
    {
        if (binding is null || binding.ActorNo != 49 || binding.SourceRelativePath != Source ||
            !string.Equals(sourceSha256, SourceSha256, StringComparison.OrdinalIgnoreCase)) return null;

        // character_art.py _static_pages: inclusive source lines, not selector values.
        int? page = (eventArgument, binding.SourceStartLine, binding.SourceEndLine) switch
        {
            (1001, 94, 132) => 4,
            (1002, 134, 172) => 5,
            (1003, 174, 217) => 6,
            (1004, 219, 247) => 7,
            (351, 515, 547) => 19,
            (351, 549, 580) => 20,
            (351, 582, 619) => 21,
            _ => null
        };
        if (!page.HasValue || !AdvanceGeneration(binding.Generation)) return null;
        _binding = binding;
        _eventArgument = eventArgument;
        _page = page.Value;
        return page;
    }

    private bool IsCurrent(ActorBinding callback, int eventArgument) =>
        _binding is not null && _eventArgument == eventArgument &&
        _binding.IsCurrentCallback(callback, Generation);

    // The popup also enforces F002 pages 1..174 and a single show per generation.
    public bool Show(ActorBinding callback, int eventArgument, int page, string text) =>
        IsCurrent(callback, eventArgument) && page == _page &&
        _popup.Show(callback.Generation, ResourceKey, page, text);

    public bool Close(ActorBinding callback, int eventArgument) => End(callback, eventArgument, false);
    public bool Skip(ActorBinding callback, int eventArgument) => End(callback, eventArgument, true);

    private bool End(ActorBinding callback, int eventArgument, bool skip)
    {
        if (!IsCurrent(callback, eventArgument)) return false;
        _binding = null; // Cancel even if the page has not arrived yet.
        return !IsVisible || (skip ? _popup.Skip(Generation) : _popup.Close(Generation, "close"));
    }

    // Owner-only invalidation barrier; the next Begin must use a later generation.
    public bool AdvanceGeneration(long generation)
    {
        if (!_popup.AdvanceGeneration(generation)) return false;
        _binding = null;
        return true;
    }

    public void Dispose()
    {
        _binding = null;
        _popup.Dispose();
    }
}
