shader_type canvas_item;
render_mode unshaded;

uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform float amount;
uniform float softness;

void fragment(){
    vec3 stage=textureLod(scene,SCREEN_UV,softness*amount).rgb;
    COLOR=vec4(mix(stage,vec3(.026,.044,.09),.41*amount),amount);
}
