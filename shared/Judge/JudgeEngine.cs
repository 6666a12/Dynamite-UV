using DynamiteUniverse.Shared.Chart;

namespace DynamiteUniverse.Shared.Judge;

/// <summary>判定等级（规格书 §6.4，原文拼写 Perfect）。</summary>
public enum JudgeGrade
{
    Perfect,
    Great,
    Good,
    Miss,
}

/// <summary>偏移细分（§6.4 Early/Late，用于偏移提示）。</summary>
public enum HitTiming
{
    Exact,
    Early,
    Late,
}

/// <summary>Original internal result states, kept separately from the four visible grades.</summary>
public enum JudgeResolution
{
    Pending = 0,
    AutoMiss = 1,
    InputMiss = 2,
    Good = 3,
    Great = 4,
    Perfect = 5,
}

/// <summary>社区版计分类别。</summary>
public enum ScoreCategory
{
    Tap,
    Burst,  // §7.1 原名；现承载 Drag（T2 绿条）计分
    Chain,  // §7.1 原名；现行类型映射下不产生（保留以维持 §7 数值表完整）
    Mine,
    HoldStart,
    HoldEnd,
    HoldHolding,
    MixerStart,
    MixerHolding,
}

/// <summary>判定单元种类：Input=需玩家输入；Auto=自动命中；HoldPoint=按住期间判定点；
/// Contact=接触判定（Drag：按住经过即中，不按即 Miss）；Mine=不碰给分。</summary>
public enum UnitKind
{
    Input,
    Auto,
    HoldPoint,
    HoldEnd,
    Contact,
    Mine,
}

/// <summary>谱面结构展开出的最小判定单元。</summary>
public sealed class JudgeUnit
{
    public required double Time { get; init; }
    public required ScoreCategory Category { get; init; }
    public required Track Track { get; init; }
    public required int NoteId { get; init; }
    public required UnitKind Kind { get; init; }
    /// <summary>Head note id for Hold/Mixer units; null for ordinary units.</summary>
    public int? SustainHeadId { get; init; }
    /// <summary>判定窗口倍率（EX-Tap &gt; 1，其余 1）。</summary>
    public double WindowScale { get; init; } = 1.0;
    /// <summary>
    /// EX-Tap（T5）二值判定：窗内一律 Perfect，出窗即输入 Miss（原版 Burst 无 GR/GD 档）。
    /// </summary>
    public bool IsExTap { get; init; }
    /// <summary>是否改变 Combo。</summary>
    public bool AffectsCombo { get; init; } = true;
    /// <summary>是否计入 P/Great/Good/Miss。</summary>
    public bool AffectsJudgeCounts { get; init; } = true;
    public bool Judged { get; set; }
}

/// <summary>持续 Note 的共享结算规则。</summary>
public static class SustainJudgementRules
{
    public readonly record struct Settlement(
        JudgeUnit Unit, JudgeGrade Grade, HitTiming Timing);

    /// <summary>A frozen D4-C Hold contact-loss interval.</summary>
    public readonly record struct HoldContactLoss(
        double LostAt, double GraceDuration, double Deadline);

