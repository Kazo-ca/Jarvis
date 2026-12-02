// The phone's microphone and speaker in a browser (ADR 0029, section 9). Called by BrowserMicrophone and
// BrowserSpeaker through IJSRuntime; the only call back to .NET gives the blocks of the microphone (ADR 0028,
// section 5). Blocks are signed 16-bit little-endian PCM, 16 kHz, mono, about 100 ms each.

const targetRate = 16000;
const blockSamples = 1600;
const captures = new Map();
let nextCapture = 1;
let playback = null;

export function check() {
    if (!window.isSecureContext) {
        return "InsecurePage";
    }

    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia || !(window.AudioContext || window.webkitAudioContext)) {
        return "NotSupported";
    }

    return null;
}

export async function startCapture(receiver) {
    const reason = check();
    if (reason) {
        throw new Error(reason);
    }

    let stream;
    try {
        stream = await navigator.mediaDevices.getUserMedia({ audio: { channelCount: 1, echoCancellation: true, noiseSuppression: true } });
    } catch (error) {
        throw new Error(error && (error.name === "NotAllowedError" || error.name === "SecurityError") ? "PermissionDenied" : "NoDevice");
    }

    const context = new (window.AudioContext || window.webkitAudioContext)();
    const source = context.createMediaStreamSource(stream);
    // ScriptProcessor rather than an AudioWorklet: one file, and every phone browser has it.
    const processor = context.createScriptProcessor(4096, 1, 1);
    const ratio = context.sampleRate / targetRate;
    const pending = new Int16Array(blockSamples);
    let filled = 0;
    let position = 0;

    processor.onaudioprocess = event => {
        const input = event.inputBuffer.getChannelData(0);
        // Brought down to 16 kHz by averaging each window of the input.
        while (position < input.length) {
            const start = Math.floor(position);
            const end = Math.min(input.length, Math.floor(position + ratio));
            let sum = 0;
            for (let i = start; i < end; i++) {
                sum += input[i];
            }

            const value = Math.max(-1, Math.min(1, sum / Math.max(1, end - start)));
            pending[filled++] = Math.round(value * 32767);
            position += ratio;
            if (filled === blockSamples) {
                receiver.invokeMethodAsync("OnBlock", new Uint8Array(pending.buffer.slice(0)));
                filled = 0;
            }
        }

        position -= input.length;
    };

    source.connect(processor);
    processor.connect(context.destination);
    const id = nextCapture++;
    captures.set(id, { stream, context, source, processor });
    return id;
}

export async function stopCapture(id) {
    const capture = captures.get(id);
    if (!capture) {
        return;
    }

    captures.delete(id);
    capture.processor.onaudioprocess = null;
    capture.source.disconnect();
    capture.processor.disconnect();
    capture.stream.getTracks().forEach(track => track.stop());
    await capture.context.close();
}

export function play(pcm, sampleRate) {
    stop();
    const context = new (window.AudioContext || window.webkitAudioContext)();
    const samples = new Int16Array(pcm.buffer, pcm.byteOffset, Math.floor(pcm.byteLength / 2));
    const buffer = context.createBuffer(1, Math.max(1, samples.length), sampleRate);
    const channel = buffer.getChannelData(0);
    for (let i = 0; i < samples.length; i++) {
        channel[i] = samples[i] / 32767;
    }

    const source = context.createBufferSource();
    source.buffer = buffer;
    source.connect(context.destination);
    return new Promise(resolve => {
        const current = { context, source, resolve };
        playback = current;
        source.onended = () => finish(current, true);
        source.start();
    });
}

export function stop() {
    if (playback) {
        finish(playback, false);
    }
}

function finish(current, played) {
    if (playback === current) {
        playback = null;
    }

    try {
        current.source.onended = null;
        current.source.stop();
    } catch {
        // Already ended.
    }

    current.context.close();
    current.resolve(played);
}
