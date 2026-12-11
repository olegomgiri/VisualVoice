// «Живой фрактал»: объёмная фигура Мандельбульба в луче света. Степень фигуры следует за обертоном,
// громкость разжигает внутренний свет, камера медленно облетает фигуру.
out vec4 fragColor;

float power;
vec4 trap;

mat3 rotY(float a) { float c = cos(a), s = sin(a); return mat3(c, 0, -s, 0, 1, 0, s, 0, c); }
mat3 rotX(float a) { float c = cos(a), s = sin(a); return mat3(1, 0, 0, 0, c, s, 0, -s, c); }

float bulb(vec3 p)
{
    vec3 z = p;
    float dr = 1., r = 0.;
    trap = vec4(1e9);
    int iters = 6 + int(uDetail * 3.);
    for (int i = 0; i < 9; i++)
    {
        if (i >= iters) break;
        r = length(z);
        if (r > 2.) break;
        float theta = acos(clamp(z.z / r, -1., 1.)) * power + uTime * .15;
        float phi = atan(z.y, z.x) * power;
        dr = pow(r, power - 1.) * power * dr + 1.;
        float zr = pow(r, power);
        z = zr * vec3(sin(theta) * cos(phi), sin(phi) * sin(theta), cos(theta)) + p;
        trap = min(trap, vec4(abs(z), dot(z, z)));
    }
    return .5 * log(r) * r / dr;
}

vec3 normalAt(vec3 p, float e)
{
    vec2 k = vec2(1, -1);
    return normalize(k.xyy * bulb(p + k.xyy * e) + k.yyx * bulb(p + k.yyx * e) +
                     k.yxy * bulb(p + k.yxy * e) + k.xxx * bulb(p + k.xxx * e));
}

float softShadow(vec3 ro, vec3 rd)
{
    float res = 1., t = .01;
    for (int i = 0; i < 24; i++)
    {
        if (float(i) > 24. * uQuality) break;
        float h = bulb(ro + rd * t);
        res = min(res, 10. * h / t);
        t += clamp(h, .01, .12);
        if (res < .02 || t > 2.5) break;
    }
    return clamp(res, 0., 1.);
}

void main()
{
    vec2 uv = frameUV(gl_FragCoord.xy);
    vec2 sv = uv;
    sv.y -= .08 * step(uRes.x, uRes.y);                 // в вертикальном кадре фигура чуть выше центра
    float form = (uOvertone - 2.) * (.69 + uSensitivity * .51);
    // Медленный дрейф формы плюс сильная реакция на обертон, чтобы фигура постоянно «дышала».
    power = 3.4 + clamp(form * .55, 0., 7.) + 1.1 * sin(uTime * .13) + .5 * sin(uTime * .31 + 1.7) + .8 * uDynamics;
    float live = uPresence * (.35 + .65 * uEnergy);

    float dist = 4.7 - 2.5 * smoothstep(0., 1., uDolly) - .25 * uPitch - .1 * uEnergy + .15 * sin(uTime * .05);
    mat3 orbit = rotY(uTime * .14) * rotX(.42 + .3 * sin(uTime * .083));
    vec3 ro = orbit * vec3(0, 0, -dist);
    vec3 rd = orbit * normalize(vec3(sv * .62, 1.75));
    vec3 keyDir = normalize(orbit * vec3(-.35, .9, .55));   // свет сверху и из-за фигуры

    // Фон: глубокая тьма, туман и широкий луч сверху.
    vec3 col = uDark * .6;
    float beam = exp(-pow(abs(uv.x + .18 * uv.y) * 1.6, 2.)) * smoothstep(-1.6, 1.4, uv.y);
    col += mix(uSide, uBody, .3) * beam * .22 * (.5 + .5 * live);
    col += uSide * .35 * fbm(uv * 1.1 + vec2(0, -uTime * .02)) * (1. - smoothstep(0., 1.8, length(uv)));

    float t = 0., glow = 0., hit = 0.;
    float bound = dist - 1.4;
    t = max(bound, 0.);
    float pixel = 1. / min(uRes.x, uRes.y);
    for (int i = 0; i < 170; i++)
    {
        if (float(i) > 170. * uQuality) break;
        vec3 p = ro + rd * t;
        float d = bulb(p);
        glow += exp(-d * 30.) * .006;
        if (d < .5 * pixel * t) { hit = 1.; break; }
        t += d * .75;
        if (t > dist + 1.6) break;
    }
    float emissive = 0.;
    if (hit > .5)
    {
        vec3 p = ro + rd * t;
        vec3 n = normalAt(p, pixel * t);
        float diff = clamp(dot(n, keyDir), 0., 1.);
        float sh = diff > .01 ? softShadow(p + n * .002, keyDir) : 0.;
        float rim = pow(1. - clamp(dot(n, -rd), 0., 1.), 4.);
        float ao = clamp(pow(trap.w, .55) * 1.15, 0., 1.);
        float tone = clamp(trap.x * 1.4 + trap.z * .3, 0., 1.);
        vec3 base = mix(palette(tone), uLight, .2) * .75;
        vec3 spec = uLight * pow(max(dot(reflect(rd, n), keyDir), 0.), 32.) * sh;
        // Внутренний огонь в глубоких впадинах, разгорается от голоса.
        float cavity = pow(1. - ao, 5.);
        vec3 inner = mix(uAlt, uBody, .5) * cavity * (.15 + 1.6 * live);
        vec3 cool = vec3(.16, .3, .52);   // холодная заполняющая подсветка для киношного контраста
        vec3 surf = base * (.03 + 1.35 * diff * sh) * ao + cool * .07 * ao * (1. - diff) + mix(uLight, uBody, .4) * rim * .5 + spec * 1.6 + inner;
                float fog = exp(-.18 * max(t - bound, 0.));
        col = mix(col, surf, fog * (.35 + .65 * uPresence));
        emissive = cavity * live + rim * .3;
    }
    col += palette(.55) * glow * (.35 + 1.3 * uGlow) * live;
    col += motes(uv, uTime, mix(uLight, uBody, .4)) * (.25 + .75 * live) * (.6 + beam);
    // Альфа: источник для лучей света (небо в луче и яркие части фигуры).
    float sky = (1. - hit) * beam * .7;
    fragColor = vec4(col * (.5 + .8 * uBright), sky + emissive * .6);
}
