import { audioParameters } from "./audio-settings.mjs";

// Gate and minimum gain from SmartAudioProcessor.cs.
const noiseGate = 0.003;
const minGain = 0.25;
const lookaheadSeconds = 0.005;

class QuietCinemaBalance extends AudioWorkletProcessor {
    static get parameterDescriptors() {
        return Object.entries(audioParameters).map(([name, descriptor]) => ({
            name,
            ...descriptor,
            automationRate: "k-rate"
        }));
    }

    constructor() {
        super();
        const delayFrames = Math.round(sampleRate * lookaheadSeconds);
        this.delayLeft = new Float32Array(delayFrames);
        this.delayRight = new Float32Array(delayFrames);
        this.delayIndex = 0;
        this.gain = 1;
    }

    process(inputs, outputs, parameters) {
        const [left, right] = inputs[0];
        const [outLeft, outRight] = outputs[0];
        if (!left) {
            this.delayLeft.fill(0);
            this.delayRight.fill(0);
            this.gain = 1;
            return true;
        }

        let sumSquares = 0;
        for (let frame = 0; frame < left.length; frame++) {
            sumSquares += left[frame] ** 2 + right[frame] ** 2;
        }
        const rms = Math.sqrt(sumSquares / (2 * left.length));
        const targetLevel = parameters.targetLevel[0];
        const maxGain = parameters.maxGain[0];
        const ceiling = parameters.ceiling[0];
        const desiredGain = rms <= noiseGate ? 1 : Math.min(maxGain, Math.max(minGain, targetLevel / rms));
        const responseTime = desiredGain < this.gain ? parameters.attackMilliseconds[0] : parameters.releaseMilliseconds[0];
        const smoothing = 1 - Math.exp(-1000 / (sampleRate * responseTime));

        for (let frame = 0; frame < left.length; frame++) {
            const index = this.delayIndex;
            this.gain += (desiredGain - this.gain) * smoothing;
            // shortcut: retain the player's hard ceiling, use a lookahead limiter if transients audibly clip.
            outLeft[frame] = Math.min(ceiling, Math.max(-ceiling, this.delayLeft[index] * this.gain));
            outRight[frame] = Math.min(ceiling, Math.max(-ceiling, this.delayRight[index] * this.gain));
            this.delayLeft[index] = left[frame];
            this.delayRight[index] = right[frame];
            this.delayIndex = (index + 1) % this.delayLeft.length;
        }
        return true;
    }
}

registerProcessor("quiet-cinema-balance", QuietCinemaBalance);