    /// <summary>
    /// Freezes Hold grace at first contact loss. Later BPM changes must not move the deadline.
    /// </summary>
    public static HoldContactLoss BeginHoldContactLoss(
        double lostAt, double bpmAtLoss, JudgeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!double.IsFinite(lostAt))
            throw new ArgumentOutOfRangeException(nameof(lostAt));
        var duration = settings.HoldContactGraceSeconds(bpmAtLoss);
        return new HoldContactLoss(lostAt, duration, lostAt + duration);
    }

    /// <summary>D4-C settles at the tail or frozen deadline, whichever occurs first.</summary>
    public static double HoldSettlementTime(double tailTime, HoldContactLoss loss) =>
        Math.Min(tailTime, loss.Deadline);

    /// <summary>Whether the frozen deadline permanently breaks the Hold before its tail.</summary>
    public static bool ShouldBreakHold(double currentTime, double tailTime,
        HoldContactLoss loss) => loss.Deadline < tailTime && currentTime >= loss.Deadline;

    /// <summary>
    /// A short Hold's tail must wait for the head's legal late window, just like its body nodes.
    /// A successful late head may resolve an already-passed tail; a failed head is settled by
    /// FailRemainingHold. Presentation rounding and frame timing never narrow the head window.
    /// </summary>
    public static JudgeResult? JudgeHoldTail(double tailTime, double currentTime,
        bool startResolved, bool holding, bool broken, HoldContactState contact,
        JudgeEngine engine, double windowScale = 1.0)
    {
        if (currentTime < tailTime || !startResolved)
            return null;
        if (!broken && contact.ContactLostAt is { } releaseTime)
            return engine.Judge(tailTime, Math.Min(releaseTime, tailTime), windowScale);
        return new JudgeResult(!broken && holding ? JudgeGrade.Perfect : JudgeGrade.Miss,
            HitTiming.Exact, 0.0,
            !broken && holding ? JudgeResolution.Perfect : JudgeResolution.AutoMiss);
    }

    /// <summary>
    /// Hold 头 Miss 后，立即将该 Hold 的所有剩余节点判为 Miss。
    /// 返回本次新结算的单元，供客户端同步已判定的理论满分统计。
    /// </summary>
    public static IReadOnlyList<JudgeUnit> FailRemainingHold(
        IEnumerable<JudgeUnit> units, int headId, JudgeEngine engine)
    {
        var failed = new List<JudgeUnit>();
        foreach (var unit in units)
        {
            if (unit.Judged || unit.SustainHeadId != headId ||
                unit.Category is not (ScoreCategory.HoldHolding or ScoreCategory.HoldEnd))
                continue;
            engine.Apply(unit.Category, JudgeGrade.Miss,
                unit.AffectsCombo, unit.AffectsJudgeCounts,
                JudgeResolution.AutoMiss);
            unit.Judged = true;
            failed.Add(unit);
        }
        return failed;
    }

    /// <summary>
    /// 提前断条时，尾按首次失联时刻评级。旧合同保持未结算中间节点全 Miss；
    /// 连续回放时，粗帧内在结算时刻之前经过的节点仍为 Perfect。
    /// </summary>
    public static IReadOnlyList<Settlement> SettleReleasedHold(
        IEnumerable<JudgeUnit> units, int headId, double releaseTime,
        JudgeEngine engine, double? perfectPointsBefore = null)
    {
        var settled = new List<Settlement>();
        foreach (var unit in units)
        {
            if (unit.Judged || unit.SustainHeadId != headId ||
                unit.Category is not (ScoreCategory.HoldHolding or ScoreCategory.HoldEnd))
                continue;

            JudgeGrade grade;
            JudgeResolution resolution;
            HitTiming timing;
            if (unit.Category == ScoreCategory.HoldEnd)
            {
                // A release reported after the tail is still a successful hold-through;
                // judge it at the tail rather than turning the late event into a miss.
                var judgedReleaseTime = Math.Min(releaseTime, unit.Time);
                var result = engine.Judge(unit.Time, judgedReleaseTime, unit.WindowScale);
                grade = result.Grade;
                resolution = result.Resolution;
                timing = result.Timing;
            }
            else
            {
                // A coarse frame can discover a break after passing real scored nodes.
                // Points in contact or frozen grace (strictly before settlement) already count.
                var passed = perfectPointsBefore is { } cutoff && unit.Time < cutoff;
                grade = passed ? JudgeGrade.Perfect : JudgeGrade.Miss;
                resolution = passed ? JudgeResolution.Perfect : JudgeResolution.AutoMiss;
                timing = HitTiming.Exact;
            }

            engine.Apply(unit.Category, grade, unit.AffectsCombo,
                unit.AffectsJudgeCounts, resolution);
            unit.Judged = true;
            settled.Add(new Settlement(unit, grade, timing));
        }
        return settled;
    }
}

