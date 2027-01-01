shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

// Same uniform contract as GameplayBleedBar. Health, damage trail, pulse, tint and freeze
// continue to come from the shared HUD. The straight rail sits below the original pause box.
uniform float u_health=1.0;
uniform float u_trail_health=1.0;
uniform float u_glow=1.0;
uniform vec3 u_color=vec3(.212,.537,.851);
uniform float u_impact_alpha=0.0;
uniform float u_low_pulse=0.0;
uniform float u_hardcore=0.0;
uniform float u_storyboard_opacity=1.0;
uniform vec4 u_storyboard_tint=vec4(0.);

void fragment(){
    vec2 p=abs(UV*vec2(1152.,194.)-vec2(576.,125.));
    float sdf=max(p.x-520.,p.y-8.);
    float strip=1.-smoothstep(-.6,.6,sdf);
    float end=520.*clamp(u_health,0.,1.);
    float filled=1.-smoothstep(end-.5,end+.5,p.x);
    float trail=1.-smoothstep(u_trail_health*520.-.5,u_trail_health*520.+.5,p.x);
    vec3 c=mix(u_color,u_storyboard_tint.rgb,u_storyboard_tint.a);
    vec3 base=mix(vec3(.1,.15,.23),vec3(.95,.76,.67),trail*(.32+.5*u_impact_alpha));
    vec3 bar=mix(base,c*(.91+u_low_pulse*.25)+.04,filled);
    bar+=filled*(.08*smoothstep(5.,8.,p.y)+.23*smoothstep(end-3.,end,p.x));
    float halo=exp(-abs(max(p.x-end,p.y-7.))*.16)*u_glow*.24*step(.001,u_health);
    COLOR=vec4(strip*bar+halo*c,strip+.3*halo*(1.-strip))*u_storyboard_opacity;
}
