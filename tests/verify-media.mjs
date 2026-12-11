import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { dirname, join, basename } from "node:path";

const [source, ...videos] = process.argv.slice(2);
assert(source && videos.length, "Usage: node verify-media.mjs AUDIO MP4 [MP4...]");
const ffmpeg = process.env.VOICE_GEOMETRY_FFMPEG || "ffmpeg";
const ffprobe = ffmpeg.toLowerCase().endsWith(".exe") ? join(dirname(ffmpeg), "ffprobe.exe") : "ffprobe";
const rate = 12000;

function probe(file) {
    return JSON.parse(execFileSync(ffprobe, ["-v", "error", "-show_streams", "-of", "json", file], { encoding: "utf8" })).streams;
}

function pcm(file) {
    const bytes = execFileSync(ffmpeg, ["-v", "error", "-i", file, "-map", "0:a:0", "-ac", "1",
        "-ar", String(rate), "-f", "f32le", "pipe:1"], { maxBuffer: 16 * 1024 * 1024 });
    const samples = new Float32Array(bytes.length / 4);
    for (let i = 0; i < samples.length; i++) samples[i] = bytes.readFloatLE(i * 4);
    return samples;
}

function alignment(original, encoded, start) {
    const first = start * rate, samples = Math.floor(rate * .52);
    let best = { correlation: -1, lag: 0 };
    for (let lag = -90; lag <= 90; lag++) {
        let both = 0, xa = 0, ya = 0;
        for (let i = 0; i < samples; i += 4) {
            const x = original[first + i], y = encoded[first + i + lag];
            both += x * y;
            xa += x * x;
            ya += y * y;
        }
        const correlation = both / Math.sqrt(xa * ya);
        if (correlation > best.correlation) best = { correlation, lag };
    }
    return best;
}

const reference = pcm(source);
for (const video of videos) {
    const [image, sound] = probe(video);
    const name = basename(video);
    const horizontal = name.includes("16x9"), square = name.includes("1x1");
    const width = horizontal ? 1920 : 1080, height = horizontal || square ? 1080 : 1920;
    const fps = square ? 60 : 30;
    assert.deepEqual([image.codec_name, image.width, image.height, image.pix_fmt, image.avg_frame_rate],
        ["h264", width, height, "yuv420p", fps + "/1"], name);
    assert.equal(sound.codec_name, "aac", name);
    assert(Math.abs(Number(image.start_time)) < .001 && Math.abs(Number(sound.start_time)) < .001, name);
    assert(Math.abs(Number(image.duration) - reference.length / rate) < 1 / fps + .003, name);
    assert(Math.abs(Number(image.duration) - Number(sound.duration)) < 1 / fps + .003, name);
    assert(Math.abs(Number(image.nb_frames) - Math.ceil(reference.length * fps / rate)) <= 1, name);
    const rendered = pcm(video);
    const positions = [Math.min(1, Math.floor(reference.length / rate) - 1)];
    if (reference.length > 10 * rate) positions.push(6, Math.floor(reference.length / rate) - 3);
    const matches = positions.filter(t => t > 0).map(t => alignment(reference, rendered, t));
    for (const match of matches) assert(match.correlation > .94 && Math.abs(match.lag) <= 12, JSON.stringify(match));
    console.log(name, width + "x" + height, fps + " FPS", "H.264/AAC",
        "duration gap " + (1000 * Math.abs(Number(image.duration) - Number(sound.duration))).toFixed(2) + " ms",
        "audio lag " + matches.map(m => (1000 * m.lag / rate).toFixed(2) + " ms").join(", "));
}
