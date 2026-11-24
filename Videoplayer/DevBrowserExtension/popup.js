import { audioParameters, freeMaxGainKey, freeMaxGainLimit, normalizeFreeSettings, normalizeSettings, settingsKey } from "./audio-settings.mjs";
import { translate } from "./popup-languages.mjs";
import { hasProAccess, licenseApiUrl, proAccessKey } from "./pro-license.mjs";

const toggle = document.getElementById("toggle");
const status = document.getElementById("status");
const settingsPanel = document.getElementById("settings");
const maxGain = document.getElementById("maxGain");
const proGainRange = document.getElementById("pro-gain-range");
const reset = document.getElementById("reset");
const proInfo = document.getElementById("pro-info");
const activationForm = document.getElementById("activate-pro");
const licenseStatus = document.getElementById("license-status");
const languageButtons = document.querySelectorAll("[data-language]");
const languageKey = "interfaceLanguage";
const historySize = 200;
const waves = Object.fromEntries(["before", "after"].map((name) => {
    const canvas = document.getElementById(name);
    return [name, { context: canvas.getContext("2d"), color: getComputedStyle(canvas).color, peaks: [] }];
}));
const controls = Object.entries(audioParameters).map(([name, { minValue, maxValue }]) => {
    const input = document.getElementById(name);
    input.min = minValue;
    input.max = maxValue;
    return { name, input, output: document.querySelector(`label[for="${name}"] .value`) };
});
let settings;
let language = "ru";
let proEnabled = false;
let tabId;
let monitor;

function formatValue(name, value) {
    if (name === "maxGain") {
        return `${value.toLocaleString(language, { maximumFractionDigits: 1 })}×`;
    }
    if (name.endsWith("Milliseconds")) {
        return `${value} ${translate("milliseconds", language)}`;
    }
    return `${(20 * Math.log10(value)).toLocaleString(language, { maximumFractionDigits: 1 })} dBFS`;
}

function renderSettings() {
    for (const { name, input, output } of controls) {
        input.value = settings[name];
        output.textContent = formatValue(name, settings[name]);
    }
}

function renderLanguage(selected) {
    language = selected === "en" ? "en" : "ru";
    document.documentElement.lang = language;
    for (const element of document.querySelectorAll("[data-text]")) {
        element.textContent = translate(element.dataset.text, language);
    }
    for (const element of document.querySelectorAll("[data-aria-label]")) {
        element.setAttribute("aria-label", translate(element.dataset.ariaLabel, language));
    }
    for (const button of languageButtons) {
        button.setAttribute("aria-pressed", button.dataset.language === language);
    }
    if (settings) {
        renderSettings();
    }
}

async function loadLanguage() {
    const saved = await chrome.storage.local.get(languageKey).catch(() => ({}));
    renderLanguage(saved[languageKey]);
    for (const button of languageButtons) {
        button.disabled = false;
    }
}

for (const button of languageButtons) {
    button.addEventListener("click", async () => {
        renderLanguage(button.dataset.language);
        try {
            await chrome.storage.local.set({ [languageKey]: language });
        } catch {
            showMessage(status, "languageSaveFailed", true);
        }
    });
}

async function loadSettings() {
    const saved = await chrome.storage.local.get([settingsKey, freeMaxGainKey, proAccessKey]);
    proEnabled = hasProAccess(saved[proAccessKey]);
    settings = proEnabled ? normalizeSettings(saved[settingsKey]) : normalizeFreeSettings(saved[freeMaxGainKey]);
    maxGain.max = proEnabled ? audioParameters.maxGain.maxValue : freeMaxGainLimit;
    proGainRange.hidden = proEnabled;
    maxGain.setAttribute("aria-describedby", proEnabled ? "" : proGainRange.id);
    renderSettings();
    for (const { input } of controls) {
        input.disabled = !proEnabled && input !== maxGain;
    }
    reset.disabled = !proEnabled;
    settingsPanel.disabled = false;
    proInfo.hidden = proEnabled;
}

async function saveSettings() {
    try {
        await chrome.storage.local.set(proEnabled ? { [settingsKey]: settings } : { [freeMaxGainKey]: settings.maxGain });
    } catch {
        showMessage(status, "settingsSaveFailed", true);
    }
}

for (const { name, input, output } of controls) {
    input.addEventListener("input", () => { output.textContent = formatValue(name, input.valueAsNumber); });
    input.addEventListener("change", () => {
        if (input.matches(":disabled")) {
            return;
        }
        settings = proEnabled
            ? normalizeSettings({ ...settings, [name]: input.valueAsNumber })
            : normalizeFreeSettings(input.valueAsNumber);
        saveSettings();
    });
}

