// Объёмные лучи света: радиальное размытие яркой маски к точке источника над фигурой.
out vec4 fragColor;
uniform sampler2D uSource;

void main()
{
    vec2 st = gl_FragCoord.xy / uRes;
    vec2 lightPos = vec2(.42, 1.02);
    vec2 delta = (st - lightPos) / 64. * .9;
    vec2 s = st;
    float decay = 1., sum = 0.;
    vec3 tint = vec3(0);
    for (int i = 0; i < 64; i++)
    {
        s -= delta;
        vec4 c = texture(uSource, s);
        float m = c.a;
        tint += c.rgb * m * decay;
        sum += m * decay;
        decay *= .965;
    }
    fragColor = vec4(tint / 64. * 2.5 + vec3(sum / 64.) * .02, 1.);
}