/// <summary>
/// Runtime Hold contact tracking. The first loss freezes the grace interval at the loss-time BPM;
/// later losses or BPM changes must not move the deadline.
/// </summary>
public readonly record struct HoldContactState(double? ContactLostAt, double? GraceDeadline)
{
    /// <summary>Steady contact with no pending loss.</summary>
    public static HoldContactState Contact => default;

    /// <summary>True while a frozen contact loss is pending settlement or break.</summary>
    public bool HasLoss => ContactLostAt is not null;

    /// <summary>Records the first contact loss and freezes its grace interval.</summary>
    public HoldContactState BeginLoss(double lostAt, double bpmAtLoss, JudgeSettings settings)
    {
        if (ContactLostAt is not null)
            return this;
        var loss = SustainJudgementRules.BeginHoldContactLoss(lostAt, bpmAtLoss, settings);
        return new HoldContactState(loss.LostAt, loss.Deadline);
    }

    /// <summary>
    /// Observe the complete contact snapshot at an input event (or at the tail/frame boundary).
    /// Once the grace deadline expires before the tail, a later touch cannot erase that loss.
    /// Events after the tail must be excluded by the caller.
    /// </summary>
    public HoldContactState Observe(double time, double tailTime, bool connected,
        double bpm, JudgeSettings settings)
    {
        if (GraceDeadline is { } deadline && deadline < tailTime && time >= deadline)
            return this;
        return connected ? Contact : BeginLoss(time, bpm, settings);
    }
}

/// <summary>一次判定的结果。</summary>
public readonly record struct JudgeResult(
    JudgeGrade Grade, HitTiming Timing, double DeltaSec, JudgeResolution Resolution);

/// <summary>
/// 判定引擎：窗口判定 + 连击 + 计分（§7.1）+ 血量（§7.2）+ Boost（§7.3）。
/// 纯逻辑，不依赖 Godot。
/// </summary>
public sealed class JudgeEngine
{
    // 模式化上限仍未知；原版未取得模式值时的 fallback 为 10000。
    public const int DefaultMaxHealth = 10000;
    public const int MaxBoost = 3000;
    /// <summary>社区版统一满分。</summary>
    public const int NormalizedScoreMax = 1_000_000;

    public JudgeSettings Settings { get; }
    public JudgePreset Preset { get; }

    public int Score { get; private set; }
    /// <summary>Perfect-weight denominator of all applied judgements, including sustain batches.</summary>
    public int JudgedTheoreticalMax { get; private set; }
    public int Combo { get; private set; }
    public int MaxCombo { get; private set; }
    public int Health { get; private set; }
    public int MaxHealth { get; }
    public int Boost { get; private set; }

    public int CountPerfect { get; private set; }
    public int CountGreat { get; private set; }
    public int CountGood { get; private set; }
    public int CountMiss { get; private set; }
    public int CountAutoMiss { get; private set; }
    public int CountInputMiss { get; private set; }

    public bool GameOver => Health <= 0;

    private readonly int _totalMainNote;

    public JudgeEngine(JudgePreset preset, int totalMainNote = 0,
        int maxHealth = DefaultMaxHealth)
    {
        Preset = preset;
        Settings = JudgeSettings.ForPreset(preset);
        _totalMainNote = Math.Max(0, totalMainNote);
        MaxHealth = Math.Max(1, maxHealth);
        Health = MaxHealth; // 开局满血
    }

