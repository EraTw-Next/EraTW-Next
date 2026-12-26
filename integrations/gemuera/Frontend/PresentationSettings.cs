#nullable enable
using System;
using System.IO;
using System.Text.Json;

namespace EraTW.Next.GEmuera;

internal sealed record PresentationPreferences
{
    public WindowMediaLayout MediaLayout { get; init; } = WindowMediaLayout.Default;
    public WindowMediaLayout ArtLayout { get; init; } = new(.14f, .16f, 1, 1, DockEdge.None);
    public int PrivacyKey { get; init; } = 10;
    public bool PrivacyCurtain { get; init; }
    public bool ClipMuted { get; init; }
    public string? BootVideo { get; init; }
    public bool ShowBootHint { get; init; } = true;
    public float MediaVolume { get; init; } = .7f;

    internal PresentationPreferences Normalized() => this with
    {
        MediaLayout = MediaLayout.Normalized(),
        ArtLayout = ArtLayout.Normalized(),
        PrivacyKey = PrivacyKey is >= 6 and <= 10 or 12 ? PrivacyKey : 10,
        MediaVolume = float.IsFinite(MediaVolume) ? Math.Clamp(MediaVolume, 0, 1) : .7f
    };
}

internal interface IPresentationSettings
{
    PresentationPreferences Current { get; }
    event Action<PresentationPreferences>? Changed;
    void Update(PresentationPreferences value);
}

/// <summary>One local UI profile, independent of game roots, native saves and the journal.</summary>
internal sealed class PresentationSettings : IPresentationSettings
{
    private readonly string _path;
    public PresentationPreferences Current { get; private set; } = new();
    public event Action<PresentationPreferences>? Changed;
    public event Action<string>? SaveFailed;

    public PresentationSettings(string path)
    {
        _path = Path.GetFullPath(path);
        try
        {
            if (File.Exists(_path))
                Current = JsonSerializer.Deserialize<PresentationPreferences>(File.ReadAllText(_path))?.Normalized() ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Keep defaults in memory. Do not replace a damaged profile until a deliberate change.
        }
    }

    public void Update(PresentationPreferences value)
    {
        var next = value.Normalized();
        if (Current == next) return;
        Current = next;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(next));
            File.Move(temp, _path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SaveFailed?.Invoke(ex.Message);
        }
        Changed?.Invoke(next);
    }
}
