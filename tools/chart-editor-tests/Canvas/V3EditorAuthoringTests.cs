using DynamiteUniverse.ChartEditor.Core;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Chart.V2;
using DynamiteUniverse.Shared.Chart.V3;
using static EditorTestSupport;

internal static class V3EditorAuthoringTests
{
    internal static void Run() => WithExternalResources((root, audio, _) =>
    {
        var session = new EditorDocumentSession();
        var document = session.CreateDraft(BuildDraftRequest(audio) with { FormatVersion = V2Format.MotionVersion, InitialBpm = 240 });
        Check(document.FormatVersion == V2Format.MotionVersion && document.SelectedChart.FormatVersion == V2Format.MotionVersion,
            "v3 draft uses the chosen major in both records");
        session.Save(Path.Combine(root, "empty"));
        Check(EditorPackageRepository.Open(Path.Combine(root, "empty")).SelectedChart.Notes.Count == 0, "empty v3 draft saves and strictly reopens for authoring");

        document.Execute(new AddScrollCommand(B(0), -1));
        document.Execute(new AddScrollCommand(B(5), 1));
        document.Execute(new EditScrollCommand(B(0), B(0), -1, V2ScrollCurve.Hold));
        var note = new EditableNote { Id = "ribbon", Type = V2NoteType.Hold, Track = EditorTrack.Center, Time = B(4), Center = 2, Width = 1 };
        var node = new EditablePathNode { Id = "tail", Time = B(7), Center = 2, Width = 1, Judge = true };
        note.Nodes.Add(node);
        document.Execute(new AddNoteCommand(note));

        var speed = V3MotionTrackText.Parse("-1/3  1");
        var whole = V3MotionTrackText.Parse("-1/4  0.25  Custom  t^2\n0  1");
        var head = V3MotionTrackText.Parse("0  0.5");
        var tail = V3MotionTrackText.Parse("0  -1");
        document.Execute(new SetV3MotionTrackCommand(note.Key, V3EditorMotionTrack.Speed, speed));
        document.Execute(new SetV3MotionTrackCommand(note.Key, V3EditorMotionTrack.Position, whole));
        document.Execute(new SetV3MotionTrackCommand(note.Key, V3EditorMotionTrack.HeadPosition, head));
        document.Execute(new SetV3MotionTrackCommand(note.Key, V3EditorMotionTrack.NodePosition, tail, node.Key));
        document.Undo();
        Check(document.RequireTestNote("ribbon").Nodes[0].PositionKeys.Count == 0, "v3 node position is one undo unit");
        document.Redo();
        var version = document.ChangeVersion;
        var invalid = V3MotionTrackText.Parse("0  65");
        ExpectException<V2DiagnosticException>(() => document.Execute(new SetV3MotionTrackCommand(note.Key, V3EditorMotionTrack.Speed, invalid)),
            "invalid v3 motion edit is rejected");
        Check(document.ChangeVersion == version && document.RequireTestNote("ribbon").SpeedKeys.SequenceEqual(speed), "rejected v3 edit preserves data and history");
        Check(V3MotionTrackText.Parse(V3MotionTrackText.Format(whole)).SequenceEqual(whole), "v3 motion text round-trips exact offsets and custom easing");
        ExpectException<FormatException>(() => V3MotionTrackText.Parse("0  0\n-1/4  1"), "text draft rejects out-of-order keys");
        ExpectException<FormatException>(() => V3MotionTrackText.Parse("0  0  Custom  t"), "text draft rejects a final outgoing segment");

        session.Save(Path.Combine(root, "charted"));
        var reopened = EditorPackageRepository.Open(Path.Combine(root, "charted"));
        var source = reopened.BuildChartSnapshot(reopened.SelectedChartId);
        var path = (V2PathNote)source.NotesCenter.Single();
        Check(source.FormatVersion == V2Format.MotionVersion && source.FormatMinor == 0 && source.ScrollSpeeds[0].Value == -1 &&
            path.SpeedKeys.SequenceEqual(speed) && path.PositionKeys.SequenceEqual(whole) && path.HeadPositionKeys.SequenceEqual(head) &&
            path.Nodes[0].PositionKeys.SequenceEqual(tail), "v3 saves and reloads signed Scroll and all four motion target types");
        ExpectException<InvalidOperationException>(() => EditorDocument.FromPackage(null, reopened.BuildPackSnapshot(),
            new Dictionary<string, V2Chart> { [source.ChartId] = source with { FormatVersion = V2Format.FormatVersion } }), "mixed format author document is rejected");
        var v2 = CreateCleanDocument("compare", "hard", "Compare", "Author");
        var v2Pack = v2.BuildPackSnapshot() with { FormatMinor = V2Format.CustomCurvesMinor };
        var v21 = EditorDocument.FromPackage(null, v2Pack, new Dictionary<string, V2Chart>
        {
            [v2.SelectedChartId] = v2.BuildChartSnapshot(v2.SelectedChartId) with { FormatMinor = V2Format.CustomCurvesMinor },
        });
        AddTap(v21, "v21-tap");
        var clipboard = new EditorNoteClipboard();
        clipboard.Copy(reopened, [path.Id]);
        ExpectException<InvalidOperationException>(() => clipboard.Paste(v2, B(0)), "v3 clipboard cannot convert to v2");
        ExpectException<InvalidOperationException>(() => clipboard.Paste(v21, B(0)), "v3 clipboard cannot convert to v2.1");
        var clipboardId = clipboard.Paste(reopened, B(10)).Single();
        clipboard.Copy(v21, ["v21-tap"]);
        ExpectException<InvalidOperationException>(() => clipboard.Paste(reopened, B(0)), "v2.1 clipboard cannot convert to v3");
        Check(reopened.RequireTestNote(clipboardId).Nodes[0].PositionKeys.SequenceEqual(tail), "v3 clipboard preserves authored node motion");
        reopened.Execute(new CopyChartCommand(source.ChartId, "copy", "charts/copy.json"));
        Check(reopened.SelectedChart is { FormatVersion: V2Format.MotionVersion } &&
            reopened.RequireTestNote(path.Id).HeadPositionKeys.SequenceEqual(head), "v3 duplicate difficulty preserves format and tracks");
        var form = new EditorCreateForm("editor.new-project", "New Project", "Community Artist", audio,
            "empty-diff", (int)V2Difficulty.Mega, "", 13, false, "Community Charter", 240, 0, null);
        var prepared = session.PrepareDifficultyAsync(new(form, CopyScroll: true)).GetAwaiter().GetResult();
        session.AddDifficulty(prepared);
        Check(session.Document!.SelectedChart is { FormatVersion: V2Format.MotionVersion } created && created.ScrollSpeeds[0].Value == -1,
            "new difficulty inherits v3 and optional signed Scroll");
        Projection(source);
    });

