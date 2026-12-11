# Упрощённый анализ голоса для тестового рендера (в приложении это делает AudioAnalysis.cs).
import numpy as np, subprocess, sys
def load(path, rate=12000):
    raw = subprocess.run(['ffmpeg','-v','error','-i',path,'-ac','1','-ar',str(rate),'-f','f32le','-'],capture_output=True).stdout
    return np.frombuffer(raw, np.float32), rate
def analyse(path, fps=50):
    x, sr = load(path); hop = sr//fps; n = 2048; win = np.hanning(n)
    frames = []
    for i in range(0, max(1,len(x)-n), hop):
        s = x[i:i+n]*win; sp = np.abs(np.fft.rfft(s)); f = np.fft.rfftfreq(n, 1/sr)
        rms = np.sqrt(np.mean(x[i:i+n]**2))
        cen = (sp*f).sum()/(sp.sum()+1e-9)
        # основной тон: автокорреляция в 70..400 Гц
        ac = np.correlate(s, s, 'full')[n-1:]; lo, hi = sr//400, sr//70
        lag = lo + np.argmax(ac[lo:hi]); f0 = sr/lag if ac[lag] > .3*ac[0] else 0
        ov = 0
        if f0:
            amps = [sp[int(round(k*f0/(sr/n)))] if k*f0 < sr/2 else 0 for k in range(1, 30)]
            ov = 4 + int(np.argmax(amps[3:]))  # доминирующая верхняя гармоника (с 4-й)
        frames.append((rms, cen, f0, ov))
    a = np.array(frames, float)
    e = a[:,0]/ (np.percentile(a[:,0], 97)+1e-9); e = np.clip(e,0,1)
    cen = np.clip((a[:,1]-300)/2500,0,1)
    ov = a[:,3].copy(); last=8
    for i in range(len(ov)):
        if ov[i]==0: ov[i]=last
        last=ov[i]
    def smooth(v, k):
        out = v.copy()
        for i in range(1,len(v)): out[i] = out[i-1] + (v[i]-out[i-1])*k
        return out
    # медиана против скачков между соседними гармониками
    ov = np.array([np.median(ov[max(0,i-12):i+13]) for i in range(len(ov))])
    pres = smooth((e>.08).astype(float), .05)
    pitch = np.clip((np.where(a[:,2]>0,a[:,2],np.nan)-80)/250,0,1); pitch = np.nan_to_num(pitch, nan=.5)
    return dict(energy=smooth(e,.15), centroid=smooth(cen,.04), overtone=smooth(ov,.04), presence=pres,
                pitch=smooth(pitch,.03), dynamics=np.abs(np.gradient(smooth(e,.15)))*20, duration=len(x)/sr, fps=fps)
