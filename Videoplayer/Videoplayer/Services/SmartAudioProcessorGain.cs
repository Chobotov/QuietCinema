using System;

namespace Videoplayer.Services;

public class SmartAudioProcessorGain
{
    public float Threshold { get; set; } = 0.15f; 
    public float MakeupGain { get; set; } = 1.5f;
    
    public float CurrentInputLevel { get; private set; }
    public float CurrentGain { get; private set; }

    private float _smoothGain = 1.0f;
    private const float ReleaseSpeed = 0.001f; // Как быстро возвращается громкость (медленно)
    private const float AttackSpeed = 0.05f;   // Как быстро гасится взрыв (быстро)

    public void Process(byte[] buffer, int length)
    {
        float maxPeak = 0;

        for (int i = 0; i < length; i += 4) 
        {
            // Читаем данные аккуратно
            short sL = BitConverter.ToInt16(buffer, i);
            short sR = BitConverter.ToInt16(buffer, i + 2);

            float fL = sL / 32768f;
            float fR = sR / 32768f;

            float currentAbs = Math.Max(Math.Abs(fL), Math.Abs(fR));
            if (currentAbs > maxPeak) maxPeak = currentAbs;

            // Логика целевого усиления
            float targetGain = MakeupGain;
            if (currentAbs > Threshold)
            {
                targetGain = (Threshold / currentAbs) * MakeupGain;
            }

            // РАЗДЕЛЬНАЯ СКОРОСТЬ: Атака должна быть быстрее релиза, 
            // чтобы уши не болели от мгновенных всплесков.
            float factor = (targetGain < _smoothGain) ? AttackSpeed : ReleaseSpeed;
            _smoothGain += (targetGain - _smoothGain) * factor;

            // Ограничиваем, чтобы не улетело в бесконечность
            _smoothGain = Math.Clamp(_smoothGain, 0.1f, 5.0f);
            
            // Применяем и записываем
            WriteSample(buffer, i, fL * _smoothGain);
            WriteSample(buffer, i + 2, fR * _smoothGain);
        }

        CurrentInputLevel = maxPeak;
        CurrentGain = _smoothGain;
    }

    private void WriteSample(byte[] buffer, int index, float value)
    {
        // Жесткий лимитер - спасает от цифрового хрипа (Clipping)
        if (value > 0.99f) value = 0.99f;
        if (value < -0.99f) value = -0.99f;

        short sample = (short)(value * 32767);
        buffer[index] = (byte)(sample & 0xFF);
        buffer[index + 1] = (byte)((sample >> 8) & 0xFF);
    }
}