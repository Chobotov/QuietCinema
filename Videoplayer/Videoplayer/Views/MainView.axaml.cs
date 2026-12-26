using System;
using System.Buffers;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using Videoplayer.Services;

namespace Videoplayer.Views;

public partial class MainView : UserControl
{
    private readonly LibVLC _libVLC;
    private readonly MediaPlayer _mediaPlayer;
    private readonly SmartAudioProcessor _audioProcessor = new();
    private readonly IAudioOutput? _audioOutput;
    private readonly ICursorPositionProvider? _cursorPositionProvider;
    private readonly DispatcherTimer _uiTimer;
    private DispatcherTimer? _mouseIdleTimer;
    private DispatcherTimer? _cursorPollingTimer;
    private Window? _fullscreenWindow;
    private CursorPosition? _lastCursorPosition;
    private Media? _currentMedia;
    private bool _isFullscreen;
    private bool _isUiVisible = true;
    private bool _disposed;

    public MainView()
    {
        InitializeComponent();
        Core.Initialize();

        _libVLC = new LibVLC(new[]
        {
            "--demux=avformat",
            "--avi-index=1",
            "--codec=avcodec",
            "--audio-desync=0"
        });
        _mediaPlayer = new MediaPlayer(_libVLC);
        QuietPlayer.MediaPlayer = _mediaPlayer;

        _audioOutput = AudioOutputFactory.Create?.Invoke();
        _cursorPositionProvider = CursorPositionProviderFactory.Create?.Invoke();
        SetupSmartAudio();

        AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        DetachedFromVisualTree += (_, _) => DisposeResources();

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _uiTimer.Tick += (_, _) =>
        {
            UpdateUI();
            UpdateWaveform();
        };
        _uiTimer.Start();
    }

    private void SetupSmartAudio()
    {
        if (_audioOutput is null)
        {
            SmartAudioToggle.IsChecked = false;
            SmartAudioToggle.IsEnabled = false;
            ThresholdSlider.IsEnabled = false;
            return;
        }

        _audioOutput.Initialize(SmartAudioProcessor.SampleRate, 16, SmartAudioProcessor.Channels);
        _audioOutput.Start();
        _mediaPlayer.SetAudioFormat("S16N", SmartAudioProcessor.SampleRate, SmartAudioProcessor.Channels);
        _mediaPlayer.SetAudioCallbacks(OnAudioPlay, null, null, null, null);
    }

    private void OnAudioPlay(IntPtr data, IntPtr samples, uint count, long pts)
    {
        if (_disposed || _audioOutput is null)
            return;

        int length = checked((int)count * SmartAudioProcessor.FrameBytes);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            Marshal.Copy(samples, buffer, 0, length);
            _audioProcessor.Process(buffer, length);
            _audioOutput.Write(buffer, 0, length);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private void UpdateUI()
    {
        if (!_mediaPlayer.IsPlaying)
            return;

        long length = _mediaPlayer.Length;
        long time = _mediaPlayer.Time;
        if (length > 0)
        {
            ProgressSlider.Maximum = length;
            ProgressSlider.Value = time;
            CurrentTimeLabel.Text = TimeSpan.FromMilliseconds(time).ToString(@"hh\:mm\:ss");
            TotalTimeLabel.Text = TimeSpan.FromMilliseconds(length).ToString(@"hh\:mm\:ss");
        }

        InputLevelBar.Value = _audioProcessor.CurrentInputLevel;
        GainBar.Value = _audioProcessor.CurrentGain;
        GainBar.Foreground = _audioProcessor.CurrentGain < 1.0f
            ? Avalonia.Media.Brushes.Orange
            : Avalonia.Media.Brushes.Cyan;
    }

    private void UpdateWaveform()
    {
        if (!_mediaPlayer.IsPlaying)
            return;

        var (inputs, outputs) = _audioProcessor.GetHistorySnapshot();
        if (inputs.Length < 2)
            return;

        float width = (float)WaveformCanvas.Bounds.Width;
        float height = (float)WaveformCanvas.Bounds.Height;
        float step = width / 100;
        float targetY = height - (_audioProcessor.TargetLevel * height * 2);
        TargetLine.StartPoint = new Point(0, targetY);
        TargetLine.EndPoint = new Point(width, targetY);

        var inputPoints = new Points();
        var outputPoints = new Points();
        for (int index = 0; index < inputs.Length; index++)
            inputPoints.Add(new Point(index * step, height - (inputs[index] * height * 2)));
        for (int index = 0; index < outputs.Length; index++)
            outputPoints.Add(new Point(index * step, height - (outputs[index] * height * 2)));

        InputPath.Points = inputPoints;
        OutputPath.Points = outputPoints;
    }

    private void SmartAudioToggle_Changed(object? sender, RoutedEventArgs e)
    {
        _audioProcessor.IsEnabled = SmartAudioToggle.IsChecked ?? false;
        ThresholdSlider.IsEnabled = _audioProcessor.IsEnabled;
    }

    private void ThresholdSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        float value = (float)e.NewValue;
        _audioProcessor.TargetLevel = value;
        ThresholdValueText.Text = value.ToString("F2");
    }