reset.addEventListener("click", () => {
    if (!proEnabled) {
        return;
    }
    settings = normalizeSettings();
    renderSettings();
    saveSettings();
});

toggle.addEventListener("click", async () => {
    toggle.disabled = true;
    showMessage(status, "switchingCapture");
    try {
        const result = await chrome.runtime.sendMessage({ target: "background", type: "toggle", tabId });
        if (!result?.ok) {
            throw new Error(result?.error);
        }
        showCapture(result.active);
    } catch (error) {
        showError(status, error, "toggleFailed");
    } finally {
        toggle.disabled = false;
    }
});

chrome.tabCapture.onStatusChanged.addListener(({ tabId: changedTab, status: captureStatus }) => {
    if (changedTab === tabId && (captureStatus === "stopped" || captureStatus === "error")) {
        showCapture(false);
    }
});

chrome.storage.onChanged.addListener((changes, areaName) => {
    if (areaName === "local" && changes[proAccessKey]) {
        loadSettings().catch(() => showMessage(status, "proAccessCheckFailed", true));
    }
});

function setText(element, key) {
    element.dataset.text = key;
    element.textContent = translate(key, language);
}

function showMessage(element, key, isError = false) {
    setText(element, key);
    element.dataset.error = isError;
}

function showError(element, error, fallback) {
    showMessage(element, translate(error?.message, language) ? error.message : fallback, true);
}

async function sendLicenseRequest(type, key) {
    const result = await chrome.runtime.sendMessage({ target: "background", type, key });
    if (!result?.ok) {
        throw new Error(result?.error);
    }
}

activationForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const submit = event.submitter;
    submit.disabled = true;
    showMessage(licenseStatus, "checkingLicense");
    try {
        await sendLicenseRequest("activatePro", document.getElementById("license-key").value);
        activationForm.reset();
        await loadSettings();
        showMessage(licenseStatus, "");
    } catch (error) {
        showError(licenseStatus, error, "proAccessCheckFailed");
    } finally {
        submit.disabled = false;
    }
});

function showCapture(active) {
    toggle.dataset.active = active;
    setText(toggle, active ? "disable" : "enable");
    showMessage(status, active ? "captureEnabled" : "captureDisabled");
    if (active && !monitor) {
        const port = chrome.runtime.connect({ name: "levels" });
        monitor = port;
        port.onMessage.addListener((levels) => {
            for (const name of ["before", "after"]) {
                const wave = waves[name];
                wave.peaks.push(levels[name]);
                if (wave.peaks.length > historySize) {
                    wave.peaks.shift();
                }
                drawWave(wave);
            }
        });
        port.onDisconnect.addListener(() => {
            if (monitor === port) {
                monitor = undefined;
            }
        });
        port.postMessage(tabId);
    } else if (!active) {
        monitor?.disconnect();
        monitor = undefined;
        for (const wave of Object.values(waves)) {
            wave.peaks.length = 0;
            drawWave(wave);
        }
    }
}

function drawWave({ context, color, peaks }) {
    const { width, height } = context.canvas;
    const middle = height / 2;
    const columnWidth = width / historySize;
    context.clearRect(0, 0, width, height);
    context.fillStyle = "#2b3642";
    context.fillRect(0, middle, width, 1);
    for (let quarter = 1; quarter < 4; quarter++) {
        context.fillRect(width * quarter / 4, 0, 1, height);
    }

    context.fillStyle = color;
    let x = width - peaks.length * columnWidth;
    for (const [min, max] of peaks) {
        const top = middle * (1 - Math.min(1, max));
        const bottom = middle * (1 - Math.max(-1, min));
        context.fillRect(x, top, Math.ceil(columnWidth), Math.max(1, bottom - top));
        x += columnWidth;
    }
}

async function initialize() {
    const [[tab], captures] = await Promise.all([
        chrome.tabs.query({ active: true, currentWindow: true }),
        chrome.tabCapture.getCapturedTabs(),
        loadSettings(),
        loadLanguage()
    ]);
    if (licenseApiUrl) {
        document.getElementById("pro-purchase").hidden = false;
        sendLicenseRequest("refreshPro").catch((error) => showError(licenseStatus, error, "proAccessCheckFailed"));
    }
    tabId = tab?.id;
    if (tabId === undefined) {
        showMessage(status, "tabUnavailable", true);
        return;
    }
    showCapture(captures.some((item) => item.tabId === tabId && item.status === "active"));
    toggle.disabled = false;
}

initialize().catch(() => showMessage(status, "popupOpenFailed", true));
