namespace DynamiteUniverse.Storyboard.Sdk;

/// <summary>Final UVSB text plus optional diagnostics provenance. Publication never rewrites it.</summary>
internal sealed record BuildSource(string Text, IReadOnlyDictionary<int, SourceCall>? Calls = null);
