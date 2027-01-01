using Godot;
using DynamiteUniverse.Ui;
using DynamiteUniverse.Shared.Chart;
using DynamiteUniverse.Shared.Storyboard;

namespace DynamiteUniverse.Game;

public readonly record struct GameplayHudTitle(string SongTitle, string DifficultyColorKey, string DifficultyDisplay, int? DifficultyLevel);

public readonly record struct GameplayHudSnapshot(int Score, double LiveAcc,
    int CountPerfect, int CountGreat, int CountGood, int CountMiss, int MaxCombo,
    int Combo, double Time, double EndTime, bool BleedEnabled, bool Hardcore, double BleedHealth);

/// <summary>Owns HUD controls, text caches and judgement flashes; receives display values only.</summary>
public sealed class GameplayHud
{
    private const float CenterTrackX = GameplayStageGeometry.CenterTrackX;
    private const float CenterLineY = GameplayStageGeometry.CenterLineY;
    private readonly Node2D _hudRoot;
    private readonly Node2D _topHudRoot;
    private readonly GameplayHudHeader _header;
    private StoryboardHudVisualStyle _difficultyStyle = new();
    private Color _difficultyAccent = UiFonts.Cyan;

    /// <summary>Apply a sampled style to the requested HUD element; stage lines are handled by the stage renderer.</summary>
    public void ApplyStoryboardStyle(StoryboardHudTarget target, StoryboardHudStyle style)
    {
        switch (target)
        {
            case StoryboardHudTarget.JudgmentStats:
                _header.ApplyJudgmentStatsStyle(style);
                break;
            case StoryboardHudTarget.BleedHealth:
                _header.ApplyBleedStyle(style);
                break;
            case StoryboardHudTarget.DifficultyLabel:
                var changed = _difficultyStyle.Update(style);
                if (changed.Opacity)
                    _titleTagStatus.Modulate = _titleTagAccent.Modulate = _difficultyStyle.AlphaModulation;
                if (changed.Tint) ApplyDifficultyAccent();
                break;
        }
    }

    private void ApplyDifficultyAccent()
    {
        var color = _difficultyStyle.TintOr(_difficultyAccent);
        if (_titleTagAccent.Color != color) _titleTagAccent.Color = color;
    }

    public GameplayHud(Node2D root, Action pauseRequested, float stageOffsetY, float topOffsetY, Func<UiMotionMode> motion, Func<bool> frozen, Func<bool> canPause)
    {
        _topHudRoot = new Node2D
        {
            Name = "TopHud",
            Position = new Vector2(0f, topOffsetY),
        };
        _hudRoot = new Node2D
        {
            Name = "StageHud",
            Position = new Vector2(0f, stageOffsetY),
        };
        root.AddChild(_topHudRoot);
        root.AddChild(_hudRoot);
        _header = new GameplayHudHeader(_topHudRoot, pauseRequested, canPause, motion, frozen);
        _progress = new GameplayProgressBar { Name = "SongProgress", Motion = motion, ZIndex = 4 };
        root.AddChild(_progress);
        Build();
    }
    public void SetTitleTagOffset(Vector2 offset)
    {
        var origin = new Vector2(52, 884) + offset;
        _titleTagPanel.Position = _titleTagAccent.Position = origin;
        _titleTag.Position = origin + new Vector2(26, 12);
        _titleTagStatus.Position = origin + new Vector2(26, 60);
    }

    public void SetMinimal(bool minimal)
    {
        _header.SetMinimal(minimal);
        _scoreLabel.Visible = _comboLabel.Visible = _comboSub.Visible = _judgeFlash.Visible = !minimal;
        _progress.SetEditing(minimal);
    }

    private readonly GameplayProgressBar _progress;
	private Label _scoreLabel = null!;

	private Label _comboLabel = null!;
	private Label _comboSub = null!;
	private Label _judgeFlash = null!;

