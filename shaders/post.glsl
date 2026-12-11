// Финальная обработка: свечение (bloom), тональная кривая, виньетка и дизеринг против полос.
out vec4 fragColor;
uniform sampler2D uScene;
uniform sampler2D uBloom1;
uniform sampler2D uBloom2;
uniform float uFrame;
uniform sampler2D uRays;

vec3 aces(vec3 x) { return clamp((x * (2.51 * x + .03)) / (x * (2.43 * x + .59) + .14), 0., 1.); }

void main()
{
    vec2 st = gl_FragCoord.xy / uRes;
    vec2 c = st - .5;
    // Едва заметное хроматическое смещение по краям кадра.
    float ca = .0018 * dot(c, c);
    vec3 col = vec3(texture(uScene, st - c * ca).r, texture(uScene, st).g, texture(uScene, st + c * ca).b);
    vec3 bloom = texture(uBloom1, st).rgb * .6 + texture(uBloom2, st).rgb * .8;
    col += bloom * (.2 + .8 * uGlow);
    col += texture(uRays, st).rgb * (.6 + 1.2 * uGlow);
    col = aces(col * .95);
    col *= 1. - .55 * pow(length(c * vec2(1., uRes.y / uRes.x * .6 + .4)), 2.2);
    col = pow(col, vec3(1. / 2.2));
    // Для наложения поверх видео опускаем чёрную точку: тёмный фон станет прозрачным при смешивании «экран».
    col = mix(col, max(col - .07, 0.) / .93, uOverlay);
    // Треугольный шум в 1/255 убирает ступеньки на тёмных градиентах после сжатия.
    // Узор шума одинаков во всех кадрах: мерцающий шум раздувал файл в разы, и видео тормозило в плеере.
    vec2 seed = gl_FragCoord.xy;
    float n = hash12(seed) + hash12(seed + 31.7) - 1.;
    col += n / 255.;
    fragColor = vec4(col, 1.);
}
