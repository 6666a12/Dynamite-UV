using Godot;
using static DynamiteUniverse.Ui.Ink;
using DynamiteUniverse.Ui;
using DynamiteUniverse.Game;

namespace DynamiteUniverse;

public partial class Main : TouchPage
{
	private Chassis _stage = null!;
	private Dial _dial = null!;
	private CoreLayer _core = null!;
	private float _arrival, _q, _from, _to, _elapsed, _duration, _lock, _leave = -1, _pulse;
	private bool _first, _navigating;
	private Vector2 _center;
	private float _size;
	private string _outgoing = "";
	internal float Open => _q;
	internal bool Live => _core.Live;
	protected override bool Enabled => base.Enabled && _leave < 0;
	public override void _Ready()
	{
		if (Video.VideoCaptureInvocation.IsDedicatedBuild || Verification.V3MotionVisualVerification.TryRun(this))
		{
			Hide();
			SetProcess(false);
			return;
		}
		GameSession.EnsureInit();
		GD.Print($"Dynamite Universe running on Godot {Engine.GetVersionInfo()["string"]}");
		base._Ready();
	}
	protected override void Setup()
	{
		AddChild(_stage = new Chassis());
		AddChild(_dial = new Dial { ZIndex = -4 });
		AddChild(_core = new CoreLayer { ZIndex = -3 });
		_first = Session.FirstVisit; Session.FirstVisit = false;
		_q = _to = Session.OpenModes ? 1 : 0;
		_arrival = _first && !Off ? 0 : 1;
		Compose();
	}
	private void MoveTo(float target)
	{
		_from = _q; _to = target;
		_elapsed = 0; _duration = Off ? 0 : (Full ? .6f : .2f) * MathF.Max(.28f, MathF.Abs(target - _from));
		_pulse = Full ? 1 : 0;
		if (_duration == 0) _q = target;
		Session.OpenModes = target > .5f;
	}
	private void Go(string label, string route)
	{
		_leave = 0; _outgoing = label; _pulse = Full ? 1 : 0;
		_route = route;
		CancelInput();
	}
	private string _route = "";
	protected override void Step(float dt)
	{
		_arrival = Off || !_first ? 1 : Math.Min(1, Age / (Full ? 1.20f : .18f));
		_pulse = Math.Max(0, _pulse - dt / .40f);
		if (_navigating && !TransitionDirector.IsBusy)
		{
			// A successful switch removes this node. Reaching it again means the old route recovered.
			_navigating = false; _leave = -1; _lock = 0; _outgoing = ""; Say("页面未能打开，请重试", true);
		}
		float travel = dt * (1 - _q / 3);
		if (_duration > 0)
		{
			float a = _elapsed / _duration, part = Math.Min(dt, _duration - _elapsed);
			_elapsed = Math.Min(_elapsed + dt, _duration);
			float area = CoreDrive.Integral(_elapsed / _duration) - CoreDrive.Integral(a);
			travel = dt - (_from * part + (_to - _from) * _duration * area + _to * (dt - part)) / 3;
			_q = Mix(_from, _to, CoreDrive.Smooth(_elapsed / _duration));
			if (_elapsed >= _duration) { _duration = 0; _q = _to; }
		}
		if (_leave >= 0)
		{
			float prior = _leave;
			_leave += dt;
			var d = Full ? (_q > .5f ? .40f : .22f) : 0;
			if (d > 0)
			{
				float a0 = Math.Min(1, prior / d), a1 = Math.Min(1, _leave / d);
				travel = d * (1 - _q / 3) * (a1 - a0 - CoreDrive.Integral(a1) + CoreDrive.Integral(a0));
			}
			_lock = d > 0 ? CoreDrive.Smooth(_leave / d) : 1;
			if (_leave >= d)
			{
				Session.SettingsOrigin = UiRoutes.Main;
				_navigating = _route == UiRoutes.Store ? HomeStoreRoute.Open(this) : TransitionDirector.Navigate(_route);
				if (!_navigating)
				{
					_leave = -1; _lock = 0; _outgoing = ""; Say("页面未能打开，请重试", true);
				}
			}
		}
		if (Ambient) Session.Phase = (Session.Phase + travel) % 16;
		Compose();
	}
	private void Compose()
	{
		float q = Full ? _q : (_q < .5f ? 0 : 1);
		float lift = Full ? CoreDrive.Smooth((_arrival - .089f) / .6f) : 1;
		float slide = q + q * q * (1 - q);
		_center = V(1365 - 405 * slide, 530 - 15 * q);
		_size = 1020 + 104 * q;
		float phase = Full ? Session.Phase : 0;
		float opacity = Full ? Range(_arrival, .12f, .58f) : _arrival;
		float fade = !Full && _duration > 0 ? Mathf.Abs(2 * _q - 1) : 1;
		_stage.Set(Style, q, Out(_arrival * 2.29f), phase, Full, _center);
		_dial.Set(Style, _center, 421 - 12 * q - 98 * _lock, phase, Range(_arrival, .39f, 1) * (1 - _lock), q, _pulse);
		_core.Set(Style, new(phase, q, Full ? _lock : 0, .76f + .24f * lift), _center, _size, Pref.Quality);
		_core.Modulate = new Color(1, 1, 1, opacity * fade);
	}
	protected override void Command(string key)
	{
		switch (key)
		{
			case "play": MoveTo(1); break;
			case "close": MoveTo(0); break;
			case "library": Go(key, UiRoutes.SongSelect); break;
			case "settings": Session.SettingsOrigin = UiRoutes.Main; Go(key, UiRoutes.Settings); break;
			case "login": Go(key, UiRoutes.Online); break;
			case "store": Go(key, UiRoutes.Store); break;
			case "rank": Say("段位模式暂未开放"); break;
			case "multi": Say("联机大厅暂未开放"); break;
		}
	}
	protected override void Back()
	{
		if (_q > .001f || _to > .5f) MoveTo(0);
		else Session.RequestExit();
	}
	private float Arrive(float start, float stop) => Full ? Out((_arrival - start) / (stop - start)) : _arrival;
	protected override void PaintPage()
	{
		var p = Pen;
		var dark = Navy.Lerp(Style.Ink, .34f);
		float a = Arrive(.055f, .48f);
		p.Logo(V(78, 68), dark.A(a), Style.Lamp.Darkened(.52f).A(a), .55f);
		p.Line(193, 75, 372, 75, dark.A(.19f * a));
		for (int i = 0; i < 4; i++) p.Line(362 + i * 8, 82, 367 + i * 8, 66, dark.A(.72f * a), 1.4f);
		float acct = Heat("login");
		p.Cut(new(1410, 0, 556, 118), 46, Style.Paper.Lerp(White, .11f + acct * .53f).A(a * (1 - Range(_q, 0, .5f))));
		var username = OnlineSession.Connection.State.Account?.Username;
		float accountLeft = username == null ? 1720 : 1500;
		p.User(V(accountLeft, 70), dark.A(a));
		p.Type(username ?? "登录", accountLeft + 35, 70, 26, dark.A(a), 1784 - accountLeft);
		p.Arrow(V(1845, 69), 11, dark.A(a), 1, 2.5f);
		if (_duration == 0 && a > .93f) Zone("login", new(accountLeft - 41, 0, 1930 - accountLeft, 125));
		float home = (1 - Range(_q, .012f, .296f)) * (1 - _lock);
		float x = Full ? -(1 - home) * 196 : 0;
		float title = Arrive(.245f, .653f) * home, sub = Arrive(.308f, .711f) * home;
		p.Type("DYNAMITE", 113 + x - (1 - title) * 44, 297, 116, dark.A(title), 630, Display, 0, .15f, true);
		p.Type("UNIVERSE", 107 + x - (1 - sub) * 44, 417, 115, Shadow.A(sub), 643, Regular, 0, .15f, true);
		p.Line(114 + x, 514, 798 + x, 514, dark.A(.25f * sub), 1);
		p.Line(114 + x, 514, 115 + x + 132 * sub, 514, dark.A(sub), 5);
		for (int i = 0; i < 3; i++) p.Line(757 + i * 16 + x, 524, 764 + i * 16 + x, 503, DarkViolet.A(sub), 3);
		float play = Arrive(.423f, .819f) * home;
		if (play > 0) Port("play", "游玩", "PLAY", new(110 + x - (Full ? (1 - play) * 73 : 0), 608, 626, 148), play, false, true);
		float set = Arrive(.507f, .896f) * home;
		var sx = 173 + x - (Full ? (1 - set) * 60 : 0);
		if (set > 0)
		{
			float h = Heat("settings");
			p.Settings(V(sx + 20, 837), dark.Lerp(DarkViolet, h).A(set));
			p.Type("设置", sx + 60, 836, 31, dark.A(set));
			p.Type("SETTINGS", sx + 157, 843, 16, Shadow.A(set), 145, Regular);
			if (h > 0) p.Beam(V(sx, 878), V(sx + 216, 878), DarkViolet.A(h), 3);
			if (set > .92f && _duration == 0) Zone("settings", new(120, 764, 389, 153));
		}
		float foot = home * Arrive(.51f, .951f);
		p.Line(76, 986, 837, 986, dark.A(.22f * foot));
		p.Line(1003, 986, 1845, 986, Steel.A(.22f * foot));
		p.Type("DU", 81, 1020, 16, dark.A(foot), 40, Display);
		p.Type(BuildDescription(), 1730, 1021, 16, Steel.A(foot), 730, align: 1);
		p.Logo(V(1796, 1013), Steel.A(foot), Style.Lamp.A(foot), .47f);
		if (_q > .3f)
		{
			for (int j = 0; j < 4; j++)
			{
				float n = Range(_q, Full ? .41f + .066f * (j / 2) : .48f, .98f) * (1 - Range(_lock, 0, .74f));
				bool side = j % 2 == 1;
				float xx = (side ? 1384 : 70) - (j / 2) * (side ? 65 : 0) + (Full ? (1 - n) * (side ? 105 : -105) : 0);
				string id = j switch { 0 => "library", 1 => "store", 2 => "rank", _ => "multi" };
				Port(id, j switch { 0 => "普通选曲", 1 => "谱面商店", 2 => "段位模式", _ => "联机大厅" },
					j == 0 ? "TRACK SELECT" : j == 1 ? "STORE" : "未开放", new(xx, j < 2 ? 325 : 610, 466, 140), n, j >= 2);
			}
			float tip = Range(_q, .79f, 1) * (1 - _lock);
			p.Type("轻点核心收回", 960, 978, 25, White.A(tip), 425, align: .5f);
			if (_q > .60f || _to > 0) Zone("close", new(654, 226, 608, 778));
		}
		if (_pulse > 0 && Full)
		{
			var end = _center + V(-_size * .195f, 14);
			var start = V(645, 680);
			var head = start.Lerp(end, Range(1 - _pulse, 0, .7f));
			p.Beam(head.Lerp(start, .31f), head, Cyan.A(_pulse), 3);
		}
		if (_core.Failed)
		{
			p.Cut(new(684, 1007, 552, 58), 18, Navy.A(.92f), Shadow.A(.95f));
			p.Type("静态预览 · 设备未能启用三维渲染", 960, 1035, 24, White, 512, align: .5f);
		}
	}
	private void Port(string key, string name, string en, Rect2 r, float alpha, bool locked, bool large = false)
	{
		if (alpha <= .002f) return;
		var p = Pen;
		var h = Math.Max(Heat(key), _outgoing == key ? _pulse : 0);
		var cut = r.Size.Y * .36f;
		float x = r.Position.X, y = r.Position.Y, k = r.End.X;
		var baseColor = locked ? Style.Paper.Lightened(.29f) : Navy.Lerp(Style.Ink, .39f);
		var shade = locked ? Style.Paper : Night;
		var title = locked ? Shadow : White;
		var accent = locked ? Grey : Cyan;
		alpha *= locked ? .86f : 1;
		p.Cut(r, cut, baseColor.Lerp(accent, .13f * h).A(alpha), shade.Lerp(accent, .34f * h).A(alpha), 6);
		if (!locked)
		{
			p.Cut(new(x, y, cut + 11, r.Size.Y), cut, Cyan.Darkened(.46f).Lerp(White, h).A(alpha));
			p.Cut(new(k - 144, y, 144, r.Size.Y), cut, Shadow.Lerp(accent, h * .32f).A(alpha));
			for (int i = 0; i < 3; i++)
			{
				float g = Math.Clamp(1.3f - Math.Abs(1 - i + 2 * (h - .5f)), 0, 1) * h;
				p.Arrow(V(k - 102 + 18 * i + 4 * g, y + r.Size.Y * .5f), 14, Cyan.Lerp(White, g).A(alpha * (.52f + .22f * i)), 1, 3 + g);
			}
		}
		else p.Lock(V(k - 121, y + 69), Grey.Lerp(White, h).A(alpha));
		p.Type(name, x + (large ? 117 : 76), y + (large ? 71 : 51), large ? 52 : 35, title.A(alpha));
		p.Type(en, x + (large ? 274 : 76), y + (large ? 80 : 97), large ? 23 : locked ? 22 : 18,
			(locked ? Shadow : Cyan).A(alpha), large ? 171 : 211, locked ? Bold : Display, 0, large ? .21f : 0);
		if (h > 0)
		{
			p.Focus(r, cut, Finger, h, Cyan);
			var m = Math.Clamp(Finger.X, x + cut + 9, k - cut - 10);
			p.Beam(V(m - 46, r.End.Y), V(m + 24, r.End.Y), accent.A(h * alpha), 5);
			p.Line(x + cut, y, k - 6, y, White.A(.75f * h * alpha), 3);
		}
		if (alpha > (locked ? .75f : .91f) && _duration == 0) Zone(key, r, cut);
	}
	private static string BuildDescription()
	{
		if (OS.HasFeature("internal_testdata"))
			return "v0.1.2 · INTERNAL TESTDATA · DO NOT DISTRIBUTE";
		if (OS.HasFeature("public_release"))
			return "v0.1.2 · clean-room public build · no bundled charts";
		if (OS.HasFeature("editor"))
			return "v0.1.2-dev · editor/development build";
		return "v0.1.2 · UNCLASSIFIED EXPORT · DO NOT DISTRIBUTE";
	}
}
