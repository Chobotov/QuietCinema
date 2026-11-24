let activeCapture;
let settings;

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
    if (message.target !== "audio") {
        return;
    }

    if (message.type === "settings") {
        settings = message.settings;
        if (activeCapture) {
            applySettings(activeCapture.processor);
        }
        sendResponse({ ok: true });
        return;
    }

    let change;
    if (message.type === "start") {
        settings = message.settings;
        change = startCapture(message.tabId, message.streamId);
    } else {
        change = stopCapture(activeCapture?.tabId === message.tabId ? activeCapture : undefined);
    }
    change.then(
        () => sendResponse({ ok: true }),
        (error) => sendResponse({ ok: false, error: String(error) })
    );
    return true;
});

chrome.runtime.onConnect.addListener((port) => {
    if (port.name !== "levels") {
        return;
    }

    let timer;
    const samples = new Float32Array(2048);
    port.onMessage.addListener((tabId) => {
        clearInterval(timer);
        timer = setInterval(() => {
            if (activeCapture?.tabId === tabId) {
                port.postMessage({
                    before: readPeaks(activeCapture.inputMeter, samples),
                    after: readPeaks(activeCapture.outputMeter, samples)
                });
            }
        }, 40);
    });
    port.onDisconnect.addListener(() => clearInterval(timer));
});

function readPeaks(meter, samples) {
    meter.getFloatTimeDomainData(samples);
    let min = 0;
    let max = 0;
    for (const sample of samples) {
        min = Math.min(min, sample);
        max = Math.max(max, sample);
    }
    return [min, max];
}

function applySettings(processor) {
    for (const [name, value] of Object.entries(settings)) {
        processor.parameters.get(name).value = value;
    }
}

async function startCapture(tabId, streamId) {
    const capture = { tabId, context: new AudioContext({ latencyHint: "interactive" }) };
    const { context } = capture;
    try {
        await context.audioWorklet.addModule("balance-processor.js");
        const processor = capture.processor = new AudioWorkletNode(context, "quiet-cinema-balance", {
            channelCount: 2,
            channelCountMode: "explicit",
            outputChannelCount: [2],
            parameterData: settings
        });
        capture.inputMeter = context.createAnalyser();
        capture.outputMeter = context.createAnalyser();
        capture.stream = await navigator.mediaDevices.getUserMedia({
            audio: { mandatory: { chromeMediaSource: "tab", chromeMediaSourceId: streamId } },
            video: false
        });
        const track = capture.stream.getAudioTracks()[0];
        if (track?.readyState !== "live") {
            throw new Error("The tab did not provide a live audio track.");
        }

        track.addEventListener("ended", () => stopCapture(capture), { once: true });
        processor.addEventListener("processorerror", () => stopCapture(capture), { once: true });
        context.createMediaStreamSource(capture.stream)
            .connect(capture.inputMeter).connect(processor)
            .connect(capture.outputMeter).connect(context.destination);

        let startupTimer;
        try {
            await Promise.race([
                context.resume(),
                new Promise((_, reject) => {
                    startupTimer = setTimeout(() => reject(new Error("Audio playback did not start.")), 2000);
                })
            ]);
        } finally {
            clearTimeout(startupTimer);
        }

        if (track.readyState !== "live" || context.state !== "running") {
            throw new Error("Tab audio ended during startup.");
        }

        applySettings(processor);
        const previousCapture = activeCapture;
        activeCapture = capture;
        await stopCapture(previousCapture);
    } catch (error) {
        await stopCapture(capture);
        throw error;
    }
}

async function stopCapture(capture) {
    if (!capture || capture.closing) {
        return;
    }

    capture.closing = true;
    if (activeCapture === capture) {
        activeCapture = undefined;
    }
    capture.stream?.getTracks().forEach((track) => track.stop());
    if (capture.context.state !== "closed") {
        await capture.context.close();
    }
}
