shader_type spatial;
render_mode unshaded;
uniform float uv_song_time;
void fragment(){
    vec2 p = abs(UV-.5);
    float edge = max(p.x,p.y);
    float glow = exp(-36.*(.5-edge));
    float band = .5+.5*cos(61.*edge-uv_song_time*2.);
    vec3 blue = mix(vec3(.005,.04,.13),vec3(.09,.66,.86),.5+.5*NORMAL.y);
    float lit = .42 + .42*NORMAL.x + .25*band;
    ALBEDO = blue*lit + vec3(.19,.83,1.)*(glow+.14*band)
        + vec3(.75,.89,1.)*smoothstep(.479,.499,edge)
        + vec3(.84,.5,.28)*exp(-115.*abs(.32-edge));
}
