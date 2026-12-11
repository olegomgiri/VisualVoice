// «Полёт сквозь фрактал»: камера медленно летит внутри бесконечного кружевного фрактала
// из сферических инверсий. Картинка заполняет весь кадр. Обертон меняет плотность кружева,
// голос зажигает золотые прожилки и свет в глубине.
out vec4 fragColor;

vec4 orb;
float lace;

float de(vec3 p)
{
    float scale = 1.;
    orb = vec4(1e3);
    for (int i = 0; i < 8; i++)
    {
        p = -1. + 2. * fract(.5 * p + .5);          // повторение пространства
        float r2 = dot(p, p);
        orb = min(orb, vec4(abs(p), r2));
        float k = lace / r2;                        // сферическая инверсия
        p *= k;
        scale *= k;
    }
    return .25 * (length(p) - .4) / scale;   // кружево из сфер, без плоских листов
}

vec3 normalAt(vec3 p, float e)
{
    vec2 k = vec2(1, -1);
    return normalize(k.xyy * de(p + k.xyy * e) + k.yyx * de(p + k.yyx * e) + k.yxy * de(p + k.yxy * e) + k.xxx * de(p + k.xxx * e));
}

void main()
{
    vec2 uv = frameUV(gl_FragCoord.xy);
    float live = uPresence * (.35 + .65 * uEnergy);
    float form = (uOvertone - 2.) * (.69 + uSensitivity * .51);
    lace = 1.12 + .06 * clamp(form * .12, 0., 1.) + .04 * sin(uTime * .09) + .015 * uDynamics;

    // Камера плывёт по дуге и медленно поворачивается, как в длинном пролёте.
    float a = uTime * .045 + uDolly * .35;
    vec3 ro = vec3(2.8 * cos(a), .4 + .25 * sin(uTime * .07), 2.8 * sin(a));
    vec3 ta = vec3(0., .2 + .2 * sin(uTime * .05), 0.);
    vec3 fw = normalize(ta - ro), rt = normalize(cross(fw, vec3(sin(uTime * .03) * .2, 1, 0))), up = cross(rt, fw);
    vec3 rd = normalize(uv.x * rt + uv.y * up + 1.6 * fw);

    // Насколько камера близко к стенке: вплотную весь кадр занят светящейся поверхностью и пересвечен.
    float clearance = smoothstep(.0, .12, de(ro));
    float pixel = 1. / min(uRes.x, uRes.y);
    float t = .01, hit = 0., glow = 0.;
    for (int i = 0; i < 160; i++)
    {
        if (float(i) > 160. * uQuality) break;
        float d = de(ro + rd * t);
        glow += exp(-d * 120.) * .008;
        if (d < .4 * pixel * t) { hit = 1.; break; }
        t += d;
        if (t > 12.) break;
    }
    vec3 fogCol = uDark * .5 + uSide * .25;
    vec3 col = fogCol;
    if (hit > .5)
    {
        vec3 p = ro + rd * t;
        vec4 tr = orb;
        vec3 n = normalAt(p, pixel * t);
        vec3 key = normalize(vec3(.4, .8, -.3));
        float diff = clamp(dot(n, key), 0., 1.);
        float occ = clamp(tr.w * 1.6, 0., 1.);
        occ *= occ;
        // Цвет из орбит: тёмный металл, драгоценные вставки и золотые прожилки.
        vec3 base = mix(uSide * .7 + uDark, palette(clamp(tr.y * 1.3, 0., 1.)) * .8, clamp(6. * tr.y, 0., 1.) * .7);
        base = mix(base, uAlt * 1.2, clamp(1. - 2. * tr.z, 0., 1.) * .5);
        float vein = pow(clamp(1. - tr.x * 3., 0., 1.), 6.);
        float spec = pow(max(dot(reflect(rd, n), key), 0.), 40.);
        vec3 surf = base * (.03 + 1.1 * diff * diff) * occ + uLight * spec * occ * 1.2;
        surf += mix(uBody, uLight, .3) * vein * (.1 + 1.1 * live);
        // Крупные гладкие сферы становятся тёмным стеклом с отблеском, чтобы не было плоских пятен.
        float smooth_ = smoothstep(.25, .9, tr.w);
        float fres = pow(1. - clamp(dot(n, -rd), 0., 1.), 4.);
        surf = mix(surf, uDark * .6 + mix(uBody, uLight, .5) * (fres * .9 + spec * 1.5) + palette(.5) * .05, smooth_);      // золото разгорается от голоса
        surf += mix(uSide, uAlt, .5) * pow(1. - clamp(dot(n, -rd), 0., 1.), 3.) * .25 * occ;
        // Если камера проходит вплотную к стенке, не даём кадру залиться светом.
        surf *= mix(.25, 1., smoothstep(.03, .35, t));
        col = mix(fogCol, surf, exp(-.09 * t * t));
    }
    col += palette(.6) * glow * (.3 + 1.2 * uGlow) * live;
    col += motes(uv, uTime, mix(uLight, uBody, .5)) * (.2 + .6 * live);
    col *= mix(.45, 1., clearance);
    col = col / (1. + .6 * max(dot(col, vec3(.33)) - .6, 0.));   // мягкий потолок яркости
    float bright = dot(col, vec3(.33));
    fragColor = vec4(col * (.6 + .9 * uBright), clamp(bright - .5, 0., 1.) * .15);
}
