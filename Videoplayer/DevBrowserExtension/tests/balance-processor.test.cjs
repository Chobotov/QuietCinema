const assert = require("node:assert/strict");
const { test } = require("node:test");

let BalanceProcessor;
let defaultParameters;
test.before(async () => {
    globalThis.AudioWorkletProcessor = class {};
    globalThis.registerProcessor = (name, Processor) => {
        assert.equal(name, "quiet-cinema-balance");
        BalanceProcessor = Processor;
    };
    await import("../balance-processor.js");
    defaultParameters = Object.fromEntries(BalanceProcessor.parameterDescriptors.map(({ name, defaultValue }) => [name, [defaultValue]]));
});

function createProcessor(sampleRate) {
    globalThis.sampleRate = sampleRate;
    return new BalanceProcessor();
}

function render(processor, leftLevel, rightLevel = leftLevel, parameters = defaultParameters) {
    const left = new Float32Array(128).fill(leftLevel);
    const right = new Float32Array(128).fill(rightLevel);
    const output = [new Float32Array(128), new Float32Array(128)];
    processor.process([[left, right]], [output], parameters);
    return output;
}

test("raises quiet audio and reduces loud audio toward the target RMS", () => {
    const processor = createProcessor(48000);
    let output;
    for (let block = 0; block < 1000; block++) {
        output = render(processor, 0.05);
    }
    assert.ok(output[0][127] > 0.14);

    for (let block = 0; block < 75; block++) {
        output = render(processor, 0.6);
    }
    assert.ok(Math.abs(output[0][127] - 0.15) < 0.001);
});

test("does not amplify low-level noise and uses the same gain on both channels", () => {
    const processor = createProcessor(48000);
    render(processor, 0.001, 0.0005);
    const [left, right] = render(processor, 0.001, 0.0005);
    assert.ok(Math.abs(left[127] - 0.001) < 1e-7);
    assert.equal(left[127], 2 * right[127]);
});

test("adds a five-millisecond delay at the actual audio sample rate", () => {
    for (const [sampleRate, delayedFrames] of [[44100, 221], [48000, 240]]) {
        const processor = createProcessor(sampleRate);
        const [first] = render(processor, 0.1);
        const [second] = render(processor, 0.1);
        assert.ok(first.every((value) => value === 0));
        assert.equal(second.findIndex((value) => value > 0), delayedFrames - first.length);
    }
});

test("starts reducing gain before the loud audio reaches the output and caps peaks", () => {
    const processor = createProcessor(48000);
    for (let block = 0; block < 1000; block++) {
        render(processor, 0.05);
    }

    const [beforePeak] = render(processor, 1, -1);
    assert.ok(beforePeak[127] < 0.14);

    const [left, right] = render(processor, 1, -1);
    assert.ok(left[127] > 0.88);
    assert.ok(left.every((value) => value <= 0.891251));
    assert.ok(right.every((value) => value >= -0.891251));
});

test("applies a new peak ceiling during playback without clearing the delay buffer", () => {
    const processor = createProcessor(48000);
    for (let block = 0; block < 4; block++) {
        render(processor, 0.8, -0.8);
    }

    const [left, right] = render(processor, 0.8, -0.8, { ...defaultParameters, ceiling: [0.25] });
    assert.equal(left[0], 0.25);
    assert.equal(right[0], -0.25);
});

test("disconnect clears both delay lines and restores unity gain", () => {
    const processor = createProcessor(48000);
    render(processor, 0.8, -0.8);
    render(processor, 0.8, -0.8);
    assert.ok(processor.gain < 1);
    assert.equal(processor.process([[]], [[new Float32Array(128), new Float32Array(128)]], defaultParameters), true);
    assert.equal(processor.gain, 1);
    for (let block = 0; block < 2; block++) {
        const output = render(processor, 0);
        assert.ok(output.every(channel => channel.every(sample => sample === 0)));
    }
});
