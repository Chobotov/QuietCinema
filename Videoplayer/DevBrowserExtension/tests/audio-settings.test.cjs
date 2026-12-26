const assert = require("node:assert/strict");
const { test } = require("node:test");

const audioSettings = import("../audio-settings.mjs");
const proLicense = import("../pro-license.mjs");
const apiUrl = "https://example.test/licenses/validate";

function confirmedLicense() {
    return { key: "test-key", apiUrl, validatedAt: Date.now() };
}

test("getPlaybackSettings_FreeWithSavedProSettings_UsesFreeDefaults", async () => {
    const { normalizeSettings, settingsKey } = await audioSettings;
    const { getPlaybackSettings, proAccessKey, recheckAfter } = await proLicense;
    const saved = { [settingsKey]: { ceiling: 0.25, maxGain: 5, targetLevel: 0.4 } };
    const expired = { ...confirmedLicense(), validatedAt: Date.now() - 7 * recheckAfter };

    for (const access of [undefined, true, expired, { ...confirmedLicense(), apiUrl: "https://other.test" }]) {
        assert.deepEqual(getPlaybackSettings({ ...saved, [proAccessKey]: access }, apiUrl), {
            ...normalizeSettings(), targetLevel: 0.1, maxGain: 3
        });
    }
    assert.deepEqual(saved[settingsKey], { ceiling: 0.25, maxGain: 5, targetLevel: 0.4 });
});

test("getPlaybackSettings_FreeWithSavedGain_ClampsGainToFreeRange", async () => {
    const { freeMaxGainKey } = await audioSettings;
    const { getPlaybackSettings } = await proLicense;

    for (const [savedGain, expectedGain] of [[0.5, 1], [1, 1], [2.4, 2.4], [3, 3], [5, 3], ["2", 3]]) {
        assert.equal(getPlaybackSettings({ [freeMaxGainKey]: savedGain }, apiUrl).maxGain, expectedGain);
    }
});

test("getPlaybackSettings_ProWithSavedSettings_NormalizesSettings", async () => {
    const { freeMaxGainKey, normalizeSettings, settingsKey } = await audioSettings;
    const { getPlaybackSettings, proAccessKey } = await proLicense;
    const saved = { [proAccessKey]: confirmedLicense(), [settingsKey]: { ceiling: 0.25, maxGain: 10 }, [freeMaxGainKey]: 2 };

    assert.deepEqual(getPlaybackSettings(saved, apiUrl), { ...normalizeSettings(), ceiling: 0.25, maxGain: 6 });
});

test("validateProLicense_ConfirmedKey_ReturnsLocalLicense", async (t) => {
    const { validateProLicense } = await proLicense;
    t.mock.method(globalThis, "fetch", async (url, options) => {
        assert.equal(url, apiUrl);
        assert.equal(options.method, "POST");
        assert.deepEqual(JSON.parse(options.body), { key: "test-key" });
        return Response.json({ active: true });
    });

    const license = await validateProLicense("test-key", apiUrl);
    assert.deepEqual(license, { ...confirmedLicense(), validatedAt: license.validatedAt });
});

test("validateProLicense_DeniedKey_ReturnsNull", async (t) => {
    const { validateProLicense } = await proLicense;
    t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 404 }));

    assert.equal(await validateProLicense("test-key", apiUrl), null);
});

test("validateProLicense_ServerUnavailable_RejectsWithoutDenial", async (t) => {
    const { validateProLicense } = await proLicense;
    t.mock.method(globalThis, "fetch", async () => new Response(null, { status: 503 }));

    await assert.rejects(validateProLicense("test-key", apiUrl), /License check failed/);
});

test("offline access ends exactly at seven days and rejects future timestamps", async () => {
    const { hasProAccess, recheckAfter } = await proLicense;
    const license = confirmedLicense();
    const expiry = license.validatedAt + 7 * recheckAfter;
    assert.equal(hasProAccess(license, apiUrl, license.validatedAt - 1), false);
    assert.equal(hasProAccess(license, apiUrl, expiry - 1), true);
    assert.equal(hasProAccess(license, apiUrl, expiry), false);
});
