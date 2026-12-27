#nullable enable
using System;
using System.Threading.Tasks;

namespace EraTW.Next.GEmuera;

internal sealed class AuthorRevisionConflictException() : InvalidOperationException(
    "磁盘版本或保存目标已变化。草稿已保留，按 Ctrl+S 核对磁盘内容。");

internal sealed record AuthorProject(string Root, bool Writable, string[] Files, string[] Errors);
internal sealed record AuthorIssue(string Path, int Line, string Severity, string Code, string Message, string Hint);
internal sealed record AuthorScene(string Name, int Line);
internal sealed record AuthorAnalysis(string Status, AuthorIssue[] Diagnostics, AuthorScene[] Scenes,
    string Preview, string Diff, string? Proposal);
internal sealed record AuthorStory(string Root, string Path, string Revision, string Encoding, string Text, AuthorAnalysis Analysis);

/// <summary>One independent, explicitly selected author workspace. No game or native session access.</summary>
internal interface IAuthoringWorkbenchHost : IDisposable
{
    bool Connected { get; }
    Task<AuthorProject> ConnectAsync(string workspace);
    Task<AuthorStory> OpenAsync(string path);
    Task<AuthorAnalysis> ReviewAsync(AuthorStory baseline, string text);
    Task<AuthorStory> SaveAsync(AuthorStory baseline, string text, string proposal);
    void Disconnect();
    Task DrainAsync();
}
