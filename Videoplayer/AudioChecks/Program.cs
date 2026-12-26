using System;
using System.Buffers.Binary;
using Videoplayer.Services;

static byte[] Stereo(int frames, short sample)
{
    var pcm = new byte[frames * 4];
    for (int i = 0; i < pcm.Length; i += 2)
        BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i, 2), sample);
    return pcm;
}

static void CheckStep(int frames, short sample, double target)
{
    var processor = new SmartAudioProcessor();
    byte[] pcm = Stereo(frames, sample);
    processor.Process(pcm, pcm.Length);
    double expected = target + (1 - target) * Math.Exp(-1);
    if (Math.Abs(processor.CurrentGain - expected) > 0.003)
        throw new Exception($"After {frames} frames expected {expected:F5}, got {processor.CurrentGain:F5}.");
    for (int i = 0; i < pcm.Length; i += 4)
    {
        if (!pcm.AsSpan(i, 2).SequenceEqual(pcm.AsSpan(i + 2, 2)))
            throw new Exception($"Stereo mismatch at frame {i / 4}.");
    }
}

// 0.5 RMS requests 0.3 gain. 0.0625 RMS requests 2.4 gain.
CheckStep(882, 16384, 0.3);
CheckStep(26460, 2048, 2.4);

var bypass = new SmartAudioProcessor { IsEnabled = false };
var original = Stereo(100, -12345);
var copy = (byte[])original.Clone();
bypass.Process(copy, copy.Length);
if (!copy.AsSpan().SequenceEqual(original) || bypass.CurrentGain != 1f)
    throw new Exception("Bypass changed the signal.");

var partial = new SmartAudioProcessor();
partial.Process(copy, 2);
if (!copy.AsSpan().SequenceEqual(original) || partial.CurrentGain != 1f)
    throw new Exception("A partial frame must not change the signal or gain.");
Console.WriteLine("Stereo, timing, bypass and partial-frame checks passed.");