    /// <summary>
    /// 窗口判定：输入 (音符命中时刻, 实际输入时刻) → 等级 + Early/Late。
    /// 超出 Good 窗口（含超出 Miss 窗口）一律 Miss；是否需要拦截超窗输入
    /// 由调用方用 <see cref="InWindow"/> 判断。
    /// windowScale 用于 EX-Tap 等宽窗口类型（各窗口同比放大）。
    /// </summary>
    public JudgeResult Judge(double noteTime, double inputTime, double windowScale = 1.0,
        bool binaryExTap = false)
    {
        var delta = inputTime - noteTime;
        var abs = Math.Abs(delta);
        var grade = binaryExTap
            ? (abs <= Settings.GoodSec * windowScale ? JudgeGrade.Perfect : JudgeGrade.Miss)
            :
            abs <= Settings.PerfectSec * windowScale ? JudgeGrade.Perfect :
            abs <= Settings.GreatSec * windowScale ? JudgeGrade.Great :
            abs <= Settings.GoodSec * windowScale ? JudgeGrade.Good :
            JudgeGrade.Miss;
        var timing = abs < 1e-9 ? HitTiming.Exact : delta < 0 ? HitTiming.Early : HitTiming.Late;
        var resolution = grade switch
        {
            JudgeGrade.Perfect => JudgeResolution.Perfect,
            JudgeGrade.Great => JudgeResolution.Great,
            JudgeGrade.Good => JudgeResolution.Good,
            _ => JudgeResolution.InputMiss,
        };
        return new JudgeResult(grade, timing, delta, resolution);
    }

    /// <summary>
    /// Press-specific judgement. Early inputs beyond Good are explicit input
    /// misses; a late input beyond Good remains pending until the normal sweep
    /// reaches the note's Miss deadline.
    /// </summary>
    public JudgeResult JudgePress(double noteTime, double inputTime, double windowScale = 1.0,
        bool binaryExTap = false)
    {
        var delta = inputTime - noteTime;
        var abs = Math.Abs(delta);
        var perfectSec = Settings.PerfectSec * windowScale;
        var greatSec = Settings.GreatSec * windowScale;
        var goodSec = Settings.GoodSec * windowScale;

        if (binaryExTap)
        {
            // 原版 Burst：窗内命中一律 grade 5（Perfect），没有 GR/GD 档；
            // 出窗（早侧或晚侧）只要落在输入窗内就是 grade 2（输入 Miss），不留 Pending。
            if (abs <= goodSec)
                return new JudgeResult(JudgeGrade.Perfect,
                    abs < 1e-9 ? HitTiming.Exact : delta < 0 ? HitTiming.Early : HitTiming.Late,
                    delta, JudgeResolution.Perfect);
            return new JudgeResult(JudgeGrade.Miss,
                abs < 1e-9 ? HitTiming.Exact : delta < 0 ? HitTiming.Early : HitTiming.Late,
                delta, JudgeResolution.InputMiss);
        }

        if (delta > goodSec)
            return new JudgeResult(JudgeGrade.Miss, HitTiming.Late, delta,
                JudgeResolution.Pending);

        var grade = abs <= perfectSec ? JudgeGrade.Perfect :
            abs <= greatSec ? JudgeGrade.Great :
            abs <= goodSec ? JudgeGrade.Good : JudgeGrade.Miss;
        var timing = abs < 1e-9 ? HitTiming.Exact :
            delta < 0 ? HitTiming.Early : HitTiming.Late;
        var resolution = grade switch
        {
            JudgeGrade.Perfect => JudgeResolution.Perfect,
            JudgeGrade.Great => JudgeResolution.Great,
            JudgeGrade.Good => JudgeResolution.Good,
            _ => JudgeResolution.InputMiss,
        };
        return new JudgeResult(grade, timing, delta, resolution);
    }

    /// <summary>输入是否落在可判定窗口（±Miss 窗口）内。</summary>
    public bool InWindow(double noteTime, double inputTime, double windowScale = 1.0) =>
        Math.Abs(inputTime - noteTime) <= Settings.MissSec * windowScale;

