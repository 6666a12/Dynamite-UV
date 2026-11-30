using System.Diagnostics;
using System.Runtime.CompilerServices;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Storyboard.Sdk;

public enum BuildStatus { Succeeded, Failed, Cancelled }
public enum BuildPhase { Input, Generate, Serialize, SourceCheck, PackCheck, Publish, Cleanup }
public enum OutputScope { AttachmentPreflight, BoundChartPreflight }

public sealed record SourceCall(string File, int Line);
public sealed record BuildDiagnostic(BuildPhase Phase, StoryboardDiagnostic Detail, SourceCall? AuthorCall, SourceCall? RelatedAuthorCall);
public sealed record OutputAsset(string Id, string SourceRelativePath, string ScriptRelativePath);
public sealed record BuildOutput(OutputScope Scope, string RootDirectory, string ScriptRelativePath, string? ChartId,
    IReadOnlyList<OutputAsset> Assets, StoryboardWorkingSet? WorkingSet);
public sealed record BuildResult(BuildStatus Status, BuildOutput? Output, IReadOnlyList<BuildDiagnostic> Diagnostics);

public sealed class StoryboardAuthoringException : Exception
{
    internal StoryboardAuthoringException(BuildDiagnostic diagnostic) : base(diagnostic.Detail.Message) => Diagnostic = diagnostic;
    public BuildDiagnostic Diagnostic { get; }
}

internal sealed class BuildState(string projectDirectory, CancellationToken cancellation)
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private int _authoring;
    private BuildDiagnostic? _firstError;
    private readonly Dictionary<string, string?> _physicalSourceDirectories = new(StringComparer.Ordinal);
    private string? _physicalProject;
    internal string ProjectDirectory { get; } = projectDirectory;
    internal CancellationToken Cancellation { get; } = cancellation;
    internal BuildDiagnostic? FirstError => Volatile.Read(ref _firstError);
    internal void BeginAuthoring() => Volatile.Write(ref _authoring, 1);
    internal void EndAuthoring() => Volatile.Write(ref _authoring, 0);
    internal void Record(BuildDiagnostic diagnostic) => Interlocked.CompareExchange(ref _firstError, diagnostic, null);

    internal void AssertAuthoring()
    {
        AssertThread();
        if (Volatile.Read(ref _authoring) == 0 || !ReferenceEquals(AuthorErrors.Current.Value, this))
            throw AuthorErrors.Create(BuildPhase.Generate, "This authoring handle is not inside its own Build callback.");
        Cancellation.ThrowIfCancellationRequested();
    }

    internal void AssertThread()
    {
        if (_thread == Environment.CurrentManagedThreadId) return;
        var error = AuthorErrors.Create(BuildPhase.Generate, "Storyboard authoring handles may only be used on the invoking thread.");
        if (Volatile.Read(ref _authoring) != 0) Record(error.Diagnostic);
        throw error;
    }

    internal SourceCall? FindSource(StackTrace trace)
    {
        foreach (var frame in trace.GetFrames())
        {
            if (frame.GetMethod()?.DeclaringType?.Assembly == typeof(BuildState).Assembly || frame.GetFileLineNumber() <= 0 ||
                frame.GetFileName() is not { } source || !Path.IsPathFullyQualified(source)) continue;
            if (StoryboardLocalFiles.Within(ProjectDirectory, source))
                return new(Path.GetRelativePath(ProjectDirectory, source).Replace('\\', '/'), frame.GetFileLineNumber());
            // Debug info can retain a symlinked checkout spelling even when the supplied project
            // root is physical. Only do this best-effort lookup on the build thread.
            if (_thread == Environment.CurrentManagedThreadId && TryPhysicalSource(source) is { } relative)
                return new(relative, frame.GetFileLineNumber());
        }
        return null;
    }

    private string? TryPhysicalSource(string source)
    {
        var directory = Path.GetDirectoryName(source);
        if (directory is null) return null;
        if (!_physicalSourceDirectories.TryGetValue(directory, out var resolved))
        {
            try { resolved = BuildDirectories.PhysicalPath(BuildFiles.LocalFullPath(directory)); }
            catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException) { }
            _physicalSourceDirectories.Add(directory, resolved);
        }
        if (resolved is null) return null;
        try { _physicalProject ??= BuildDirectories.PhysicalPath(ProjectDirectory); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
        return StoryboardLocalFiles.Within(_physicalProject, resolved)
            ? Path.GetRelativePath(_physicalProject, Path.Combine(resolved, Path.GetFileName(source))).Replace('\\', '/')
            : null;
    }
}

internal static class AuthorCallbacks
{
    internal static void RequireSynchronous(Delegate? callback, string name, SourceCall? call = null, string? id = null)
    {
        if (callback is null) throw SceneChecks.Error($"{name} requires a callback.", call, id: id);
        // Check every target before invoking any part of a multicast delegate.
        foreach (var target in callback.GetInvocationList())
            if (target.Method.IsDefined(typeof(AsyncStateMachineAttribute), inherit: false))
                throw SceneChecks.Error($"{name} callback must be synchronous; async void is not supported.", call, id: id);
    }

    internal static void InvokeBody<T>(Action<T> body, T builder, string name, SourceCall? call, string id)
    {
        try { body(builder); }
        catch (Exception error) when (error is not (OutOfMemoryException or StackOverflowException or AccessViolationException))
        {
            var state = AuthorErrors.Current.Value!;
            if (state.FirstError is null && (error is not OperationCanceledException || !state.Cancellation.IsCancellationRequested))
            {
                var source = state.FindSource(new StackTrace(error, fNeedFileInfo: true)) ?? call;
                // The author can catch the original exception, but no partial draft may be published.
                state.Record(new(BuildPhase.Generate, new("UVSDK003", source?.File ?? "<sdk>", source?.Line ?? 0,
                    0, id, $"{name} callback failed: {error.Message}"), source, source == call ? null : call));
            }
            throw;
        }
    }
}

internal static class AuthorErrors
{
    internal static readonly AsyncLocal<BuildState?> Current = new();

    internal static SourceCall? Capture() => Current.Value?.FindSource(new StackTrace(fNeedFileInfo: true));

    internal static StoryboardAuthoringException Record(BuildDiagnostic diagnostic)
    {
        Current.Value?.Record(diagnostic);
        return new(diagnostic);
    }

    internal static StoryboardAuthoringException Create(BuildPhase phase, string message, SourceCall? call = null,
        SourceCall? related = null, string? objectId = null)
    {
        call ??= Capture();
        var diagnostic = new BuildDiagnostic(phase, new(Code(phase), call?.File ?? "<sdk>", call?.Line ?? 0,
            0, objectId, message), call, related);
        Current.Value?.Record(diagnostic);
        return new(diagnostic);
    }

    internal static string Code(BuildPhase phase) => phase switch
    {
        BuildPhase.Input => "UVSDK001",
        BuildPhase.Generate => "UVSDK002",
        BuildPhase.Publish => "UVSDK005",
        _ => "UVSDK004",
    };
}
