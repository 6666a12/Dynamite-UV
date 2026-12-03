using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DynamiteUniverse.Storyboard.Text;

/// <summary>An explicitly selected local Python and trusted author rasterizer. Neither participates in the game.</summary>
public sealed record TextToolchain(string Python, string Script);

/// <summary>Offline author-side front end. The generated directory must not already exist.</summary>
public static class TextBake
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static async Task<BakedText> RunAsync(string projectDirectory, string outputDirectory,
        TextToolchain tools, IReadOnlyList<TextLine> lines, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(lines);
        if (!Path.IsPathFullyQualified(projectDirectory) || !Path.IsPathFullyQualified(tools.Python) ||
            !Path.IsPathFullyQualified(tools.Script) || !File.Exists(tools.Python) || !File.Exists(tools.Script))
            throw new ArgumentException("Use absolute paths to the project, local Python executable and text rasterizer script.");
        TextKeys.CheckOutputDirectory(outputDirectory);
        var root = Path.GetFullPath(projectDirectory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var destination = Path.Combine(root, outputDirectory);
        if (File.Exists(destination) || Directory.Exists(destination)) throw new IOException($"Text output already exists: {destination}");
        if (lines.Count is < 1 or > 128) throw new ArgumentException("A bake needs 1–128 lines.");
        var normalized = lines.Select(Normalize).ToArray();
        if (normalized.Select(row => row.Id).Distinct(StringComparer.Ordinal).Count() != normalized.Length)
            throw new ArgumentException("Text line IDs must be unique.");

        cancellation.ThrowIfCancellationRequested();
        var scratch = Path.Combine(root, ".uv-text-stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            var request = Path.Combine(scratch, "request.json");
            var rendered = Directory.CreateDirectory(Path.Combine(scratch, "rendered")).FullName;
            var requestBytes = JsonSerializer.SerializeToUtf8Bytes(new { Version = 1, Lines = normalized }, Json);
            await File.WriteAllBytesAsync(request, requestBytes, cancellation).ConfigureAwait(false);
            await Rasterize(root, request, rendered, tools, cancellation).ConfigureAwait(false);
            var manifestPath = Path.Combine(rendered, "manifest.json");
            if (!File.Exists(manifestPath) || new FileInfo(manifestPath).Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Text rasterizer did not return a bounded manifest.");
            var manifest = JsonSerializer.Deserialize<BakeManifest>(await File.ReadAllBytesAsync(manifestPath, cancellation)
                .ConfigureAwait(false), Json) ?? throw new InvalidDataException("Text rasterizer returned an empty manifest.");
            var baked = BakedText.Validate(outputDirectory, manifest, normalized.Select(n => n.Id).ToArray(), rendered);
            await File.WriteAllTextAsync(Path.Combine(rendered, "layers.tsv"), baked.ToTsv(), new UTF8Encoding(false), cancellation)
                .ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(rendered, destination);
            return baked;
        }
        finally
        {
            Directory.Delete(scratch, recursive: true);
        }
    }

    private static async Task Rasterize(string project, string request, string rendered, TextToolchain tools, CancellationToken cancellation)
    {
        var start = new ProcessStartInfo(tools.Python)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        start.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var arg in new[] { "-B", tools.Script, "--project", project, "--request", request, "--output", rendered })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Could not start the text rasterizer.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            await process.WaitForExitAsync().ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException("The local text rasterizer did not finish in three minutes.");
        }
        var output = await stdout.ConfigureAwait(false);
        var error = await stderr.ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new InvalidDataException($"Text rasterizer exited with {process.ExitCode}: {(string.IsNullOrWhiteSpace(error) ? output : error).Trim()}");
    }

    private static WireLine Normalize(TextLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        TextKeys.Check(line.Id);
        if (!Enum.IsDefined(line.Alignment) || line.RasterScale is not (1 or 2) || line.Spans is not { Length: >= 1 and <= 64 })
            throw new ArgumentException($"Line '{line.Id}' needs a valid alignment, 1x/2x scale, and 1–64 spans.");
        var spans = line.Spans.Select(span =>
        {
            TextKeys.Check(span.Id);
            var type = span.Type ?? line.Type;
            if (type?.Font is null || string.IsNullOrEmpty(span.Text) || !double.IsFinite(type.Size) ||
                !double.IsFinite(type.Tracking) || !double.IsFinite(type.BaselineOffset))
                throw new ArgumentException($"Line '{line.Id}', span '{span.Id}': explicit font, nonempty text and finite type metrics are required.");
            var font = type.Font.ProjectPath;
            if (!TextKeys.RelativePath(font) ||
                !(Path.GetExtension(font).Equals(".ttf", StringComparison.OrdinalIgnoreCase) ||
                  Path.GetExtension(font).Equals(".otf", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"Line '{line.Id}', span '{span.Id}': font must be a project-relative .ttf or .otf path.");
            return new WireSpan(span.Id, span.Text, font, type.Size, type.Tracking, type.BaselineOffset,
                Layers(span.Paint ?? line.Paint), type.Axes.Count == 0 ? null : type.Axes.ToArray());
        }).ToArray();
        if (spans.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != spans.Length)
            throw new ArgumentException($"Line '{line.Id}' repeats a span ID.");
        return new(line.Id, line.Alignment.ToString().ToLowerInvariant(), line.RasterScale, Layers(line.Back), spans, Layers(line.Front));
    }

    private static WireLayer[] Layers(PaintStack stack) => stack.Layers.Select(layer => new WireLayer(layer.Id,
        layer.Kind == PaintKind.InnerStroke ? "inner-stroke" : layer.Kind.ToString().ToLowerInvariant(),
        layer.Color.ToString(), layer.EndColor.ToString(), layer.Radius, layer.Dx, layer.Dy,
        layer.Space.ToString().ToLowerInvariant(), layer.Independent,
        layer.Stops?.Select(stop => new WireStop(stop.At, stop.Color.ToString())).ToArray(),
        layer.Vector is { } v ? [v.X0, v.Y0, v.X1, v.Y1] : null,
        layer.Texture, layer.Fit?.ToString().ToLowerInvariant(), layer.PatternKind?.ToString().ToLowerInvariant(),
        layer.Period, layer.Strength)).ToArray();

    private sealed record WireLine(string Id, string Align, int Scale, WireLayer[] Back, WireSpan[] Spans, WireLayer[] Front);
    private sealed record WireSpan(string Id, string Text, string Font, double Size, double Tracking, double BaselineOffset,
        WireLayer[] Layers, FontAxis[]? Axes);
    private sealed record WireStop(double At, string Color);
    private sealed record WireLayer(string Id, string Kind, string Color, string EndColor, double Radius, double Dx, double Dy,
        string Space, bool Independent, WireStop[]? Stops, double[]? Vector, string? Texture, string? Fit, string? Pattern,
        double? Period, double? Strength);
}