    /// <summary>
    /// 应用一次判定。所有单元都结算分数/血量/Boost；标志允许特殊规则排除 Combo
    /// 或 P/GR/GD/M 统计，当前社区谱面的 Note 判定均使用默认主判定口径。
    /// </summary>
    public void Apply(ScoreCategory category, JudgeGrade grade,
        bool affectsCombo = true, bool affectsJudgeCounts = true,
        JudgeResolution? resolution = null)
    {
        Score += ScoreDelta(category, grade);
        JudgedTheoreticalMax += ScoreDelta(category, JudgeGrade.Perfect);
        Health = Math.Clamp(Health + HealthDelta(category, grade), 0, MaxHealth);
        Boost = Math.Clamp(Boost + BoostDelta(category, grade), 0, MaxBoost);

        if (grade == JudgeGrade.Miss)
        {
            if (resolution == JudgeResolution.AutoMiss)
                CountAutoMiss++;
            else
                CountInputMiss++;
        }

        if (affectsJudgeCounts)
        {
            switch (grade)
            {
                case JudgeGrade.Perfect: CountPerfect++; break;
                case JudgeGrade.Great: CountGreat++; break;
                case JudgeGrade.Good: CountGood++; break;
                default: CountMiss++; break;
            }
        }

        if (affectsCombo)
        {
            if (grade == JudgeGrade.Miss)
                Combo = 0;
            else
            {
                Combo++;
                if (Combo > MaxCombo) MaxCombo = Combo;
            }
        }
    }

    /// <summary>
    /// Mine 判定：到点前未触发 = Perfect；危险窗内接触 = InputMiss。
    /// </summary>
    public void ApplyMine(bool touched) =>
        Apply(ScoreCategory.Mine, touched ? JudgeGrade.Miss : JudgeGrade.Perfect,
            resolution: touched ? JudgeResolution.InputMiss : JudgeResolution.Perfect);

    /// <summary>社区版 CLEAR = 当前基础得分 / 理论满分 × 100。</summary>
    public double Percent(int theoreticalMax) =>
        theoreticalMax <= 0 ? 0.0 : 100.0 * Score / theoreticalMax;

    /// <summary>
    /// 社区版显示/存档分数：原始加权得分按该谱理论满分归一化到 0..1,000,000。
    /// 使用整数四舍五入，并钳制上限，保证全 Perfect 严格等于 1,000,000。
    /// </summary>
    public int NormalizedScore(int theoreticalMax)
    {
        if (theoreticalMax <= 0)
            return 0;
        var scaled = (long)Score * NormalizedScoreMax;
        var rounded = (scaled + theoreticalMax / 2L) / theoreticalMax;
        return (int)Math.Clamp(rounded, 0L, NormalizedScoreMax);
    }

    // ---- 数值表（规格书 §7，Score/Boost 全 4 档通用；Health 仅 Miss 惩罚分档）----

    public static int ScoreDelta(ScoreCategory c, JudgeGrade g) => c switch
    {
        ScoreCategory.Chain => g switch
        {
            JudgeGrade.Perfect => 50,
            JudgeGrade.Great => 35,
            JudgeGrade.Good => 25,
            _ => 0,
        },
        _ => g switch // 所有社区版主判定使用完整 100 分权重
        {
            JudgeGrade.Perfect => 100,
            JudgeGrade.Great => 70,
            JudgeGrade.Good => 50,
            _ => 0,
        },
    };

    public int HealthDelta(ScoreCategory c, JudgeGrade g)
    {
        var tutorial = Preset == JudgePreset.Tutorial;
        var assetValue = c switch
        {
            ScoreCategory.Mine => g switch
            {
                JudgeGrade.Perfect => 20,
                JudgeGrade.Great => 15,
                JudgeGrade.Good => 10,
                _ => tutorial ? -200 : Preset == JudgePreset.Hard ? -1500 : -1000,
            },
            ScoreCategory.HoldHolding => g switch
            {
                JudgeGrade.Perfect => 5,
                JudgeGrade.Miss => tutorial ? -20 : -100,
                _ => 0,
            },
            ScoreCategory.MixerHolding => g switch
            {
                JudgeGrade.Perfect => 10,
                JudgeGrade.Miss => tutorial ? -20 : -100,
                _ => 0,
            },
            _ => g switch // Tap/Burst/Chain/HoldStart/HoldEnd/MixerStart
            {
                JudgeGrade.Perfect => 20,
                JudgeGrade.Great => 15,
                JudgeGrade.Good => 10,
                _ => tutorial ? -100 : -500,
            },
        };
        return _totalMainNote <= 0
            ? assetValue
            : (int)Math.Floor(assetValue * 600.0 / _totalMainNote);
    }