    private void VolumeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        _mediaPlayer.Volume = (int)e.NewValue;
    }

    private void ProgressSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (Math.Abs(_mediaPlayer.Time - e.NewValue) <= 1000)
            return;

        _mediaPlayer.Time = (long)e.NewValue;
        ResetAudioBuffer();
    }

    private void ResetAudioBuffer()
    {
        _audioProcessor.ClearHistory();
        _audioOutput?.Reset();
    }

    private async void OpenFile_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null || _disposed)
            return;

        var videoFilter = new FilePickerFileType("Video Files")
        {
            Patterns = new[] { "*.mp4", "*.mkv", "*.avi", "*.mov" },
            AppleUniformTypeIdentifiers = new[] { "public.movie" },
            MimeTypes = new[] { "video/*" }
        };
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open video",
            FileTypeFilter = new[] { videoFilter },
            AllowMultiple = false
        });
        if (files.Count == 0)
            return;

        Media? media = null;
        try
        {
            media = new Media(_libVLC, files[0].Path);
            media.AddOption("no-video-title-show");
            media.AddOption("input-repeat=0");

            _mediaPlayer.Stop();
            _currentMedia?.Dispose();
            _currentMedia = media;
            media = null;

            _audioOutput?.Reset();
            _mediaPlayer.EnableMouseInput = false;
            _mediaPlayer.EnableKeyInput = false;
            _mediaPlayer.Play(_currentMedia);
            _mediaPlayer.Volume = (int)VolumeSlider.Value;
            StatusLabel.Text = $"Playing: {files[0].Name}";
            BtnPlayPause.Content = "Pause";
        }
        catch (Exception exception)
        {
            media?.Dispose();
            StatusLabel.Text = $"Unable to open video: {exception.Message}";
        }
    }

    private void PlayPause_Click(object? sender, RoutedEventArgs e)
    {
        if (_mediaPlayer.IsPlaying)
        {
            _mediaPlayer.Pause();
            _audioOutput?.Pause();
            BtnPlayPause.Content = "Play";
            return;
        }

        _audioOutput?.Start();
        _mediaPlayer.Play();
        BtnPlayPause.Content = "Pause";
    }

    private void Stop_Click(object? sender, RoutedEventArgs e)
    {
        _mediaPlayer.Stop();
        _audioOutput?.Stop();
        _audioProcessor.ClearHistory();
        InputPath.Points = new Points();
        OutputPath.Points = new Points();
        BtnPlayPause.Content = "Play";
        StatusLabel.Text = "Stopped";
    }

    private void Rewind_Click(object? sender, RoutedEventArgs e)
    {
        _mediaPlayer.Time = Math.Max(0, _mediaPlayer.Time - 10000);
        ResetAudioBuffer();
    }

    private void FastForward_Click(object? sender, RoutedEventArgs e)
    {
        _mediaPlayer.Time += 10000;
        ResetAudioBuffer();
    }

    private void FullscreenButton_Click(object? sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (VisualRoot is not Window window)
            return;

        if (_isFullscreen)
        {
            DetachFullscreenHandlers();
            StopCursorPolling();
            window.WindowState = WindowState.Normal;
            Settings.IsVisible = true;
            Cursor = new Cursor(StandardCursorType.Arrow);
            _mouseIdleTimer?.Stop();
            _isFullscreen = false;
            _isUiVisible = true;
            return;
        }

        AttachFullscreenHandlers(window);
        window.WindowState = WindowState.FullScreen;
        Settings.IsVisible = false;
        _isFullscreen = true;
        _isUiVisible = false;
        if (_mouseIdleTimer is null)
        {
            _mouseIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _mouseIdleTimer.Tick += (_, _) => HideControls();
        }
        StartCursorPolling();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isFullscreen)
            return;

        RegisterMouseActivity();
    }

    private void RegisterMouseActivity()
    {
        ShowControls();
        _mouseIdleTimer?.Stop();
        _mouseIdleTimer?.Start();
    }

    private void StartCursorPolling()
    {
        if (_cursorPositionProvider is null)
            return;

        if (_cursorPollingTimer is null)
        {
            _cursorPollingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _cursorPollingTimer.Tick += (_, _) => DetectCursorMovement();
        }
        if (_cursorPositionProvider.TryGetPosition(out var position))
            _lastCursorPosition = position;
        _cursorPollingTimer.Start();
    }

    private void StopCursorPolling()
    {
        _cursorPollingTimer?.Stop();
        _lastCursorPosition = null;
    }

    private void DetectCursorMovement()
    {
        if (!_isFullscreen || _cursorPositionProvider is null ||
            !_cursorPositionProvider.TryGetPosition(out var position))
            return;

        if (_lastCursorPosition == position)
            return;

        _lastCursorPosition = position;
        RegisterMouseActivity();
    }

    private void OnFullscreenKeyDown(object? sender, KeyEventArgs e)
    {
        if (_isFullscreen && e.Key == Key.Escape)
        {
            e.Handled = true;
            ToggleFullscreen();
        }
    }

    private void AttachFullscreenHandlers(Window window)
    {
        if (ReferenceEquals(_fullscreenWindow, window))
            return;

        DetachFullscreenHandlers();
        _fullscreenWindow = window;
        _fullscreenWindow.AddHandler(PointerMovedEvent, OnPointerMoved, RoutingStrategies.Tunnel);
        _fullscreenWindow.AddHandler(KeyDownEvent, OnFullscreenKeyDown, RoutingStrategies.Tunnel);
    }

    private void DetachFullscreenHandlers()
    {
        if (_fullscreenWindow is null)
            return;

        _fullscreenWindow.RemoveHandler(PointerMovedEvent, OnPointerMoved);
        _fullscreenWindow.RemoveHandler(KeyDownEvent, OnFullscreenKeyDown);
        _fullscreenWindow = null;
    }

    private void ShowControls()
    {
        if (_isUiVisible)
            return;

        Settings.IsVisible = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
        _isUiVisible = true;
    }

    private void HideControls()
    {
        if (!_isFullscreen || !_isUiVisible)
        {
            _mouseIdleTimer?.Stop();
            return;
        }

        Settings.IsVisible = false;
        _isUiVisible = false;
        _mouseIdleTimer?.Stop();
    }

    private void DisposeResources()
    {
        if (_disposed)
            return;

        _disposed = true;
        _uiTimer.Stop();
        _mouseIdleTimer?.Stop();
        StopCursorPolling();
        DetachFullscreenHandlers();
        _mediaPlayer.Stop();
        _audioOutput?.Dispose();
        _currentMedia?.Dispose();
        _mediaPlayer.Dispose();
        _libVLC.Dispose();
    }
}
