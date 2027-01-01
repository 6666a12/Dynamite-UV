shader_type canvas_item;
render_mode unshaded;

uniform vec4 paper : source_color;
uniform vec4 abyss : source_color;
uniform vec4 tint : source_color;
uniform float open_amount;
uniform float arrival;
uniform float cycle;
uniform float energy;
uniform vec2 focus;
uniform sampler2D facet : source_color, filter_linear_mipmap;
uniform float library;

float line(float v,float w){
    float aa=max(1.,fwidth(v)*.8);
    return 1.-smoothstep(w,w+aa,abs(v));
}
float plate(float x,float lo,float hi){
    return smoothstep(lo-1.5,lo+1.5,x)*(1.-smoothstep(hi-1.5,hi+1.5,x));
}
vec3 piece(vec3 color,vec2 uv,float opacity){
    vec2 c=clamp(uv,vec2(.001),vec2(.999));
    vec4 img=texture(facet,c);
    float light=dot(img.rgb,vec3(.25,.57,.18));
    return mix(color,vec3(.16,.23,.34)*.73+light*.5*paper.rgb,opacity*img.a);
}
void fragment(){
    vec2 p=UV*vec2(1920.,1080.);
    float q=open_amount;
    float d=p.x+p.y*.371;
    float edge=mix(1278.,826.,q)+186.*(1.-arrival);
    float far_edge=mix(2550.,1524.,q);
    float t=d-edge;
    vec3 silver=paper.rgb;
    vec3 ink=abyss.rgb;
    vec3 key=tint.rgb;
    float follow=(sin(cycle*.7854)+.38*cos(cycle*.3927))*energy;
    float spec=exp(-pow(abs((d-767.+q*422.)/612.),2.));
    vec3 material=silver*(.89+spec*.13)+vec3(.021,.018,.017)*(1.-UV.y);
    material=mix(material,silver*.79,q*.84);
    material+=plate(d,248.+49.*q,349.+49.*q)*.014;
    material+=plate(d,324.+49.*q,331.+49.*q)*.012;
    material+=line(d-246.-49.*q,.7)*.017;
    material+=line(d-829.+148.*q,.6)*.031;
    float secondary=t+192.-q*120.-80.*(1.-arrival);
    material-=smoothstep(-1.5,1.5,secondary)*vec3(.128,.113,.088);
    material+=line(secondary,.37)*.105;
    material+=line(secondary-10.,.43)*.075;
    material+=plate(secondary,11.,29.)*.028;
    vec2 left_uv=vec2(.94+(t+.07*p.y)/567.,.17+(p.y+q*145.)/1430.);
    material=piece(material,left_uv,(1.-q)*.61*smoothstep(-265.,-184.,t)*plate(t,-270.,5.));
    material=mix(material,material*1.081+vec3(.017),plate(t,-34.,-5.)*.53);
    material+=line(t+26.,.75)*vec3(.26,.29,.36);
    material+=line(t+4.,.3)*.15;
    material+=.072*exp(-abs(t+16.)/17.)*(1.+.24*follow);
    vec2 delta=(p-focus)/vec2(585.,535.);
    float spot=exp(-2.*dot(delta,delta));
    vec3 dark=ink*.55+vec3(.012,.018,.042);
    dark+=plate(t,.0,411.+q*36.)*.013;
    dark+=key*(.052*spot+.011*follow*spot);
    dark-=vec3(.016)*smoothstep(110.,590.,p.x+p.y*(-.22)-focus.x);
    dark+=.05*line(t-3.,.9);
    dark+=key*.144*exp(-abs(t-2.)/4.);
    vec3 image=mix(material,dark,smoothstep(-1.2,1.2,t));
    vec2 rightuv=vec2(.11+(d-far_edge-.04*p.y)/785.,.82-(p.y+q*91.)/1180.);
    vec3 right=silver*(.7+.22*exp(-abs(d-far_edge-223.)/420.));
    right=piece(right,rightuv,.45*smoothstep(80.,328.,p.y));
    right+=plate(d-far_edge,0.,29.)*.093;
    right+=line(d-far_edge-31.,1.)*.18;
    image=mix(image,right,smoothstep(-1.1,1.1,d-far_edge));
    if(library>.0){
        vec3 floor_color=mix(silver*.83,silver*1.03,exp(-length((p-vec2(430.,470.))/680.)));
        floor_color-=vec3(.137,.123,.092)*plate(d,896.,1120.);
        floor_color+=line(d-892.,1.)*.13;
        floor_color=piece(floor_color,vec2(1.4-d/1450.,(p.y+114.)/1260.),.34);
        vec3 sky=ink*1.23+.047+.055*UV.x;
        sky+=vec3(.023)*plate(d,1660.,1992.);
        image=mix(image,mix(floor_color,sky,smoothstep(1075.,1078.,d)),min(library,1.));
        if(library>1.5){
            float rim=exp(-length((p-focus)/473.));
            vec3 studio=vec3(.046,.085,.146)+ink*.18;
            studio+=floor_color*(.064+.14*rim)+key*.06*rim;
            studio+=plate(d,371.,893.)*.021;
            studio-=smoothstep(570.,1050.,p.y)*.046;
            studio+=line(d-944.,.84)*.052;
            image=studio;
        }
    }
    // Sub-pixel luminance dither is fixed in the material, not randomized each frame.
    image+=(fract(52.982*fract(dot(p,vec2(.06711,.005838))))-.5)/465.;
    COLOR=vec4(image,1.);
}
