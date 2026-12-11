// Общие входные данные для всех шейдеров Voice Geometry.
uniform vec2  uRes;       // размер кадра в пикселях
uniform float uTime;      // время анимации (уже учитывает скорость)
uniform float uEnergy;    // громкость 0..1
uniform float uPresence;  // присутствие голоса 0..1 (пауза -> 0)
uniform float uOvertone;  // плавный номер доминирующей гармоники
uniform float uPitch;     // масштаб основного тона 0..1
uniform float uCentroid;  // спектральный центр тяжести 0..1
uniform float uDynamics;  // изменение громкости
uniform float uDetail;    // сложность геометрии 0..1
uniform float uGlow;      // свечение 0..1
uniform float uBright;    // яркость 0..1
uniform float uDensity;   // количество частиц 0..1
uniform float uSeed;
uniform float uSensitivity;
uniform float uFollow;    // 1 = цвет следует за спектром
uniform vec3  uDark, uSide, uBody, uLight, uAlt;
uniform float uDolly;     // 0..1: ход камеры внутри текущего плана в режиме «Кино»
uniform float uQuality;   // 1 = экспорт, меньше = быстрый предпросмотр (меньше шагов луча)
uniform float uOverlay;   // 1 = картинка накладывается поверх видео (чёрный фон)

const float PI = 3.14159265359;

float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }

float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3. - 2. * f);
    return mix(mix(hash12(i), hash12(i + vec2(1, 0)), u.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), u.x), u.y);
}

float fbm(vec2 p)
{
    float s = 0., a = .5;
    for (int i = 0; i < 5; i++) { s += a * noise(p); p = mat2(1.6, 1.2, -1.2, 1.6) * p; a *= .5; }
    return s;
}

// Цвет из палитры: t = 0..1 проходит Body -> Alt -> Light.
vec3 palette(float t)
{
    float hue = uFollow * (.25 + .6 * uCentroid);
    vec3 a = mix(uBody, uAlt, clamp(hue, 0., 1.));
    vec3 c = mix(a, uAlt, smoothstep(.2, .8, t));
    return mix(c, uLight, smoothstep(.75, 1., t));
}

// Координаты относительно короткой стороны: центр (0,0), короткая сторона = 2.
vec2 frameUV(vec2 fragCoord)
{
    return (2. * fragCoord - uRes) / min(uRes.x, uRes.y);
}

vec3 backdrop(vec2 uv)
{
    float r = length(uv * vec2(.8, .65));
    vec3 c = mix(uSide * .55, uDark, smoothstep(.0, 1.5, r));
    float mist = fbm(uv * 1.3 + vec2(uTime * .02, -uTime * .015));
    return c + uSide * .25 * mist * (1. - smoothstep(.3, 1.8, r));
}

// Светящаяся пыль в лучах света: несколько слоёв с параллаксом и мягким боке.
vec3 motes(vec2 uv, float t, vec3 tint)
{
    vec3 acc = vec3(0);
    for (int L = 0; L < 4; L++)
    {
        float depth = 1. + float(L) * .9;
        vec2 p = uv * (3. + float(L) * 2.2) + vec2(t * .05 * depth, -t * (.07 + .02 * float(L))) + float(L) * 17.3;
        vec2 cell = floor(p), f = fract(p) - .5;
        float h = hash12(cell + uSeed);
        if (h > .35 + .4 * (1. - uDensity)) {
            vec2 o = vec2(hash12(cell + 3.1), hash12(cell + 7.7)) - .5;
            o += .25 * vec2(sin(t * .7 + h * 40.), cos(t * .5 + h * 30.));
            float d = length(f - o * .46);   // пылинка целиком помещается в свою ячейку
            float size = .035 + .05 * (L == 0 ? 2.2 : 1.) * hash12(cell + 1.3);
            float soft = L == 0 ? .5 : .15;            // ближний слой размыт (глубина резкости)
            float disc = smoothstep(size, size * soft, d);
            float tw = .6 + .4 * sin(t * (1. + h * 3.) + h * 50.);
            acc += tint * disc * tw * (L == 0 ? .25 : .55 / depth);
        }
    }
    return acc;
}
