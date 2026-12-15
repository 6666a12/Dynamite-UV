using DynamiteUniverse.Storyboard.Sdk;

namespace StoryboardSdkDemo;

/// <summary>Two opposing joint animations inside a filtered, clipped astrolabe.</summary>
internal static class Ensemble
{
    internal static void Write(string project)
    {
        File.WriteAllText(Path.Combine(project, "split.gdshader"), """
            shader_type canvas_item;
            render_mode unshaded, blend_disabled;
            uniform float gain;
            void fragment() {
                vec4 c = texture(TEXTURE, UV);
                c.g *= gain;
                COLOR = c;
            }
            """);
        File.WriteAllText(Path.Combine(project, "grade.gdshader"), """
            shader_type canvas_item;
            render_mode unshaded, blend_disabled;
            void fragment() {
                vec4 c = texture(TEXTURE, UV);
                COLOR = vec4(c.r, c.g + c.b * 0.3, c.b, c.a);
            }
            """);
    }

    internal static void Build(SceneBuilder scene)
    {
        var a = BarTime.At(0);
        var b = BarTime.At(3);
        var d = BarTime.At(7);
        scene.Backdrop(Backdrop.Replace(new(3,6,18)));
        scene.Bars.Rect("dial",1920,1080,-1).Active(a,d).Position(960,540)
            .Material("orbit.gdshader").Texture("marks", "art/signals.png")
            .Uniform("tint.x",.1).Uniform("tint.y",.65).Uniform("tint.z",.92)
            .Track("u.phase", t => t.Key(a,0).Key(d,2.5));
        var group = scene.Bars.Group("ensemble").Active(a,d);
        group.ClipRect(360, 50, 1200, 980);
        group.Filter("split","split.gdshader").Track("u.gain", t => t.Key(a,.5).Key(b,.85).Key(d,.5));
        group.Filter("grade","grade.gdshader");
        var rail = group.Group("rail",-1).Active(a,d);
        rail.Filter("dim","split.gdshader").Uniform("gain",.5);
        rail.Rect("axis",1600,6).Active(a,d).Position(960,540).Tint(new(0,255,255));
        var world = group.Rect("sky",1920,1080).Active(a,d).Position(960,540).Scene3D();
        world.Camera("lens").Position(0,0,6).Set("ortho",6);
        world.Sun("key").Rotation(-22,-16,0).Set("energy",2);
        world.Node("frame").Track("rz", t => t.Key(a,0).Key(d,-180));
        world.Node("ring").Parent("frame").Scale(1.05,1.05,1);
        world.Surface("gold","enamel.gdshader").Uniform("gold",1);
        world.Surface("ice","enamel.gdshader").Uniform("gold",0);
        world.Surface("porcelain").Pbr(.62,.84,1,.25,.4);
        world.DefineMesh("tick")
            .Vertex(-.06,1.86,0,0,0,0,0,1).Vertex(.06,1.86,0,1,0,0,0,1)
            .Vertex(0,1.54,0,.5,1,0,0,1).Triangle(0,1,2);
        world.Instances("ray", "tick", 24, (i, item) => item.Parent("ring").Paint("gold")
            .Uniform("gold",i % 3 == 0 ? 1 : 0).Rotation(0,0,15*i));
        for (int i = 0; i < 4; i++)
        {
            var angle = i * Math.PI / 2;
            world.Box("bead" + i).Parent("frame").Position(2.5*Math.Cos(angle),2.5*Math.Sin(angle),0)
                .Rotation(28,28,45).Scale(.16,.16,.16).Paint("porcelain").Set("red",i % 2);
        }
        world.DefineModel("gem","diamond.glb");
        world.Instances("twin","gem",2,(i,item) => item.Position(i == 0 ? -.7 : .7,0,0)
            .Slot(0,i == 0 ? "gold" : "ice").Progress(t => t.Key(a,i).Key(b,1-i).Key(d,i)), "Lift");
        world.ImagePlane("badge","art/signals.png",.52).Position(0,0,.5).Billboard();
        scene.Bars.Rect("reference",80,6,1).Active(a,d).Position(260,540).Tint(new(0,255,255));
    }
}
