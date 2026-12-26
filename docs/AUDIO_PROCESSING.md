# Audio processing

Both processors use block RMS over interleaved or paired stereo samples. For N stereo frames, RMS is the square root of the sum of squared left and right amplitudes divided by 2N. A quiet block below or at 0.003 targets unity gain. This avoids targeting a large boost during silence. Existing gain still takes time to settle.

Above the threshold the desired gain is the target RMS divided by the measured RMS, bounded by the minimum and maximum gain. At a target of 0.15, an input RMS of 0.05 requests 3×. An RMS of 0.60 requests 0.25×. The output can differ during transitions and at the peak ceiling.

| Setting | Desktop processor defaults | Extension Free | Extension Pro defaults |
| --- | --- | --- | --- |
| RMS target | 0.15 before UI changes | 0.10 | 0.15 |
| Gain floor | 0.25× | 0.25× | 0.25× |
| Gain cap | 3× | 1–3×, initially 3× | 3×, adjustable to 6× |
| Attack / release | 20 / 600 ms | 20 / 600 ms | 20 / 600 ms |
| Absolute sample ceiling | 0.89125 | 0.89125 | 0.89125 |

## Timing

The intended one-pole update per stereo frame uses `a = 1 - exp(-1 / (sampleRate * seconds))` and `gain += a * (desired - gain)`. Reducing gain uses attack. Increasing gain uses release. The coefficient is a time constant, so a single interval closes about 63% of a step.

- The [worklet](../Videoplayer/DevBrowserExtension/balance-processor.js) reads one parameter set per render block, updates a common stereo gain and applies it to audio delayed by about 5 ms. The delay is 221 frames at 44.1 kHz or 240 at 48 kHz. A hard sample clamp can introduce distortion. The delay excludes browser and device latency.
- The [desktop processor](../Videoplayer/Videoplayer/Services/SmartAudioProcessor.cs) receives 16-bit stereo at 44.1 kHz. A frame spans four bytes. Verify matching gain on identical channels and the time constant after 882 frames of attack or 26,460 frames of release. The desktop path has no equivalent worklet delay line.
- The WASAPI provider separately inserts 300 ms of silence on initial creation and reset. The callback does not schedule audio from its presentation timestamp. Measure lip sync at startup, after seeking and after pause/resume before changing this value.

RMS balancing cannot guarantee a loudness standard, dialogue isolation or a true-peak ceiling. Compare equal-length clips at a fixed listening level and record device, sample rate, clipping and sync observations.
