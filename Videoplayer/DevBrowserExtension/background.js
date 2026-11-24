import { freeMaxGainKey, settingsKey } from "./audio-settings.mjs";
import { getPlaybackSettings, hasProAccess, isCurrentLicense, licenseApiUrl, proAccessKey, recheckAfter, validateProLicense } from "./pro-license.mjs";

const offscreenPage = "offscreen.html";
let changingCapture = false;
let settingsUpdate = Promise.resolve();
let licenseOperation = Promise.resolve();

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
    if (message?.target !== "background") {
        return;
    }

    let operation;
    if (message.type === "toggle") {
        operation = toggleCapture(message.tabId).then((active) => ({ active }));
    } else if (message.type === "activatePro" || message.type === "refreshPro") {
        operation = licenseOperation.then(() => message.type === "activatePro"
            ? activatePro(message.key)
            : refreshPro());
        licenseOperation = operation.catch(() => {});
    } else {
        return;
    }

    operation.then(
        (result) => sendResponse({ ok: true, ...result }),
        (error) => sendResponse({ ok: false, error: error.message })
    );
    return true;
});

async function checkLicense(key) {
    try {
        return await validateProLicense(key);
    } catch {
        throw new Error("licenseCheckFailed");
    }
}

async function activatePro(key) {
    if (!licenseApiUrl) {
        throw new Error("purchaseUnavailable");
    }
    if (typeof key !== "string" || !key.trim() || key.trim().length > 512) {
        throw new Error("licenseKeyRequired");
    }

    const license = await checkLicense(key.trim());
    if (!license) {
        throw new Error("licenseInvalid");
    }
    await chrome.storage.local.set({ [proAccessKey]: license });
}

async function refreshPro() {
    if (!licenseApiUrl) {
        return;
    }
    const saved = await chrome.storage.local.get(proAccessKey);
    const license = saved[proAccessKey];
    if (!isCurrentLicense(license) || (hasProAccess(license) && Date.now() - license.validatedAt < recheckAfter)) {
        return;
    }

    const refreshed = await checkLicense(license.key);
    if (refreshed) {
        await chrome.storage.local.set({ [proAccessKey]: refreshed });
    } else {
        await chrome.storage.local.remove(proAccessKey);
    }
}

async function toggleCapture(tabId) {
    if (changingCapture) {
        throw new Error("captureBusy");
    }

    changingCapture = true;
    try {
        const captures = await chrome.tabCapture.getCapturedTabs();
        const capture = captures.find(({ status }) => status === "active" || status === "pending");
        if (capture?.tabId === tabId) {
            await sendToAudioPage({ type: "stop", tabId });
            await setBadge(tabId, "");
            return false;
        }

        const contexts = await chrome.runtime.getContexts({
            contextTypes: ["OFFSCREEN_DOCUMENT"],
            documentUrls: [chrome.runtime.getURL(offscreenPage)]
        });
        if (contexts.length === 0) {
            await chrome.offscreen.createDocument({
                url: offscreenPage,
                reasons: ["USER_MEDIA"],
                justification: "Process and play the selected tab's audio locally."
            });
        }

        const streamId = await chrome.tabCapture.getMediaStreamId({ targetTabId: tabId });
        await sendWithPlaybackSettings({ type: "start", tabId, streamId });
        await setBadge(tabId, "ON");
        return true;
    } catch (error) {
        console.warn("QuietCinema could not change tab audio capture:", error);
        await sendToAudioPage({ type: "stop", tabId }).catch(() => {});
        await setBadge(tabId, "!").catch(() => {});
        throw new Error("captureFailed");
    } finally {
        changingCapture = false;
    }
}

chrome.storage.onChanged.addListener((changes, areaName) => {
    if (areaName === "local" && (changes[settingsKey] || changes[freeMaxGainKey] || changes[proAccessKey])) {
        sendWithPlaybackSettings({ type: "settings" }).catch(() => {});
    }
});

chrome.tabCapture.onStatusChanged.addListener(({ tabId, status }) => {
    if (status === "stopped" || status === "error") {
        setBadge(tabId, "").catch(() => {});
    }
});

chrome.tabs.onRemoved.addListener((tabId) => {
    sendToAudioPage({ type: "stop", tabId }).catch(() => {});
});

function sendWithPlaybackSettings(message) {
    const update = settingsUpdate.then(async () => {
        const saved = await chrome.storage.local.get([settingsKey, freeMaxGainKey, proAccessKey]);
        await sendToAudioPage({ ...message, settings: getPlaybackSettings(saved) });
    });
    settingsUpdate = update.catch(() => {});
    return update;
}

async function sendToAudioPage(message) {
    const result = await chrome.runtime.sendMessage({ target: "audio", ...message });
    if (!result?.ok) {
        throw new Error(result?.error ?? "The audio page did not respond.");
    }
}

function setBadge(tabId, text) {
    return chrome.action.setBadgeText({ tabId, text });
}
