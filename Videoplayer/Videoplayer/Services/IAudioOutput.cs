using System;

namespace Videoplayer.Services;

public interface IAudioOutput : IDisposable
{
    void Initialize(int sampleRate, int bitsPerSample, int channels);
    void Start();
    void Pause();
    void Stop();
    void Reset();
    void Write(byte[] buffer, int offset, int count);
}

public static class AudioOutputFactory
{
    public static Func<IAudioOutput?>? Create { get; set; }
}
