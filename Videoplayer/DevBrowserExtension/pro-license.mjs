import { freeMaxGainKey, normalizeFreeSettings, normalizeSettings, settingsKey } from "./audio-settings.mjs";

export const licenseApiUrl = "https://licenses.skarsite.site/licenses/validate";

export const proAccessKey = "proAccess";
export const recheckAfter = 24 * 60 * 60 * 1000;
const offlineWindow = 7 * recheckAfter;
export function isCurrentLicense(license, apiUrl = licenseApiUrl) {
    return Boolean(apiUrl && license && typeof license.key === "string" && license.key && license.apiUrl === apiUrl);
}

export function hasProAccess(license, apiUrl = licenseApiUrl, now = Date.now()) {
    return isCurrentLicense(license, apiUrl) && Number.isFinite(license.validatedAt) &&
        license.validatedAt <= now && now < license.validatedAt + offlineWindow;
}

export function getPlaybackSettings(saved, apiUrl = licenseApiUrl) {
    return hasProAccess(saved[proAccessKey], apiUrl)
        ? normalizeSettings(saved[settingsKey])
        : normalizeFreeSettings(saved[freeMaxGainKey]);
}

export async function validateProLicense(key, apiUrl = licenseApiUrl) {
    const response = await fetch(apiUrl, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ key }),
        credentials: "omit",
        redirect: "error",
        signal: AbortSignal.timeout(8000)
    });
    if (response.status === 404) {
        return null;
    }
    if (!response.ok || (await response.json()).active !== true) {
        throw new Error("License check failed.");
    }

    return { key, apiUrl, validatedAt: Date.now() };
}