    public int BoostDelta(ScoreCategory c, JudgeGrade g)
    {
        var assetValue = c switch
        {
            ScoreCategory.Chain => g switch
            {
                JudgeGrade.Perfect => 50,
                JudgeGrade.Great => 25,
                JudgeGrade.Good => 12,
                _ => 0,
            },
            ScoreCategory.HoldHolding or ScoreCategory.MixerHolding =>
                g == JudgeGrade.Miss ? 0 : 15,
            _ => g switch
            {
                JudgeGrade.Perfect => 100,
                JudgeGrade.Great => 50,
                JudgeGrade.Good => 25,
                _ => 0,
            },
        };
        return _totalMainNote <= 0
            ? assetValue
            : (int)Math.Floor(assetValue * 100.0 / _totalMainNote);
    }
}

/// <summary>
/// 由谱面结构展开判定单元序列并计算理论满分。
/// 规则（用户权威映射，规格书 §4）：Tap/EX-Tap 各计一次输入（EX-Tap 窗口放宽）；
/// Drag（T2 绿条）接触判定（按住经过即中）；Hold 头和每个路径节点都是主判定；
/// Mixer 从头开始每 1/8 chart bar 派生一个主判定，非网格尾不补判；Mine 不碰给分；
/// BarLine（T9）纯视觉，不产生判定单元。
/// </summary>
public static class JudgePlan
{
    /// <summary>EX-Tap 判定窗口倍率：与原版一致（同窗），保留常量以便日后单独放宽。</summary>
    public const double ExTapWindowScale = 1.0;

    public sealed class Plan
    {
        public required List<JudgeUnit> Units { get; init; }
        public required IReadOnlyDictionary<int, SustainPath> Sustains { get; init; }
        /// <summary>理论满分 = 全部单元 Perfect 的得分和。</summary>
        public required int TheoreticalMax { get; init; }
        /// <summary>主判定总数；与谱面 Note 数、满 Combo、P/GR/GD/M 总和同口径。</summary>
        public required int HeadlineUnitCount { get; init; }
        public double EndTime
        {
            get
            {
                var unitEnd = Units.Count == 0 ? 0.0 : Units[^1].Time;
                var sustainEnd = Sustains.Values
                    .Select(path => path.EndTime)
                    .DefaultIfEmpty(0.0)
                    .Max();
                return Math.Max(unitEnd, sustainEnd);
            }
        }
    }