	private void Build()
	{

			// Left-bottom track identity: stable two-line plate with independent title and status.
			_titleTagPanel = new CutPanel
			{
				Size = new Vector2(612, 104),
				Cut = 16,
				Fill = new Color(0.018f, 0.035f, 0.082f, 0.88f),
				Border = new Color(UiFonts.Line, 0.82f),
				BorderWidth = 0f,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ZIndex = 2,
			};
			_hudRoot.AddChild(_titleTagPanel);
			_titleTagAccent = new ColorRect
			{
				Name = "DifficultyAccent",
				Size = new Vector2(6, 104),
				Color = _difficultyAccent,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ZIndex = 3,
			};
			_hudRoot.AddChild(_titleTagAccent);
			_titleTag = new Label
			{
				Name = "SongTitle",
				Size = new Vector2(556, 42),
				TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ZIndex = 3,
			};
			_titleTag.AddThemeFontOverride("font", UiFonts.Cjk);
			_titleTag.AddThemeFontSizeOverride("font_size", 27);
			_titleTag.AddThemeColorOverride("font_color", UiFonts.Text);
			_hudRoot.AddChild(_titleTag);
			_titleTagStatus = new Label
			{
				Name = "DifficultyLabel",
				Size = new Vector2(556, 28),
				TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
				MouseFilter = Control.MouseFilterEnum.Ignore,
				ZIndex = 3,
			};
			_titleTagStatus.AddThemeFontOverride("font", UiFonts.TechBold);
			_titleTagStatus.AddThemeFontSizeOverride("font_size", 17);
			_hudRoot.AddChild(_titleTagStatus);
			SetTitleTagOffset(Vector2.Zero);

		// 右下：分数（ACC 收进顶部 pill 行）
		_scoreLabel = new Label
		{
			Position = new Vector2(1290, 879),
			Size = new Vector2(550, 74),
			HorizontalAlignment = HorizontalAlignment.Right,
			Text = "0",
			ZIndex = 2,
		};
		_scoreLabel.AddThemeFontOverride("font", UiFonts.TechBold);
		_scoreLabel.AddThemeFontSizeOverride("font_size", 58);
		_scoreLabel.AddThemeColorOverride("font_color", UiFonts.Text);
		_hudRoot.AddChild(_scoreLabel);

		// 判定反馈在线上方；Combo 放到判定线下方安全区（用户 2026-08-10 拍板）。
		_comboLabel = new Label
		{
			Name = "ComboValue",
			Position = new Vector2(693, 872),
			Size = new Vector2(533, 72),
			HorizontalAlignment = HorizontalAlignment.Center,
			Text = "",
			ZIndex = 2,
		};
		_comboLabel.AddThemeFontOverride("font", UiFonts.TechBold);
		_comboLabel.AddThemeFontSizeOverride("font_size", 62);
		_comboLabel.AddThemeColorOverride("font_color", UiFonts.Text);
		_hudRoot.AddChild(_comboLabel);
		_comboSub = new Label
		{
			Position = new Vector2(826.5f, 944),
			Size = new Vector2(267, 28),
			HorizontalAlignment = HorizontalAlignment.Center,
			Text = "",
			ZIndex = 2,
		};
		_comboSub.AddThemeFontOverride("font", UiFonts.Tech);
		_comboSub.AddThemeFontSizeOverride("font_size", 18);
		_comboSub.AddThemeColorOverride("font_color", UiFonts.Dim);
		_hudRoot.AddChild(_comboSub);

		_judgeFlash = new Label
		{
			Name = "JudgmentFlash",
			Position = new Vector2(CenterTrackX - 150, 696),
			Size = new Vector2(300, 44),
			HorizontalAlignment = HorizontalAlignment.Center,
			Modulate = new Color(1, 1, 1, 0),
			ZIndex = 2,
		};
		_judgeFlash.AddThemeFontOverride("font", UiFonts.TechBold);
		_judgeFlash.AddThemeFontSizeOverride("font_size", 34);
		_judgeFlash.AddThemeColorOverride("font_color", UiFonts.Cyan);
		_hudRoot.AddChild(_judgeFlash);
	}

	private CutPanel _titleTagPanel = null!;
		private ColorRect _titleTagAccent = null!;
		private Label _titleTag = null!;
		private Label _titleTagStatus = null!;

		public void RefreshTitleTag(GameplayHudTitle run, bool auto)
		{
			var color = UiFonts.DiffColor(run.DifficultyColorKey);
			var display = run.DifficultyDisplay.ToUpperInvariant();
			var difficulty = run.DifficultyLevel is { } level
				? $"{display}   /   LEVEL {level}"
				: $"{display}   /   UNRATED";
			_titleTag.Text = run.SongTitle;
			_titleTagStatus.Text = auto ? $"{difficulty}   /   AUTO · 不计成绩" : difficulty;
			_titleTagStatus.AddThemeColorOverride("font_color", color);
			_difficultyAccent = color;
			ApplyDifficultyAccent();

		}

	private double _flashTimer;
	private const double JudgeFlashDuration = 0.45;

	// HUD 刷新缓存：Label.Text 赋值触发全文 reshaping，值不变时跳过写入与插值。
	private int _hudScore = -1;
	private int _hudCombo = -1;

        public void CompleteProgress() => _progress.Complete();
        public void PulsePause() => _header.PulsePause();
        /// <summary>A preview seek changes displayed counts without replaying a judgement.</summary>
        public void ClearPreviewFlashes()
        {
            _flashTimer = 0;
            _judgeFlash.Modulate = new Color(1, 1, 1, 0);
            _header.ClearPreviewFlashes();
        }

        public void FlashJudge(string text, bool enabled)
	{
		if (!enabled)
			return;
		_judgeFlash.Text = text;
		_judgeFlash.Modulate = Colors.White;
		_judgeFlash.Position = new Vector2(CenterTrackX - 150, 696);
		_flashTimer = JudgeFlashDuration;
	}

	public void Update(GameplayHudSnapshot state, double delta)
	{
		if (_flashTimer > 0)
		{
			_flashTimer -= delta;
			if (_flashTimer <= 0)
				_judgeFlash.Modulate = new Color(1, 1, 1, 0);
			else
			{
				var progress = 1f - (float)(_flashTimer / JudgeFlashDuration);
				var alpha = Mathf.Clamp((float)(_flashTimer / 0.14), 0f, 1f);
				_judgeFlash.Position = new Vector2(CenterTrackX - 150, 696 - progress * 24f);
				_judgeFlash.Modulate = new Color(1, 1, 1, alpha);
			}
		}

		var score = state.Score;
		if (score != _hudScore)
		{
			_hudScore = score;
			_scoreLabel.Text = $"{score:N0}";
		}
		_header.Update(state);
            if (state.Combo != _hudCombo)
		{
			_hudCombo = state.Combo;
			_comboLabel.Text = _hudCombo > 1 ? $"{_hudCombo}" : "";
			_comboSub.Text = _hudCombo > 1 ? "COMBO" : "";
		}
		_progress.Observe(state);
	}
}
