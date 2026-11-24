export const settingsKey = "audioSettings";
export const freeMaxGainKey = "freeMaxGain";
export const freeMaxGainLimit = 3;

export const audioParameters = {
    targetLevel: { defaultValue: 0.15, minValue: 0.025, maxValue: 0.4 },
    maxGain: { defaultValue: 3, minValue: 1, maxValue: 6 },
    ceiling: { defaultValue: 0.89125, minValue: 0.2, maxValue: 0.99 },
    attackMilliseconds: { defaultValue: 20, minValue: 5, maxValue: 100 },
    releaseMilliseconds: { defaultValue: 600, minValue: 100, maxValue: 2000 }
};

export function normalizeSettings(values) {
    const settings = {};
    for (const [name, { defaultValue, minValue, maxValue }] of Object.entries(audioParameters)) {
        const value = values?.[name];
        settings[name] = Number.isFinite(value) ? Math.min(maxValue, Math.max(minValue, value)) : defaultValue;
    }
    return settings;
}

export function normalizeFreeSettings(maxGain) {
    const settings = normalizeSettings({ targetLevel: 0.1, maxGain });
    settings.maxGain = Math.min(settings.maxGain, freeMaxGainLimit);
    return settings;
}
