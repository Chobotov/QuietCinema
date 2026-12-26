import assert from "node:assert/strict";
import { once } from "node:events";
import { test } from "node:test";
import { getPlaybackSettings, proAccessKey, validateProLicense } from "../DevBrowserExtension/pro-license.mjs";
import { settingsKey } from "../DevBrowserExtension/audio-settings.mjs";
import { createLicenseServer, openLicenses } from "./server.mjs";

const webhookSecret = "test-webhook-secret-not-used-outside-tests";
const licenseSecret = "test-license-secret-not-used-outside-tests";
const payment = {
    eventType: "payment.success",
    contractId: "20000000-0000-4000-8000-000000000000",
    product: { id: "44823f49-6813-4757-8ad0-807cbb89c841" },
    buyer: { email: "buyer@example.test" },
    amount: 400,
    currency: "RUB"
};

async function fixture(t, sendLicense) {
    const database = openLicenses(":memory:");
    const { server, deliver } = createLicenseServer({ database, webhookSecret, licenseSecret, sendLicense });
    server.listen(0, "127.0.0.1");
    await once(server, "listening");
    t.after(async () => {
        await new Promise((resolve) => server.close(resolve));
        await deliver();
        database.close();
    });
    const baseUrl = "http://127.0.0.1:" + server.address().port;
    return {
        database,
        deliver,
        apiUrl: baseUrl + "/licenses/validate",
        postPayment(event, secret = webhookSecret) {
            return fetch(baseUrl + "/webhooks/lava", {
                method: "POST",
                headers: { "Content-Type": "application/json", "X-Api-Key": secret },
                body: JSON.stringify(event)
            });
        }
    };
}

test("PaymentConfirmation_DuplicateOrders_SendOneKeyThatUnlocksPro", async (t) => {
    const emails = [];
    const { postPayment, deliver, apiUrl, database } = await fixture(t, async (email, key) => {
        emails.push({ email, key });
    });
    const attempts = await Promise.all([postPayment(payment), postPayment(payment)]);
    assert.deepEqual(attempts.map((response) => response.status), [204, 204]);
    await deliver();
    assert.equal(emails.length, 1);
    assert.equal(emails[0].email, payment.buyer.email);

    const license = await validateProLicense(emails[0].key, apiUrl);
    assert.equal(getPlaybackSettings({ [proAccessKey]: license, [settingsKey]: { ceiling: 0.25 } }, apiUrl).ceiling, 0.25);
    database.prepare("UPDATE licenses SET revoked = 1 WHERE contract_id = ?").run(payment.contractId);
    assert.equal(await validateProLicense(emails[0].key, apiUrl), null);
    assert.equal((await postPayment(payment)).status, 204);
    assert.equal(await validateProLicense(emails[0].key, apiUrl), null);
});

test("PaymentConfirmation_UntrustedUnrelatedOrFailedEvents_DoNotIssueLicense", async (t) => {
    const { postPayment, deliver, database } = await fixture(t, () => assert.fail("Unexpected email"));
    assert.equal((await postPayment(payment, "wrong-key")).status, 401);
    assert.equal((await postPayment({ ...payment, product: { id: "another-product" } })).status, 204);
    assert.equal((await postPayment({ ...payment, eventType: "payment.failed" })).status, 204);
    assert.equal((await postPayment({ ...payment, buyer: {} })).status, 400);
    assert.equal((await postPayment({ ...payment, buyer: { email: "\u0441ustomer@example.test" } })).status, 400);
    await deliver();
    assert.equal(database.prepare("SELECT count(*) AS total FROM licenses").get().total, 0);
});

test("PaymentConfirmation_MailTemporarilyFails_RetriesUsingTheSameKey", async (t) => {
    const attempts = [];
    const logError = t.mock.method(console, "error", () => {});
    const { postPayment, deliver, database } = await fixture(t, async (_email, key) => {
        attempts.push(key);
        if (attempts.length === 1) {
            throw Object.assign(new Error("SMTP temporarily unavailable"), {
                code: "EMESSAGE",
                command: "DATA",
                responseCode: 500,
                response: `500 validation failed for ${_email}: ${key}\nRequestID: test-request`
            });
        }
    });
    assert.equal((await postPayment(payment)).status, 204);
    await deliver();
    assert.equal(attempts.length, 1);
    const logged = logError.mock.calls[0].arguments.join(" ");
    assert.match(logged, /EMESSAGE DATA 500 -/);
    assert.doesNotMatch(logged, /buyer@example\.test|QCPro-|test-request|validation failed/);
    assert.ok(!logged.includes(payment.contractId));
    assert.equal(database.prepare("SELECT email FROM licenses").get().email, payment.buyer.email);
    database.exec("UPDATE licenses SET retry_at = 0");
    await deliver();
    assert.deepEqual(attempts, [attempts[0], attempts[0]]);
    assert.equal(database.prepare("SELECT email FROM licenses").get().email, null);
});

test("Invalid and oversized JSON leave the database unchanged", async (t) => {
    const { apiUrl, database } = await fixture(t, () => assert.fail("Unexpected email"));
    for (const body of ["{", JSON.stringify({ key: "a".repeat(16384) })]) {
        const response = await fetch(apiUrl, {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body
        });
        assert.equal(response.status, 400);
        assert.equal(response.headers.get("cache-control"), "no-store");
    }
    assert.equal(database.prepare("SELECT count(*) AS n FROM licenses").get().n, 0);
});

test("Validation does not reflect unknown keys or cache a denial", async (t) => {
    const { apiUrl } = await fixture(t, () => assert.fail("Unexpected email"));
    const response = await fetch(apiUrl, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ key: "example-invalid" })
    });
    assert.equal(response.status, 404);
    assert.equal(response.headers.get("cache-control"), "no-store");
    assert.equal(await response.text(), "");
});

test("Revoking a pending order stops retries", async (t) => {
    let calls = 0;
    t.mock.method(console, "error", () => {});
    const { postPayment, deliver, database } = await fixture(t, async () => {
        calls++;
        throw new Error("Mail unavailable");
    });
    assert.equal((await postPayment(payment)).status, 204);
    await deliver();
    assert.equal(calls, 1);
    database.prepare("UPDATE licenses SET revoked = 1, email = NULL, retry_at = 0 WHERE contract_id = ?")
        .run(payment.contractId);
    await deliver();
    assert.equal(calls, 1);
});
