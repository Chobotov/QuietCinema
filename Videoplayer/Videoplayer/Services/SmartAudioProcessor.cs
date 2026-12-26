using System;
using System.Collections.Generic;

namespace Videoplayer.Services;

public sealed class SmartAudioProcessor
{
    public const int SampleRate = 44100;
    public const int Channels = 2;
    public const int FrameBytes = Channels * sizeof(short);
    private const int HistoryCapacity = 100;
    private readonly Queue<float> _inputHistory = new();
    private readonly Queue<float> _outputHistory = new();
    private readonly object _historyLock = new();
    private float _currentGain = 1.0f;

    public float TargetLevel { get; set; } = 0.15f;
    public float NoiseGateLevel { get; set; } = 0.003f;
    public float MinGain { get; set; } = 0.25f;
    public float MaxGain { get; set; } = 3.0f;
    public float AttackMilliseconds { get; set; } = 20.0f;
    public float ReleaseMilliseconds { get; set; } = 600.0f;
    public float LimiterLevel { get; set; } = 0.89125f;
    public bool IsEnabled { get; set; } = true;

    public float CurrentInputLevel { get; private set; }
    public float CurrentOutputLevel { get; private set; }
    public float CurrentGain { get; private set; } = 1.0f;

    public void Process(byte[] buffer, int length)
    {
        if (length < FrameBytes || length > buffer.Length || length % FrameBytes != 0)
            return;

        int sampleCount = length / 2;
        double inputSumSquares = 0;
        for (int index = 0; index < length; index += 2)
        {
            float sample = ReadSample(buffer, index) / 32768f;
            inputSumSquares += sample * sample;
        }

        float inputRms = (float)Math.Sqrt(inputSumSquares / sampleCount);
        CurrentInputLevel = inputRms;

        if (!IsEnabled)
        {
            _currentGain = 1.0f;
            CurrentGain = 1.0f;
            CurrentOutputLevel = inputRms;
            RecordLevels(inputRms, inputRms);
            return;
        }

        float minimumGain = Math.Max(0.01f, MinGain);
        float maximumGain = Math.Max(minimumGain, MaxGain);
        float noiseGateLevel = Math.Max(0.0f, NoiseGateLevel);
        float targetGain = inputRms <= noiseGateLevel
            ? 1.0f
            : Math.Clamp(TargetLevel / inputRms, minimumGain, maximumGain);
        float attack = GetSmoothingFactor(AttackMilliseconds);
        float release = GetSmoothingFactor(ReleaseMilliseconds);
        float limiter = Math.Clamp(LimiterLevel, 0.1f, 0.99f);
        float smoothing = targetGain < _currentGain ? attack : release;
        double outputSumSquares = 0;

        for (int frame = 0; frame < length; frame += FrameBytes)
        {
            // The smoothing coefficient is defined per frame, shared by both channels.
            _currentGain += (targetGain - _currentGain) * smoothing;
            for (int index = frame; index < frame + FrameBytes; index += sizeof(short))
            {
                float processed = (ReadSample(buffer, index) / 32768f) * _currentGain;
                processed = Math.Clamp(processed, -limiter, limiter);
                WriteSample(buffer, index, processed);
                outputSumSquares += processed * processed;
            }
        }

        float outputRms = (float)Math.Sqrt(outputSumSquares / sampleCount);
        CurrentGain = _currentGain;
        CurrentOutputLevel = outputRms;
        RecordLevels(inputRms, outputRms);
    }

    public void ClearHistory()
    {
        lock (_historyLock)
        {
            _inputHistory.Clear();
            _outputHistory.Clear();
        }
    }

    public (float[] Input, float[] Output) GetHistorySnapshot()
    {
        lock (_historyLock)
        {
            return (_inputHistory.ToArray(), _outputHistory.ToArray());
        }
    }

    private void RecordLevels(float inputLevel, float outputLevel)
    {
        lock (_historyLock)
        {
            _inputHistory.Enqueue(inputLevel);
            _outputHistory.Enqueue(outputLevel);
            if (_inputHistory.Count > HistoryCapacity)
                _inputHistory.Dequeue();
            if (_outputHistory.Count > HistoryCapacity)
                _outputHistory.Dequeue();
        }
    }

    private static float GetSmoothingFactor(float milliseconds)
    {
        float seconds = Math.Max(milliseconds, 1.0f) / 1000.0f;
        return 1.0f - MathF.Exp(-1.0f / (SampleRate * seconds));
    }

    private static short ReadSample(byte[] buffer, int index) =>
        (short)(buffer[index] | (buffer[index + 1] << 8));

    private static void WriteSample(byte[] buffer, int index, float value)
    {
        short sample = (short)(value * 32767.0f);
        buffer[index] = (byte)sample;
        buffer[index + 1] = (byte)(sample >> 8);
    }
}
