using System;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Videoplayer.Services;

namespace Videoplayer.Desktop.Audio;

public sealed class WasapiAudioOutput : IAudioOutput
{
    private BufferedWaveProvider? _provider;
    private IWavePlayer? _player;
    private bool _disposed;

    public void Initialize(int sampleRate, int bitsPerSample, int channels)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _provider = new BufferedWaveProvider(new WaveFormat(sampleRate, bitsPerSample, channels))
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromSeconds(2)
        };
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureInitialized();
        _player ??= CreatePlayer();
        _player.Play();
    }

    public void Pause() => _player?.Pause();

    public void Stop()
    {
        _player?.Stop();
        _provider?.ClearBuffer();
    }

    public void Reset()
    {
        EnsureInitialized();
        _player?.Stop();
        _provider!.ClearBuffer();
        AddSynchronizationSilence();
        Start();
    }

    public void Write(byte[] buffer, int offset, int count)
    {
        if (!_disposed && _provider is not null)
            _provider.AddSamples(buffer, offset, count);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _player?.Stop();
        _player?.Dispose();
        _player = null;
        _provider = null;
    }

    private IWavePlayer CreatePlayer()
    {
        var player = new WasapiOut(AudioClientShareMode.Shared, 50);
        player.Init(_provider!);
        AddSynchronizationSilence();
        return player;
    }

    private void AddSynchronizationSilence()
    {
        const int delayMilliseconds = 300;
        int bytes = (_provider!.WaveFormat.AverageBytesPerSecond * delayMilliseconds) / 1000;
        _provider.AddSamples(new byte[bytes], 0, bytes);
    }

    private void EnsureInitialized()
    {
        if (_provider is null)
            throw new InvalidOperationException("Initialize the audio output before using it.");
    }
}
