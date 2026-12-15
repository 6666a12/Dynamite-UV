using System.Text;
using DynamiteUniverse.Storyboard.Sdk;

namespace StoryboardSdkDemo;

/// <summary>A self-contained stage study. The diamond is skinned to one animated GLB joint.</summary>
internal static class Meridian
{
    internal static void Write(string project)
    {
        File.WriteAllText(Path.Combine(project, "orbit.gdshader"), """
            shader_type canvas_item;
            render_mode unshaded;
            uniform float uv_song_time;
            uniform float phase;
            uniform vec3 tint;
            uniform vec2 uv_size;
            uniform sampler2D marks : source_color;
            void fragment() {
                vec2 p = (UV - 0.5) * vec2(uv_size.x / uv_size.y,1.0);
                float d = length(p);
                float a = atan(p.y,p.x) + phase;
                float spokes = pow(max(0.0, cos(96.0*a)), 14.0);
                float ring = 1.0 - smoothstep(0.0,0.004,abs(d-0.337));
                float l = ring + spokes * (1.0 - smoothstep(0.0,0.018,abs(d-0.36)));
                vec2 g = fract(p*16.0+0.5)-0.5;
                float stars = 1.0 - smoothstep(0.0,0.026,length(g));
                stars *= 0.55 + 0.45 * texture(marks,fract(p*4.0)).a;
                vec3 c = vec3(0.012,0.024,0.070) + tint*(0.17*exp(-6.0*d)+0.28*l+stars*0.2);
                c += tint * 0.13 * exp(-32.0*abs(d-0.33)) * (1.0+0.5*sin(uv_song_time*6.0));
                COLOR = vec4(c,1.0);
            }
            """);
        File.WriteAllText(Path.Combine(project, "enamel.gdshader"), """
            shader_type spatial;
            render_mode unshaded, cull_disabled;
            uniform float gold;
            void fragment() {
                vec3 c = mix(vec3(0.04,0.67,0.82),vec3(1.0,0.39,0.04),gold);
                ALBEDO = c * (0.3+0.7*abs(dot(NORMAL, normalize(vec3(-0.6,0.8,0.5)))));
            }
            """);
        WriteDiamond(Path.Combine(project, "diamond.glb"));
    }

    internal static void Build(SceneBuilder scene)
    {
        scene.Backdrop(Backdrop.Replace(new(3,6,18)));
        var a = BarTime.At(0);
        var b = BarTime.At(3);
        var c = BarTime.At(4);
        var d = BarTime.At(7);
        scene.Bars.Rect("dial",1920,1080,-1).Active(a,d).Position(960,540)
            .Material("orbit.gdshader").Texture("marks", "art/signals.png")
            .Uniform("tint.x",0.1).Uniform("tint.y",0.8).Uniform("tint.z",0.88)
            .Track("u.phase", t => t.Key(a,0).Key(d,2.5));
        var world = scene.Bars.Rect("orrery",1280,720).Active(a,d).Position(960,540).Scale(1.5,1.5).Scene3D();
        world.Camera("lens").Position(0,0,6).Set("fov",49);
        world.Sun("key").Rotation(-35,-30,0);
        for (var i = 0; i < 12; i++)
        {
            double angle = i * Math.PI / 6;
            world.Box("fin-" + i, "enamel.gdshader")
                .Position(1.48 * Math.Cos(angle),1.48 * Math.Sin(angle),0).Scale(0.28,0.28,0.68)
                .Uniform("gold", i % 3 == 0 ? 1 : 0)
                .Rotation(25,0,i*30).Track("ry", t => t.Key(a,i*30).Key(d,i*30+540));
        }
        world.Mesh("needle", "enamel.gdshader").Uniform("gold",1)
            .Vertex(-0.075,1.86,0,0,0,0,0,1).Vertex(0.075,1.86,0,1,0,0,0,1)
            .Vertex(0,1.18,0,0.5,1,0,0,1).Triangle(0,1,2)
            .Track("rz",t => t.Key(a,0).Key(d,-360));
        world.Model("diamond","diamond.glb","Lift","enamel.gdshader").Uniform("gold",1)
            .Progress(t => t.Key(a,0).Key(b,1).Key(c,1).Key(d,0));
    }

    private static void WriteDiamond(string path)
    {
        // Positions, joints, weights, inverse bind, key times and joint translations, all 4-byte aligned.
        var json = """
            {"asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0,1]}],
             "nodes":[{"mesh":0,"skin":0},{"name":"LiftJoint"}],
             "meshes":[{"primitives":[{"attributes":{"POSITION":0,"JOINTS_0":1,"WEIGHTS_0":2}}]}],
             "skins":[{"joints":[1],"inverseBindMatrices":3}],
             "animations":[{"name":"Lift","samplers":[{"input":4,"output":5}],
               "channels":[{"sampler":0,"target":{"node":1,"path":"translation"}}]}],
             "buffers":[{"byteLength":288}],
             "bufferViews":[{"buffer":0,"byteLength":72},{"buffer":0,"byteOffset":72,"byteLength":24},
              {"buffer":0,"byteOffset":96,"byteLength":96},{"buffer":0,"byteOffset":192,"byteLength":64},
              {"buffer":0,"byteOffset":256,"byteLength":8},{"buffer":0,"byteOffset":264,"byteLength":24}],
             "accessors":[{"bufferView":0,"componentType":5126,"type":"VEC3","count":6,"min":[-0.32,-0.5,0],"max":[0.32,0.5,0]},
              {"bufferView":1,"componentType":5121,"type":"VEC4","count":6},
              {"bufferView":2,"componentType":5126,"type":"VEC4","count":6},
              {"bufferView":3,"componentType":5126,"type":"MAT4","count":1},
              {"bufferView":4,"componentType":5126,"type":"SCALAR","count":2,"min":[0],"max":[1]},
              {"bufferView":5,"componentType":5126,"type":"VEC3","count":2}]}
            """;
        var header = Encoding.ASCII.GetBytes(json.PadRight((json.Length + 3) & ~3));
        using var w = new BinaryWriter(File.Create(path));
        w.Write(0x46546c67); w.Write(2); w.Write(28 + header.Length + 288);
        w.Write(header.Length); w.Write(0x4e4f534a); w.Write(header); w.Write(288); w.Write(0x004e4942);
        foreach (float v in new float[] { 0,.5f,0, -.32f,0,0, 0,-.5f,0, 0,-.5f,0, .32f,0,0, 0,.5f,0 }) w.Write(v);
        w.Write(new byte[24]);
        for (int i = 0; i < 24; i++) w.Write(i % 4 == 0 ? 1f : 0f);
        for (int i = 0; i < 16; i++) w.Write(i % 5 == 0 ? 1f : 0f);
        foreach (float v in new float[] {0,1, 0,-.52f,0, 0,.52f,0}) w.Write(v);
    }
}
