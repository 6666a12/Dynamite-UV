namespace DynamiteUniverse.Ui;

internal static class OpticalShaders
{
    internal const string Block = """
        #version 450
        layout(std140,set=0,binding=0) uniform Motion {
            mat4 bones[21];
            vec4 camera;
            vec4 settings;
        };
        #define eye vec3(0.,0.,camera.x)
        #define pulse camera.y
        #define size vec2(camera.z)
        #define passes int(settings.x)

        """;
    private const string Attributes = """
        layout(location=0) in vec3 pos;
        layout(location=1) in vec3 normal;
        layout(location=2) in vec2 attr;

        """;
    internal const string DepthVertex = Block + Attributes + """
        void main(){
            vec3 p=(bones[int(attr.y)]*vec4(pos,1.)).xyz;
            vec3 l=normalize(vec3(-4.,5.,8.));
            vec3 h=normalize(cross(vec3(0.,1.,0.),l));
            vec3 v=vec3(dot(h,p),dot(cross(l,h),p),-dot(l,p))/14.;
            gl_Position=vec4(v.xy,v.z*.5+.5,1.);
        }
        """;
    internal const string Vertex = Block + Attributes + """
        layout(location=0) out vec3 N;
        layout(location=1) out vec3 P;
        layout(location=2) flat out int material;
        void main(){
            mat4 m=bones[int(attr.y)];
            material=int(attr.x);
            P=(m*vec4(pos,1.)).xyz;
            N=transpose(inverse(mat3(m)))*normal;
            float w=camera.x-P.z;
            gl_Position=vec4(P.xy*vec2(camera.w,-camera.w),1.01*(w-1.),w);
        }
        """;
    internal const string Materials = Block + """
        layout(std140,set=0,binding=1) uniform Optics {
            vec3 palette[12];
            vec4 cut[72];
            vec4 dimensions;
            vec4 finish;
        };
        #define stoneSize dimensions.xy
        #define ior dimensions.z
        #define clarity dimensions.w
        #define metal finish.x
        #define rough finish.y
        layout(set=0,binding=2) uniform sampler2D film;
        layout(set=0,binding=3) uniform sampler2DShadow shade;
        layout(location=0) in vec3 N;
        layout(location=1) in vec3 P;
        layout(location=2) flat in int material;
        layout(location=0) out vec4 frag;

        """;
}
