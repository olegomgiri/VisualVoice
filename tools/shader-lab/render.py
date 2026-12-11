# Тестовый рендер шейдеров Voice Geometry через moderngl -> FFmpeg.
import moderngl, numpy as np, subprocess, sys, argparse, os, time
sys.path.insert(0, os.path.dirname(__file__)); import features
ap = argparse.ArgumentParser()
ap.add_argument('--shaders'); ap.add_argument('--scene', default='fractal'); ap.add_argument('--audio')
ap.add_argument('--out'); ap.add_argument('--w', type=int, default=1080); ap.add_argument('--h', type=int, default=1920)
ap.add_argument('--fps', type=int, default=30); ap.add_argument('--seconds', type=float, default=0)
ap.add_argument('--still', type=float, default=-1); ap.add_argument('--palette', type=int, default=0)
ap.add_argument('--start', type=float, default=0)
ap.add_argument('--overlay', default=None)  # видео, поверх которого смешиваем «экраном»
a = ap.parse_args()
PAL = [(0x080705,0x211409,0xe9aa46,0xffe6a3,0xff763e),(0x080b16,0x191733,0x80e5eb,0xebfaff,0xaf83fb),
       (0x040c13,0x092e3d,0x4ce4ce,0xd1fff0,0x529cfa)]
