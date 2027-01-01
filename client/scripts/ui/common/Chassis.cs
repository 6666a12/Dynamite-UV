using Godot;
namespace DynamiteUniverse.Ui;

internal sealed partial class Chassis : ColorRect
{
    private readonly ShaderMaterial _plate = new();
    private string _last = "";
    public override void _Ready()
    {
        ZIndex = -9; Size = new(1920, 1080);
        MouseFilter = MouseFilterEnum.Ignore;
        _plate.Shader = GD.Load<Shader>("res://shaders/ui/chassis.gdshader");
        Material = _plate;
    }
    public void Set(Finish style, float q, float arrival, float phase, bool live, Vector2 center, float library = 0)
    {
        if (_last != style.Id)
        {
            _last = style.Id;
            _plate.SetShaderParameter("paper", style.Paper);
            _plate.SetShaderParameter("abyss", style.Body);
            _plate.SetShaderParameter("tint", style.Accent);
            _plate.SetShaderParameter("facet", GD.Load<Texture2D>(style.File("-rail.png")));
        }
        _plate.SetShaderParameter("open_amount", q);
        _plate.SetShaderParameter("arrival", arrival);
        _plate.SetShaderParameter("cycle", phase);
        _plate.SetShaderParameter("energy", live ? 1 : 0);
        _plate.SetShaderParameter("focus", center);
        _plate.SetShaderParameter("library", library);
    }
}
