// Плавный переход между двумя планами режима «Кино».
out vec4 fragColor;
uniform sampler2D uSceneA;
uniform sampler2D uSceneB;
uniform float uMix;

void main()
{
    vec2 st = gl_FragCoord.xy / uRes;
    fragColor = mix(texture(uSceneA, st), texture(uSceneB, st), uMix);
}
