shader_type canvas_item;
render_mode unshaded, blend_premul_alpha;

// Resolve the supersampled optical image over the display pixel, including its alpha.
// Bilinear interpolation alone misses the narrow rails on small previews.
varying vec4 tint;
void vertex(){tint=COLOR;}
void fragment(){
    vec2 dx=dFdx(UV), dy=dFdy(UV);
    float size=max(length(dx/TEXTURE_PIXEL_SIZE),length(dy/TEXTURE_PIXEL_SIZE));
    vec4 model=vec4(0.);
    if(size<1.67){
        model=texture(TEXTURE,UV);
    }else if(size<3.45){
        model=texture(TEXTURE,UV+.25*(dx+dy))+texture(TEXTURE,UV-.25*(dx+dy))
             +texture(TEXTURE,UV+.25*(dx-dy))+texture(TEXTURE,UV-.25*(dx-dy));
        model*=.25;
    }else{
        for(int i=0;i<4;i++){
            for(int j=0;j<4;j++){
                model+=texture(TEXTURE,UV+.25*(dx*(float(i)-1.5)+dy*(float(j)-1.5)));
            }
        }
        model*=.0625;
    }
    COLOR=vec4(model.rgb*tint.rgb,model.a)*tint.a;
}
