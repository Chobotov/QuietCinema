import { createHash, createHmac, timingSafeEqual } from "node:crypto";
import { createServer } from "node:http";
import { DatabaseSync } from "node:sqlite";

const productId = "44823f49-6813-4757-8ad0-807cbb89c841";
const contractIdPattern = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const licenseKeyPattern = /^QCPro-[a-zA-Z0-9_-]{43}$/;
const emailPattern = /^[^\s@<>,;\\"]+@[^\s@<>,;\\"]+\.[^\s@<>,;\\"]+$/;
const retryDelay = 60_000;
const maxBodySize = 16_384;

function hash(value) {
    return createHash("sha256").update(value).digest();
}

function licenseKey(secret, contractId) {
    const proof = createHmac("sha256", secret).update(contractId).digest("base64url");
    return "QCPro-" + proof;
}

function canSendTo(email) {
    return typeof email === "string" && email.length <= 254 && emailPattern.test(email) &&
        /^[\x21-\x7e]+$/.test(email.slice(0, email.indexOf("@")));
}

async function readJson(request) {
    let size = 0;
    const chunks = [];
    for await (const chunk of request) {
        size += chunk.length;
        if (size > maxBodySize) {
            throw new SyntaxError("Request body is too large.");
        }
        chunks.push(chunk);
    }
    return JSON.parse(Buffer.concat(chunks).toString("utf8"));
}

function reply(response, status, body) {
    response.writeHead(status, { "Content-Type": "application/json", "Cache-Control": "no-store" });
    response.end(body ? JSON.stringify(body) : undefined);
}

export function openLicenses(path) {
    const database = new DatabaseSync(path);
    database.exec("PRAGMA busy_timeout = 5000");
    database.exec(
        "CREATE TABLE IF NOT EXISTS licenses (" +
        "contract_id TEXT PRIMARY KEY, key_hash BLOB UNIQUE NOT NULL, email TEXT, " +
        "retry_at INTEGER NOT NULL DEFAULT 0, revoked INTEGER NOT NULL DEFAULT 0) STRICT"
    );
    return database;
}

export function createLicenseServer({ database, webhookSecret, licenseSecret, sendLicense }) {
    const expectedWebhookKey = hash(webhookSecret);
    const save = database.prepare("INSERT OR IGNORE INTO licenses (contract_id, key_hash, email) VALUES (?, ?, ?)");
    const lookup = database.prepare("SELECT 1 FROM licenses WHERE key_hash = ? AND revoked = 0");
    const pending = database.prepare(
        "SELECT contract_id, email FROM licenses WHERE revoked = 0 AND email IS NOT NULL AND retry_at <= ? LIMIT 20"
    );
    const sent = database.prepare("UPDATE licenses SET email = NULL WHERE contract_id = ?");
    const retry = database.prepare("UPDATE licenses SET retry_at = ? WHERE contract_id = ?");
    let delivery;

    async function deliverPending() {
        for (const row of pending.all(Date.now())) {
            const key = licenseKey(licenseSecret, row.contract_id);
            try {
                await sendLicense(row.email, key, row.contract_id);
                sent.run(row.contract_id);
            } catch (error) {
                retry.run(Date.now() + retryDelay, row.contract_id);
                const code = typeof error?.code === "string" && /^[A-Z][A-Z0-9_]{0,31}$/.test(error.code)
                    ? error.code
                    : error instanceof TypeError ? "TypeError" : "unknown";
                const command = typeof error?.command === "string" &&
                    /^(CONN|API|[EL]HLO|HELO|STARTTLS|AUTH (PLAIN|LOGIN|CRAM-MD5|XOAUTH2)|MAIL FROM|RCPT TO|DATA|RSET)$/.test(error.command)
                    ? error.command
                    : "-";
                const status = Number.isInteger(error?.responseCode) ? error.responseCode : "-";
                const detail = typeof error?.response === "string"
                    ? error.response.match(/^[45]\d{2}[ -]([45]\.\d{1,3}\.\d{1,3})\b/)?.[1] ?? "-"
                    : "-";
                const rejection = status === 500 && command === "DATA" && typeof error.response === "string"
                    ? error.response
                        .replaceAll(row.email, "[recipient]")
                        .replaceAll(key, "[license key]")
                        .replace(/[^\s<>"',;]+@[^\s<>"',;]+/g, "[address]")
                        .replace(/[\u0000-\u001f\u007f]+/g, " ")
                        .slice(0, 350)
                    : "-";
                console.error(
                    "Could not send license for order %s. SMTP: %s, %s, %s %s. Delivery will be retried. Reply: %s",
                    row.contract_id, code, command, status, detail, rejection
                );
            }
        }
    }

    function deliver() {
        delivery ??= deliverPending().finally(() => { delivery = undefined; });
        return delivery;
    }

    function scheduleDelivery() {
        deliver().catch(() => console.error("Could not process the license mail queue."));
    }

    const server = createServer(async (request, response) => {
        try {
            if (request.method === "POST" && request.url === "/webhooks/lava") {
                const supplied = request.headers["x-api-key"];
                if (typeof supplied !== "string" || !timingSafeEqual(hash(supplied), expectedWebhookKey)) {
                    return reply(response, 401);
                }

                const event = await readJson(request);
                if (event?.eventType === "payment.success" && event.product?.id === productId) {
                    const { contractId } = event;
                    const email = event.buyer?.email;
                    if (typeof contractId !== "string" || !contractIdPattern.test(contractId) || !canSendTo(email)) {
                        return reply(response, 400);
                    }

                    const orderId = contractId.toLowerCase();
                    const key = licenseKey(licenseSecret, orderId);
                    save.run(orderId, hash(key), email);
                    scheduleDelivery();
                }
                return reply(response, 204);
            }

            if (request.method === "POST" && request.url === "/licenses/validate") {
                const body = await readJson(request);
                const key = body?.key;
                if (typeof key === "string" && licenseKeyPattern.test(key) && lookup.get(hash(key))) {
                    return reply(response, 200, { active: true });
                }
            }
            return reply(response, 404);
        } catch (error) {
            if (!(error instanceof SyntaxError)) {
                console.error("License server could not process a request.");
            }
            return reply(response, error instanceof SyntaxError ? 400 : 500);
        }
    });

    const timer = setInterval(scheduleDelivery, retryDelay);
    timer.unref();
    server.once("listening", scheduleDelivery);
    server.once("close", () => clearInterval(timer));
    return { server, deliver };
}
