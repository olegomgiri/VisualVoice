// Гауссово размытие в одном направлении для свечения; на первом проходе берёт только яркие области.
out vec4 fragColor;
uniform sampler2D uSource;
uniform vec2 uStep;
uniform float uThreshold;

void main()
{
    vec2 st = gl_FragCoord.xy / uRes;
    float w[5] = float[](.227027, .1945946, .1216216, .054054, .016216);
    vec3 sum = vec3(0);
    for (int i = -4; i <= 4; i++)
    {
        vec3 s = texture(uSource, st + uStep * float(i) * 1.5).rgb;
        s = max(s - uThreshold, 0.);
        sum += s * w[abs(i)];
    }
    fragColor = vec4(sum, 1.);
}
