using System;
using System.Collections.Generic;

namespace Videoplayer.Services;

public class SmartAudioProcessor
{
    // Твои настройки из слайдеров
    public float TargetLevel { get; set; } = 0.15f; // Желаемая громкость (средняя)
    public float MaxGain { get; set; } = 3.0f;     // Лимит усиления для совсем тихих мест
    
    private float _currentGain = 1.0f;
    private const float SmoothSpeed = 0.02f; // Насколько быстро меняется громкость

    // Очередь для хранения истории громкости (например, последние 100 замеров)
    public Queue<float> InputHistory { get; } = new Queue<float>();
    public Queue<float> OutputHistory { get; } = new Queue<float>();
    private const int MaxHistory = 100;
    
    public bool IsEnabled { get; set; } = true;
    
    public void Process(byte[] buffer, int length)
    {
        float sumSquare = 0;
        int sampleCount = length / 2; // 16-битные сэмплы

        // 1. Считаем среднеквадратичную энергию (RMS) всего буфера
        for (int i = 0; i < length; i += 2)
        {
            short sample = BitConverter.ToInt16(buffer, i);
            float fSample = sample / 32768f;
            sumSquare += fSample * fSample;
        }

        // Текущая средняя громкость буфера
        float currentRms = (float)Math.Sqrt(sumSquare / sampleCount);
        
        // Предотвращаем деление на ноль в тишине
        if (currentRms < 0.001f) 
            currentRms = 0.001f;

        float targetGain = 1.0f;

        // Добавляем данные в историю для отрисовки
        InputHistory.Enqueue(currentRms);
        OutputHistory.Enqueue(currentRms * _currentGain);

        // Ограничиваем размер очереди
        if (InputHistory.Count > MaxHistory) InputHistory.Dequeue();
        if (OutputHistory.Count > MaxHistory) OutputHistory.Dequeue();
        
        if (!IsEnabled)
        {
            for (int i = 0; i < length; i += 2)
            {
                _currentGain += (targetGain - _currentGain) * 0.05f; // Плавный переход
                short sample = BitConverter.ToInt16(buffer, i);
                short outSample = (short)((sample / 32768f) * _currentGain * 32767);
                byte[] bytes = BitConverter.GetBytes(outSample);
                buffer[i] = bytes[0];
                buffer[i + 1] = bytes[1];
            }
            CurrentInputLevel = currentRms;
            CurrentGain = _currentGain;
            return;
        }
        
        // 2. Вычисляем целевой коэффициент
        // Если RMS ниже Target -> коэффициент > 1 (усиление)
        // Если RMS выше Target -> коэффициент < 1 (понижение)
        targetGain = TargetLevel / currentRms;

        // Ограничиваем усиление, чтобы не "вытаскивать" шум в полной тишине
        if (targetGain > MaxGain) targetGain = MaxGain;

        // 3. Плавная интерполяция (Lerp)
        // Чтобы громкость "плыла", а не прыгала рывками
        for (int i = 0; i < length; i += 2)
        {
            // Плавно меняем множитель для каждого сэмпла
            _currentGain += (targetGain - _currentGain) * SmoothSpeed;

            short sample = BitConverter.ToInt16(buffer, i);
            float processed = (sample / 32768f) * _currentGain;

            // Хард-лимитер от хрипа (clipping)
            if (processed > 0.99f) processed = 0.99f;
            if (processed < -0.99f) processed = -0.99f;

            short outSample = (short)(processed * 32767);
            byte[] bytes = BitConverter.GetBytes(outSample);
            buffer[i] = bytes[0];
            buffer[i + 1] = bytes[1];
        }
        
        // Для визуализации
        CurrentInputLevel = currentRms;
        CurrentGain = _currentGain;
    }

    public void ClearHistory()
    {
        lock (InputHistory)
        {
            InputHistory.Clear();
            OutputHistory.Clear();
        
            // Заполняем нулями, чтобы график не был пустым при старте
            for (int i = 0; i < 100; i++)
            {
                InputHistory.Enqueue(0);
                OutputHistory.Enqueue(0);
            }
        }
    }

    public float CurrentInputLevel { get; private set; }
    public float CurrentGain { get; private set; }
}