    private static void Projection(V2Chart source)
    {
        var adapted = V2RuntimeAdapter.Adapt(source);
        var motion = V3MotionMap.For(adapted.Metadata)!;
        var plan = new EditorStaticStagePlan();
        var notes = adapted.RuntimeChart.AllNotes.ToArray();
        var head = notes.Single(n => n.Type == NoteType.HoldHead);
        Check(Math.Abs(motion.PositionOffset(head, 4) - 1.5) < 1e-8, "v3 stage sees whole + head animation at the authored head");
        plan.SetSource(notes, adapted.Metadata);
        plan.Refresh(true, EditorStaticViewport.Unbounded, 4, 1);
        Check(plan.Links.Count > 0 && plan.Links.All(link => link.From.Remaining >= 0 && link.To.Remaining >= 0) &&
            Math.Abs(plan.Links.Min(link => link.From.Note.Second) - 4) < 1e-6 && plan.Links.Any(link => link.To.Note.Second > 6.9),
            "v3 Hold starts at its head without a folded source gap");
        Check(plan.Bodies.Any(b => b.Note.Id == head.Id && Math.Abs(b.Note.Position - 3) < 1e-8),
            "v3 static note bounds use the composed animated center");
        var folded = V2RuntimeAdapter.Adapt(source with { ScrollSpeeds =
            [new() { Time = B(0), Value = 1, CurveToNext = V2ScrollCurve.Hold }, new() { Time = B(5), Value = -1, CurveToNext = V2ScrollCurve.Hold },
                new() { Time = B(7), Value = 1 }] });
        var distance = GameplayStageGeometry.BaseFallSpeedPx * .5;
        Check(!V3EditorStageProjection.TryPlace(folded.Metadata, Track.Center, distance, 4, 1, 16, false, out _),
            "v3 unique-only inverse still rejects multiple visible beats for marquee");
        var resolved = V3EditorStageProjection.ResolvePlacements(folded.Metadata, Track.Center, distance, 4, 1, 16, false);
        Check(resolved.Candidates.Count == 3 && !resolved.HasPlateau && !resolved.TooManyCandidates &&
            Math.Abs(folded.Metadata.BpmTimeline.RuntimeSecondsAt(resolved.Candidates[0]) - 4.5) < 1e-6 &&
            resolved.Candidates.Zip(resolved.Candidates.Skip(1)).All(pair => pair.First < pair.Second),
            "v3 placement exposes all visible branches ordered from the playhead");
        var plateau = V2RuntimeAdapter.Adapt(source with { ScrollSpeeds =
            [new() { Time = B(0), Value = 1, CurveToNext = V2ScrollCurve.Hold }, new() { Time = B(5), Value = 0, CurveToNext = V2ScrollCurve.Hold },
                new() { Time = B(7), Value = 1 }] });
        var stopped = V3EditorStageProjection.ResolvePlacements(plateau.Metadata, Track.Center,
            GameplayStageGeometry.BaseFallSpeedPx, 4, 1, 16, false);
        Check(stopped.Candidates.Count == 2 && stopped.HasPlateau && !stopped.TooManyCandidates &&
            stopped.Candidates[0] == B(5) && stopped.Candidates[1] == B(7),
            "v3 zero-speed interval is reported alongside its real boundary candidates");
        var explicitBeat = ExactBarTime.FromFraction(13, 3);
        Check(V3EditorStageProjection.TryPlace(folded.Metadata, Track.Center, 0, explicitBeat.ToDouble(), 1, 16, true, out var explicitResult, explicitBeat) &&
            explicitResult == explicitBeat, "rail chooses the exact timeline beat even if it is off grid");
        Check(V3EditorStageProjection.TryRetime(folded.Metadata, head, distance, 4, 1, out var beat) && Math.Abs(beat - 4.5) < 1e-8,
            "v3 retime chooses the existing note's original branch");
        Check(!V3EditorStageProjection.TryRetime(folded.Metadata, head, distance * 3, 4, 1, out _),
            "v3 retime does not jump branches when the original branch has no solution");
        var defaultSpeed = V2RuntimeAdapter.Adapt(source with { ScrollSpeeds = [] });
        var outOfRange = V3EditorStageProjection.ResolvePlacements(defaultSpeed.Metadata, Track.Center,
            4e12, 4, 1, 16, false);
        Check(outOfRange.Candidates.Count == 0,
            "v3 stage omits inverse candidates whose audio seconds exceed the format limit");
    }

    private static ExactBarTime B(int n) => ExactBarTime.FromFraction(n, 1);
}