    public static Plan Build(DynamiteUniverse.Shared.Chart.Chart chart, JudgeSettings settings)
    {
        var units = new List<JudgeUnit>();
        var sustains = new Dictionary<int, SustainPath>();
        Dictionary<string, Chart.V2.V2PathNote>? mixerSources = null;

        foreach (var track in new[] { Track.Left, Track.Center, Track.Right })
        {
            var notes = chart.NotesOf(track);
            var byId = new Dictionary<int, Note>();
            foreach (var n in notes)
                byId.TryAdd(n.Id, n);

            foreach (var n in notes)
            {
                switch (n.Type)
                {
                    case NoteType.Tap:
                        units.Add(Unit(n, ScoreCategory.Tap, UnitKind.Input));
                        break;

                    case NoteType.Drag:
                        // 绿条：接触判定——按住经过即中，不按即 Miss。
                        units.Add(Unit(n, ScoreCategory.Burst, UnitKind.Contact));
                        break;

                    case NoteType.ExTap:
                        // 蓝 EX-Tap：与原版一致（同窗 + 二值判定：窗内 Perfect，出窗输入 Miss）。
                        units.Add(Unit(n, ScoreCategory.Tap, UnitKind.Input,
                            ExTapWindowScale, isExTap: true));
                        break;

                    case NoteType.Mine:
                        units.Add(Unit(n, ScoreCategory.Mine, UnitKind.Mine));
                        break;

                    case NoteType.HoldHead:
                    {
                        var path = BuildSustainPath(chart, n, byId, SustainKind.Hold);
                        units.Add(Unit(n, ScoreCategory.HoldStart, UnitKind.Input,
                            sustainHeadId: n.Id));
                        if (path != null)
                        {
                            sustains[n.Id] = path;
                            AddHoldNodes(units, path);
                            units.Add(new JudgeUnit
                            {
                                Time = path.EndTime,
                                Category = ScoreCategory.HoldEnd,
                                Track = track,
                                NoteId = path.End.Id,
                                Kind = UnitKind.HoldEnd,
                                SustainHeadId = n.Id,
                            });
                        }
                        // 悬空/无后继：只计 HoldStart（§5.1 容错）。
                        break;
                    }

                    case NoteType.HoldNode:
                        break; // 由 HoldHead 展开

                    case NoteType.MixerHead:
                    {
                        var path = BuildSustainPath(chart, n, byId, SustainKind.Mixer);
                        units.Add(Unit(n, ScoreCategory.MixerStart, UnitKind.Input,
                            sustainHeadId: n.Id));
                        if (path != null)
                        {
                            sustains[n.Id] = path;
                            AddMixerPoints(units, chart, path, ref mixerSources,
                                settings.MixerHoldingJudgeBarTime);
                        }
                        break;
                    }

                    case NoteType.MixerNode:
                        break; // 由 MixerHead 展开

                    case NoteType.BarLine:
                        break; // 小节线：纯视觉，不计分不计 combo
                }
            }
        }

        var orderedUnits = units
            .Select((unit, index) => (unit, index))
            .OrderBy(item => item.unit.Time)
            .ThenBy(item => item.index)
            .Select(item => item.unit)
            .ToList();
        units = orderedUnits;
        var max = units.Sum(u => JudgeEngine.ScoreDelta(u.Category, JudgeGrade.Perfect));
        var headlineCount = units.Count(u => u.AffectsJudgeCounts);
        return new Plan
        {
            Units = units,
            Sustains = sustains,
            TheoreticalMax = max,
            HeadlineUnitCount = headlineCount,
        };
    }

    private static JudgeUnit Unit(Note n, ScoreCategory c, UnitKind k,
        double windowScale = 1.0, int? sustainHeadId = null, bool isExTap = false) => new()
    {
        Time = n.Second,
        Category = c,
        Track = n.Track,
        NoteId = n.Id,
        Kind = k,
        WindowScale = windowScale,
        SustainHeadId = sustainHeadId,
        IsExTap = isExTap,
    };

    /// <summary>沿 SubNoteId 构建时间有序的 sustain 路径（悬空/环容错）。</summary>
    private static SustainPath? BuildSustainPath(DynamiteUniverse.Shared.Chart.Chart chart, Note head,
        Dictionary<int, Note> byId, SustainKind kind)
    {
        var nodes = new List<Note> { head };
        var next = head.SubNoteId;
        // v2.1 is bounded at validation and may legitimately exceed the old flattened-link cap
        // once hidden render samples are included. Preserve the old ruleset for older charts.
        var source = chart.V2Metadata?.SourceChart;
        var limit = source is { FormatVersion: Chart.V2.V2Format.MotionVersion } or { FormatMinor: > 0 }
            ? byId.Count : 10000;
        var seen = new HashSet<int> { head.Id };
        while (next != -1 && byId.TryGetValue(next, out var target) && seen.Count <= limit)
        {
            if (!seen.Add(target.Id))
                break;
            nodes.Add(target);
            next = target.SubNoteId;
        }
        if (nodes.Count < 2 || nodes[^1].Second <= head.Second)
            return null;
        return new SustainPath
        {
            Kind = kind,
            HeadId = head.Id,
            Track = head.Track,
            Nodes = nodes,
            V2Evaluator = chart.V2Metadata?.PathsByRuntimeHeadId.GetValueOrDefault(head.Id),
            V2BpmTimeline = chart.V2Metadata?.BpmTimeline,
            V3Motion = Chart.V3.V3MotionMap.For(chart.V2Metadata)?.SustainFor(head.Id),
        };
    }

