using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using NAudio.Wave;
using Videoplayer.Services;

namespace Videoplayer.Views;

public partial class MainView : UserControl
{
    private readonly LibVLC? _libVLC;
    private readonly MediaPlayer? _mediaPlayer;
    private readonly SmartAudioProcessor _audioProcessor = new();

    private MediaPlayer.LibVLCAudioSetupCb? _audioSetupCallback;
    
    private IWavePlayer? _waveOut;
    private BufferedWaveProvider? _waveProvider;

    private bool _isFullscreen = false;
    private DispatcherTimer _mouseIdleTimer;
    private bool _isUiVisible = true;

    public MainView()
    {
        InitializeComponent();
        
        Core.Initialize();
        
        // НАЙДИ ГДЕ СОЗДАЕТСЯ LibVLC И ЗАМЕНИ НА ЭТО:
        string[] vlcArgs = new string[]
        {
            "--demux=avformat",          // Принудительно используем продвинутый демуксер FFmpeg вместо стандартного vlc-avi
            "--avi-index=1",             // Заставляем VLC принудительно восстанавливать/сканировать индекс AVI
            "--codec=avcodec",           // Форсируем использование стабильных кодеков FFmpeg
            "--audio-desync=0",          // Жесткая синхронизация аудио и видео
            // Опционально, если VLC ругается на вывод:
            // "--aout=amem"             // Явно говорим использовать вывод в память (коллбеки)
        };

        _libVLC = new LibVLC(vlcArgs);
        _mediaPlayer = new MediaPlayer(_libVLC);
        QuietPlayer.MediaPlayer = _mediaPlayer;
        SetupSmartAudio();
        
        this.PointerMoved += OnPointerMoved;

        // Обновление UI по таймеру (раз в полсекунды)
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (s, e) =>
        {
            UpdateUI();
            UpdateWaveform();
        };
        timer.Start();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isFullscreen) return; // В обычном режиме не скрываем

        ShowControls();
    
