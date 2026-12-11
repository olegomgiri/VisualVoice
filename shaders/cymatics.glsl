// «Живая киматика»: светящийся песок собирается в узоры Хладни на парящем диске.
// Камера смотрит на диск под углом, обертон меняет число осей симметрии и колец.
out vec4 fragColor;

// Колебание круглой пластины: n осей симметрии, m колец (приближение функций Бесселя).
float plate(vec2 p, float n, float m, float phase)
{
    float r = length(p) + 1e-4, a = atan(p.y, p.x);
    return cos(n * a + phase) * sin(m * PI * r + .5) / sqrt(.35 + r);
}

float field(vec2 p, float form)
{
    float k = floor(form), f = smoothstep(.15, .85, fract(form));
    float ph = uTime * .11;
    float a = plate(p, 3. + k, 2. + floor(k * .6), ph) + .55 * plate(p, 6. + 2. * k, 4. + k * .5, -ph * .7);
    float b = plate(p, 4. + k, 2. + floor((k + 1.) * .6), ph) + .55 * plate(p, 8. + 2. * k, 4.5 + k * .5, -ph * .7);
    return mix(a, b, f);
}

float sandAt(vec2 p, float form, float width)
{
    vec2 flow = vec2(fbm(p * 3. + uTime * .05), fbm(p * 3. - uTime * .04 + 7.)) - .5;
    return exp(-abs(field(p + flow * .008, form)) / width);
}

void main()
{
    vec2 uv = frameUV(gl_FragCoord.xy);
    float portrait = step(uRes.x, uRes.y);
    float live = uPresence * (.3 + .7 * uEnergy);
    float form = clamp((uOvertone - 2.) * (.69 + uSensitivity * .51) * .5 + uDetail * 1.5, 0., 12.);
    float width = .05 + .05 * (1. - uDetail);

    float yaw = uTime * .05;
    float camDist = 2.9 - 1.5 * smoothstep(0., 1., uDolly);
    float tilt = .62 + .05 * sin(uTime * .07) + .25 * smoothstep(0., 1., uDolly);   // в «Кино» камера поднимается над диском
    vec3 ro = vec3(sin(yaw) * cos(tilt), sin(tilt), -cos(yaw) * cos(tilt)) * camDist;
    vec3 target = vec3(0, -.12 - .1 * portrait, 0);
    vec3 fw = normalize(target - ro), rt = normalize(cross(vec3(0, 1, 0), fw)), up = cross(fw, rt);
    vec3 rd = normalize(fw * 1.9 + rt * uv.x * (.85 - .15 * portrait) + up * uv.y * (.85 - .15 * portrait));

    vec3 col = uDark * .6;
    float beam = exp(-pow(abs(uv.x + .15 * uv.y) * 1.5, 2.)) * smoothstep(-1.8, 1.4, uv.y);
    col += mix(uSide, uBody, .3) * beam * .2 * (.5 + .5 * live);
    col += uSide * .3 * fbm(uv * 1.2 + vec2(0, -uTime * .02));
    float emissive = 0.;

    float t = -ro.y / rd.y;
    if (rd.y < 0. && t > 0.)
    {
        vec3 p = ro + rd * t;
        vec2 q = p.xz * (1.08 + .12 * (1. - uPitch)) * (1. - .04 * uEnergy);
        float r = length(q);
        float disc = 1. - smoothstep(.97, 1., r);
        // Вокруг диска тёмная вода: рябь расходится от диска и отражает его свет, кадр не пустеет.
        float wave = sin(r * 26. - uTime * 1.6) * exp(-(r - 1.) * 1.2);
        vec3 water = uDark * .5 + palette(.55) * (.5 + .5 * wave) * .12 * exp(-(r - 1.) * 1.5) * (.4 + live);
        col = mix(col, water + col * .3, smoothstep(1., 1.08, r) * exp(-t * .15));
        if (r < 1.06)
        {
            float s = sandAt(q, form, width);
            float e = .004;
            vec2 grad = vec2(sandAt(q + vec2(e, 0), form, width) - s, sandAt(q + vec2(0, e), form, width) - s) / e;
            vec3 n = normalize(vec3(-grad.x * .018, 1., -grad.y * .018));
            vec3 key = normalize(vec3(-.3, 1., .4));
            float diff = clamp(dot(n, key), 0., 1.);
            float grain = hash12(floor(q * 900.) + floor(uTime * 8.));
            float sparkle = step(.985 - .02 * uDensity, grain) * s;
            // Поверхность диска: тёмное зеркало с отражением луча и мягкой рябью.
            float fres = pow(1. - clamp(-rd.y, 0., 1.), 4.);
            float ripple = .5 + .5 * sin(r * 40. - uTime * 1.3);
            vec3 plateCol = uDark * .5 + uSide * (.2 + .25 * ripple * (1. - r)) + mix(uSide, uBody, .3) * fres * .5;
            vec3 sandCol = mix(palette(.25 + .5 * uCentroid), uLight, .25 + .35 * s);
            vec3 surf = plateCol * (1. - s * .8) + sandCol * s * (.25 + 1.2 * diff) * (.35 + 1.3 * live);
            surf += uLight * sparkle * (.6 + 1.5 * live);
            surf += palette(.7) * pow(s, 3.) * .5 * live;   // светящиеся гребни
            col = mix(col, surf, disc);
            // Светящаяся кромка диска.
            col += palette(.6) * exp(-abs(r - .99) * 60.) * (.4 + 1.2 * live) * (.4 + uGlow);
            emissive = disc * pow(s, 3.) * live * .12;
        }
    }
    col += motes(uv, uTime, mix(uLight, uBody, .4)) * (.25 + .75 * live) * (.6 + beam);
    fragColor = vec4(col * (.5 + .8 * uBright), clamp(emissive + beam * .35 * step(.0, rd.y), 0., 1.));
}