rgb = lambda c: ((c>>16&255)/255.,(c>>8&255)/255.,(c&255)/255.)
lin = lambda c: tuple(v**2.2 for v in rgb(c))
ctx = moderngl.create_context(standalone=True, backend='egl')
src = lambda n: open(os.path.join(a.shaders, n+'.glsl'), encoding='utf-8').read()
VS = '#version 330\nin vec2 p; void main(){ gl_Position = vec4(p,0,1); }'
head = '#version 330\n' + src('common')
def prog(name): return ctx.program(vertex_shader=VS, fragment_shader=head + src(name))
SHOTS = ['voyage', 'fractal', 'voyage', 'cymatics']   # режим «Кино», как в GpuRenderer.cs
SHOT, FADE = 8.0, 1.6
scenes = {n: prog(n) for n in (SHOTS if a.scene == 'cinema' else [a.scene])}
scene = list(scenes.values())[0]
blur, post, mixp = prog('blur'), prog('post'), prog('mix')
rays = prog('rays') if os.path.exists(os.path.join(a.shaders,'rays.glsl')) else None
quad = ctx.buffer(np.array([-1,-1,1,-1,-1,1,1,1],'f4'))
vaos = {id(p): ctx.vertex_array(p, [(quad,'2f','p')]) for p in list(scenes.values()) + [blur,post,mixp] + ([rays] if rays else [])}
W,H = a.w, a.h
def tex(w,h): t = ctx.texture((w,h),4,dtype='f2'); t.filter=(moderngl.LINEAR,moderngl.LINEAR); t.repeat_x=t.repeat_y=False; return t, ctx.framebuffer([t])
sceneT, sceneF = tex(W,H); sceneBT, sceneBF = tex(W,H); mixT, mixF = tex(W,H); raysT, raysF = tex(W//2,H//2)
b1 = [tex(W//4,H//4) for _ in range(2)]; b2 = [tex(W//8,H//8) for _ in range(2)]
outT = ctx.renderbuffer((W,H), 4); outF = ctx.framebuffer([outT])
feat = features.analyse(a.audio) if a.audio else None
def set(p, **kw):
    for k,v in kw.items():
        if k in p: p[k].value = v
def voice(t):
    if not feat: return dict(uEnergy=.7,uPresence=1.,uOvertone=8.,uPitch=.5,uCentroid=.5,uDynamics=.1)
    i = min(len(feat['energy'])-1, int(t*feat['fps']))
    return dict(uEnergy=float(feat['energy'][i]),uPresence=float(feat['presence'][i]),uOvertone=float(feat['overtone'][i]),
                uPitch=float(feat['pitch'][i]),uCentroid=float(feat['centroid'][i]),uDynamics=float(min(1,feat['dynamics'][i])))
pal = PAL[a.palette]
common = dict(uQuality=1.,uDetail=.72,uGlow=.6,uBright=.75,uDensity=.6,uSeed=17.,uSensitivity=.54,uFollow=1.,
              uDark=lin(pal[0]),uSide=lin(pal[1]),uBody=lin(pal[2]),uLight=lin(pal[3]),uAlt=lin(pal[4]))
motion = 0.
def frame(t, n):
    global motion
    v = voice(t)
    for p in list(scenes.values())+[blur,post,mixp]+([rays] if rays else []): set(p, **common, **v)
    tm = t*(.28+.38*1.9)
    if a.scene == 'cinema':
        k = int(t // SHOT); within = t - k*SHOT
        A = scenes[SHOTS[k % len(SHOTS)]]
        set(A, uRes=(W,H), uTime=tm, uDolly=.4+.6*within/SHOT); sceneF.use(); vaos[id(A)].render(moderngl.TRIANGLE_STRIP)
        m = max(0., (within - (SHOT-FADE))/FADE); m = m*m*(3-2*m)
        src = sceneT
        if m > 0:
            B = scenes[SHOTS[(k+1) % len(SHOTS)]]
            set(B, uRes=(W,H), uTime=tm, uDolly=.4+.6*(within-SHOT)/SHOT); sceneBF.use(); vaos[id(B)].render(moderngl.TRIANGLE_STRIP)
            sceneT.use(0); sceneBT.use(1); set(mixp, uRes=(W,H), uSceneA=0, uSceneB=1, uMix=m); mixF.use(); vaos[id(mixp)].render(moderngl.TRIANGLE_STRIP)
            src = mixT
    else:
        set(scene, uRes=(W,H), uTime=tm, uDolly=0.); sceneF.use(); vaos[id(scene)].render(moderngl.TRIANGLE_STRIP); src = sceneT
    if rays:
        src.use(0); set(rays, uRes=(W//2,H//2), uSource=0); raysF.use(); vaos[id(rays)].render(moderngl.TRIANGLE_STRIP)
    def pyramid(src_t, chain, thr):
        w,h = chain[0][0].size
        src_t.use(0); set(blur, uRes=(w,h), uSource=0, uStep=(1/w,0), uThreshold=thr); chain[0][1].use(); vaos[id(blur)].render(moderngl.TRIANGLE_STRIP)
        chain[0][0].use(0); set(blur, uStep=(0,1/h), uThreshold=0.); chain[1][1].use(); vaos[id(blur)].render(moderngl.TRIANGLE_STRIP)
        return chain[1][0]
    bl1 = pyramid(src, b1, .35); bl2 = pyramid(bl1, b2, 0.)
    src.use(0); bl1.use(1); bl2.use(2); raysT.use(3)
    set(post, uOverlay=float(a.overlay is not None), uRes=(W,H), uScene=0, uBloom1=1, uBloom2=2, uRays=3, uFrame=float(n), uTime=t)
    outF.use(); vaos[id(post)].render(moderngl.TRIANGLE_STRIP)
    return outF.read(components=3)
if a.still >= 0:
    t0=time.time(); data = frame(a.still, 0); print('frame s', time.time()-t0)
    subprocess.run(['ffmpeg','-v','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s',f'{W}x{H}','-i','-','-vf','vflip',a.out], input=data)
    sys.exit()
dur = a.seconds or feat['duration']; n = int(dur*a.fps)
cmd = ['ffmpeg','-v','error','-y','-f','rawvideo','-pix_fmt','rgb24','-s',f'{W}x{H}','-r',str(a.fps),'-i','-']
# Входы: 0 = кадры, 1 = звук (если задан), затем видео для наложения.
if a.audio: cmd += ['-ss',str(a.start),'-i',a.audio]
if a.overlay:
    vi = 2 if a.audio else 1
    cmd += ['-i', a.overlay, '-filter_complex',
            f"[0:v]vflip,format=gbrp[fx];[{vi}:v]scale={W}:{H}:force_original_aspect_ratio=increase,crop={W}:{H},fps={a.fps},format=gbrp[bg];[bg][fx]blend=all_mode=screen,format=yuv420p[v]",
            '-map','[v]','-map',f'{vi}:a' if not a.audio else '1:a']
    vf = []
else:
    cmd += ['-map','0:v'] + (['-map','1:a'] if a.audio else [])
    vf = ['-vf','vflip']
if a.audio or a.overlay: cmd += ['-c:a','aac','-b:a','320k','-shortest']
cmd += vf + ['-c:v','libx264','-preset','slow','-crf','14','-tune','film','-x264-params','aq-mode=3','-pix_fmt','yuv420p',
        '-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-movflags','+faststart',a.out]
pr = subprocess.Popen(cmd, stdin=subprocess.PIPE); t0=time.time()
for i in range(n):
    pr.stdin.write(frame(a.start + i/a.fps, i))
    if i % 30 == 0: print(i, n, round(time.time()-t0,1), flush=True)
pr.stdin.close(); pr.wait()
