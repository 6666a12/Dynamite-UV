shader_type canvas_item;
render_mode blend_add;
uniform float phase;
uniform float uv_song_time;
void fragment(){
    vec2 p = UV-.5;
    float a = atan(p.y,p.x) + phase;
    float r = length(p);
    float ring = abs(r-.31);
    float ticks = step(.89,cos(a*96.)) * step(abs(r-.323),.009);
    float beams = pow(max(0.,cos(a*4.)),24.);
    float fine = exp(-850.*abs(r-.423)) * (.5+.5*cos(3.*a-uv_song_time));
    float wave = exp(-500.*abs(r-.375-.018*sin(7.*a+phase)));
    float h = ticks*.7+exp(-ring*500.)+beams*exp(-ring*35.)+fine+.48*wave;
    COLOR = vec4(mix(vec3(.35,.88,1.),vec3(1.,.65,.39),beams),clamp(h,0.,1.));
}