    private static void AddHoldNodes(List<JudgeUnit> units, SustainPath path)
    {
        // v2 shape-only nodes remain in the path but produce no judgement unit.
        for (var i = 1; i < path.Nodes.Count - 1; i++)
        {
            var node = path.Nodes[i];
            if (node.V2Metadata?.HoldJudge == false)
                continue;
            units.Add(new JudgeUnit
            {
                Time = node.Second,
                Category = ScoreCategory.HoldHolding,
                Track = path.Track,
                NoteId = node.Id,
                Kind = UnitKind.HoldPoint,
                SustainHeadId = path.HeadId,
            });
        }
    }

    private static void AddMixerPoints(List<JudgeUnit> units,
        DynamiteUniverse.Shared.Chart.Chart chart, SustainPath path,
        ref Dictionary<string, Chart.V2.V2PathNote>? sources, double intervalBar)
    {
        if (chart.V2Metadata is not null && path.Head.V2Metadata is not null)
        {
            // Source IDs are unique across rails. Build once per plan, only for charts with Mixers.
            sources ??= chart.V2Metadata.SourceChart.AllNotes
                .Select(item => item.Note)
                .OfType<DynamiteUniverse.Shared.Chart.V2.V2PathNote>()
                .ToDictionary(note => note.Id, StringComparer.Ordinal);
            var source = sources[path.Head.V2Metadata.SourceId];
            foreach (var exactTick in DynamiteUniverse.Shared.Chart.V2.V2MixerTicks.Enumerate(source))
            {
                units.Add(new JudgeUnit
                {
                    Time = chart.V2Metadata.BpmTimeline.ToSeconds(exactTick),
                    Category = ScoreCategory.MixerHolding,
                    Track = path.Track,
                    NoteId = path.HeadId,
                    Kind = UnitKind.HoldPoint,
                    SustainHeadId = path.HeadId,
                });
            }
            return;
        }

        var durationBar = path.End.BarTime - path.Head.BarTime;
        if (durationBar <= 0.0 || intervalBar <= 0.0)
            return;

        // k=0 已由 MixerStart 表示。尾仅在恰好落入头部相位网格时自然入列。
        var lastK = (int)Math.Floor(durationBar / intervalBar + 1e-9);
        for (var k = 1; k <= lastK; k++)
        {
            var bar = path.Head.BarTime + k * intervalBar;
            if (bar > path.End.BarTime + 1e-9)
                break;
            units.Add(new JudgeUnit
            {
                Time = SecondAtBar(chart, path, bar),
                Category = ScoreCategory.MixerHolding,
                Track = path.Track,
                NoteId = path.HeadId,
                Kind = UnitKind.HoldPoint,
                SustainHeadId = path.HeadId,
            });
        }
    }

    private static double SecondAtBar(DynamiteUniverse.Shared.Chart.Chart chart,
        SustainPath path, double bar)
    {
        if (chart.Sections.Count > 0)
            return chart.BarTimeToSeconds(bar);

        // 旧格式极少数谱面没有 BPM 时间线；以相邻路径节点的烘焙秒做局部回退。
        for (var i = 1; i < path.Nodes.Count; i++)
        {
            var left = path.Nodes[i - 1];
            var right = path.Nodes[i];
            if (bar > right.BarTime + 1e-9)
                continue;
            var duration = right.BarTime - left.BarTime;
            var ratio = duration <= 1e-9 ? 1.0 : (bar - left.BarTime) / duration;
            return left.Second + (right.Second - left.Second) * ratio;
        }
        return path.EndTime;
    }
}