        // Перезапускаем таймер заново при каждом движении
        _mouseIdleTimer.Stop();
        _mouseIdleTimer.Start();
    }

    private void ShowControls()
    {
        if (_isUiVisible) return;
    
        // Показываем кнопку (или всю панель управления)
        Settings.IsVisible = true;
        // Если хочешь плавности, можно анимировать Opacity:
        // FullscreenButton.Opacity = 1; 
    
        _isUiVisible = true;
        // Возвращаем курсор, если он был скрыт
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    private void HideControls()
    {
        if (!_isFullscreen || !_isUiVisible) return;

        Settings.IsVisible = false;
        _isUiVisible = false;
    
        // В полноэкранном режиме круто еще и курсор прятать
        Cursor = new Cursor(StandardCursorType.None);
        _mouseIdleTimer.Stop();
    }
    
    private void StartAudioEngine()
    {
        // Если старый WaveOut еще жив - прибиваем его
        _waveOut?.Dispose();

        // Создаем заново с чистым листом
        _waveOut = new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, 50);
        _waveOut.Init(_waveProvider);
    
        // Добавляем ту самую "тишину" для синхронизации ПЕРЕД запуском
        int silenceBytes = (44100 * 4 * 300) / 1000;
        _waveProvider.ClearBuffer(); // На всякий случай
        _waveProvider.AddSamples(new byte[silenceBytes], 0, silenceBytes);
    
        _waveOut.Play();
    }
    
    private void UpdateUI()
    {
        if (_mediaPlayer == null || !_mediaPlayer.IsPlaying) 
            return;

        // Длительность и текущее время
        long length = _mediaPlayer.Length;
        long time = _mediaPlayer.Time;

        if (length > 0)
        {
            ProgressSlider.Maximum = length;
            ProgressSlider.Value = time;
            
            CurrentTimeLabel.Text = TimeSpan.FromMilliseconds(time).ToString(@"hh\:mm\:ss");
            TotalTimeLabel.Text = TimeSpan.FromMilliseconds(length).ToString(@"hh\:mm\:ss");
        }
        
        if (_audioProcessor != null)
        {
            // Обновляем полоски на экране
            InputLevelBar.Value = _audioProcessor.CurrentInputLevel;
            GainBar.Value = _audioProcessor.CurrentGain;

            // Можно менять цвет GainBar, если идет сильное сжатие
            if (_audioProcessor.CurrentGain < 1.0f) 
                GainBar.Foreground = Avalonia.Media.Brushes.Orange; // Сжимаем громкий звук
            else 
                GainBar.Foreground = Avalonia.Media.Brushes.Cyan;   // Усиливаем тихий звук
        }
    }

    private void ToggleFullscreen()
    {
        var window = (Window)this.VisualRoot; // Получаем доступ к основному окну
        if (window == null) 
            return;
    
        if (!_isFullscreen)
        {
            // 1. Уходим в Fullscreen
            window.WindowState = WindowState.FullScreen;
        
            // 2. Скрываем панели управления (добавь Name своим контейнерам в XAML)
            Settings.IsVisible = false; // Скрываем график
        
            _isFullscreen = true;
            
            _mouseIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _mouseIdleTimer.Tick += (s, e) => HideControls();
        }
        else
        {
            // 3. Возвращаемся назад
            window.WindowState = WindowState.Normal;
        
            // 4. Показываем всё обратно
            Settings.IsVisible = true;
        
            _isFullscreen = false;
        }
    }
    
    private void UpdateWaveform()
    {
        if (_mediaPlayer == null || !_mediaPlayer.IsPlaying) return;
        if (_audioProcessor == null || _audioProcessor.InputHistory.Count < 2) return;

        var inputPoints = new Points();
        var outputPoints = new Points();
    
        float width = (float)WaveformCanvas.Bounds.Width;
        float height = (float)WaveformCanvas.Bounds.Height;
        float step = width / 100; // Расстояние между точками

        // Обновляем линию TargetLevel на графике
        float targetY = height - (_audioProcessor.TargetLevel * height * 2); // Масштабируем
        TargetLine.StartPoint = new Point(0, targetY);
        TargetLine.EndPoint = new Point(width, targetY);

        float[] inputs;
        float[] outputs;

        lock (_audioProcessor.InputHistory)
        {
            inputs = _audioProcessor.InputHistory.ToArray();
            outputs = _audioProcessor.OutputHistory.ToArray();
        }
        
        int i = 0;
        foreach (var val in inputs)
        {
            // Инвертируем Y, так как в графике 0 - это верх
            inputPoints.Add(new Point(i * step, height - (val * height * 2)));
            i++;
        }
    
        i = 0;
        foreach (var val in outputs)
        {
            outputPoints.Add(new Point(i * step, height - (val * height * 2)));
            i++;
        }

        InputPath.Points = inputPoints;
        OutputPath.Points = outputPoints;
    }
    
    private void SetupSmartAudio()
    {
        // 1. Настраиваем формат: 44100 Гц, 16 бит, Стерео
        var waveFormat = new WaveFormat(44100, 16, 2);
        _waveProvider = new BufferedWaveProvider(waveFormat)
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromSeconds(2)
        };
    
        // Чтобы создать искусственную задержку, мы сначала "набьем" буфер тишиной
        // 44100 Гц * 2 канала * 2 байта * 0.3 сек = ~52920 байт тишины
        int delayMs = 300; 
        int silenceBytes = (44100 * 2 * 2 * delayMs) / 1000;
        byte[] silence = new byte[silenceBytes];
        _waveProvider.AddSamples(silence, 0, silence.Length);
        
        // 2. Инициализируем выход на динамики
        StartAudioEngine();

        // 3. Привязываем VLC
        _mediaPlayer.SetAudioFormat("S16N", 44100, 2); // Просим VLC отдавать 16-бит
        _mediaPlayer.SetAudioCallbacks(OnAudioPlay, null, null, null, null);
    }
    
    private void SmartAudioToggle_Changed(object? sender, RoutedEventArgs e)
    {
        if (_audioProcessor != null && SmartAudioToggle != null)
        {
            _audioProcessor.IsEnabled = SmartAudioToggle.IsChecked ?? false;

            // Визуально меняем цвет текста или доступность слайдеров
            ThresholdSlider.IsEnabled = _audioProcessor.IsEnabled;
        }
    }
    
    private void ResetAudioBuffer()
    {
        _audioProcessor?.ClearHistory();

        if (_waveProvider == null || _waveOut == null) return;

        // 1. Временно останавливаем вывод, чтобы не было щелчков
        _waveOut.Stop(); 
    
        // 2. Очищаем старые данные
        _waveProvider.ClearBuffer();

        // 3. Снова добавляем "ленту" синхронизации (300 мс тишины)
        // 44100 * 2 (stereo) * 2 (16bit) * 0.3 сек = 52920 байт
        int silenceBytes = (44100 * 4 * 300) / 1000; 
        _waveProvider.AddSamples(new byte[silenceBytes], 0, silenceBytes);

        // 4. Запускаем заново
        _waveOut.Play();
    }
    
    private void OnAudioPlay(IntPtr data, IntPtr samples, uint count, long pts)
    {
        int length = (int)count * 4; // 2 канала * 2 байта
        byte[] buffer = new byte[length];
    
        Marshal.Copy(samples, buffer, 0, length);

        // ОБРАБОТКА ТВОИМ КЛАССОМ
        _audioProcessor.Process(buffer, length);

        // Отправляем обработанный звук в NAudio
        _waveProvider?.AddSamples(buffer, 0, length);
    }
    
    private void ThresholdSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        float val = (float)e.NewValue;
    
        if (_audioProcessor != null)
        {
            _audioProcessor.TargetLevel = val;
        }

        // Обновляем текст (проверка на null нужна, т.к. UI может еще не загрузиться)
        if (ThresholdValueText != null)
        {
            ThresholdValueText.Text = val.ToString("F2"); // Формат 0.00
        }
    }
    
    // --- ГРОМКОСТЬ ---
    private void VolumeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_mediaPlayer != null)
        {
            _mediaPlayer.Volume = (int)e.NewValue;
        }
    }

    // --- ПЕРЕМОТКА СЛАЙДЕРОМ ---
    
    private void ProgressSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        // Если разница между текущим временем видео и новым значением слайдера 
        // большая (например, > 1 сек), значит это ручная перемотка
        if (_mediaPlayer != null && Math.Abs(_mediaPlayer.Time - e.NewValue) > 1000)
        {
            _mediaPlayer.Time = (long)e.NewValue;
            ResetAudioBuffer();
        }
    }
    
    // 1. ВЫБОР ФАЙЛА
    private async void OpenFile_Click(object? sender, RoutedEventArgs e)
    {
        // 1. Получаем доступ к хранилищу текущего окна
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        // 2. Настраиваем фильтр (теперь это объекты)
        var videoFilter = new FilePickerFileType("Video Files")
        {
            Patterns = new[] { "*.mp4", "*.mkv", "*.avi", "*.mov" },
            AppleUniformTypeIdentifiers = new[] { "public.movie" },
            MimeTypes = new[] { "video/*" }
        };

        // 3. Открываем диалог
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Выберите видеофайл",
            FileTypeFilter = new[] { videoFilter },
            AllowMultiple = false
        });

        // 4. Запускаем файл, если он выбран
        if (files.Count > 0)
        {
            var fileUri = files[0].Path;
            // Важно: LibVLC нужен локальный путь или Uri
            var media = new Media(_libVLC!, fileUri);

            // ПЕРЕДАЕМ НАСТРОЙКИ УМНОГО ЗВУКА ПРЯМО В ФАЙЛ
            // Эти опции заставят VLC включить компрессор именно для этого видео
            // ВАЖНО: попробуй без двоеточия, если двоеточие не сработало
            media.AddOption("audio-filter=compressor");
            media.AddOption($"compressor-threshold={ThresholdSlider.Value}"); // Максимально низкий порог
            media.AddOption("compressor-ratio=20.0");
            media.AddOption("no-video-title-show");
            media.AddOption("input-repeat=0");
            
            _mediaPlayer.EnableMouseInput = false;
            _mediaPlayer.EnableKeyInput = false;

            _mediaPlayer?.Play(media);
            StatusLabel.Text = $"Играет: {files[0].Name}";
            BtnPlayPause.Content = "Pause";
            _mediaPlayer.Volume = (int)VolumeSlider.Value;
        }
    }

    // 2. СТАРТ / ПАУЗА
    private void PlayPause_Click(object? sender, RoutedEventArgs e)
    {
        if (_mediaPlayer == null) 
            return;

        if (_mediaPlayer.IsPlaying)
        {
            _mediaPlayer.Pause();
            _waveOut?.Pause(); // Паузим звук мгновенно
            BtnPlayPause.Content = "Play";
        }
        else
        {
            _mediaPlayer.Play();
            _waveOut?.Play(); // Запускаем звук вместе с видео
            BtnPlayPause.Content = "Pause";
        }
    }

    // 3. СТОП
    private void Stop_Click(object? sender, RoutedEventArgs e)
    {
        _mediaPlayer?.Stop();

        if (_waveOut != null)
        {
            _waveOut.Stop();
            // Важно: вызов Dispose освобождает аудио-устройство полностью
            _waveOut.Dispose(); 
            _waveOut = null; 
        }

        // 2. Очищаем буфер данных
        if (_waveProvider != null)
        {
            _waveProvider.ClearBuffer();
        }

        // 3. Сбрасываем графики (безопасно)
        _audioProcessor?.ClearHistory();
        InputPath.Points = new Points();
        OutputPath.Points = new Points();

        BtnPlayPause.Content = "Play";
        StatusLabel.Text = "Остановлено";
    }

    // 4. ПЕРЕМОТКА НАЗАД (-10 сек)
    private void Rewind_Click(object? sender, RoutedEventArgs e)
    {
        if (_mediaPlayer == null) 
            return;

        // Время в VLC задается в миллисекундах (long)
        _mediaPlayer.Time -= 10000; 
        ResetAudioBuffer();
    }

    // 5. ПЕРЕМОТКА ВПЕРЕД (+10 сек)
    private void FastForward_Click(object? sender, RoutedEventArgs e)
    {
        if (_mediaPlayer == null) 
            return;

        _mediaPlayer.Time += 10000;
        ResetAudioBuffer();
    }

    private void FullscreenButton_Click(object? sender, RoutedEventArgs e)
    {
        ToggleFullscreen();
    }
}