import { mkdirSync } from "node:fs";
import { dirname } from "node:path";
import nodemailer from "nodemailer";
import { createLicenseServer, openLicenses } from "./server.mjs";

function setting(name, minimumLength = 1) {
    const value = process.env[name];
    if (!value || value.trim().length < minimumLength) {
        throw new Error("Set " + name + " before starting the license server.");
    }
    return value;
}

const databasePath = process.env.QC_LICENSE_DB || "data/licenses.sqlite";
mkdirSync(dirname(databasePath), { recursive: true });
const database = openLicenses(databasePath);

if (process.argv[2] === "--revoke") {
    const orderId = process.argv[3]?.toLowerCase();
    const result = database.prepare("UPDATE licenses SET revoked = 1, email = NULL WHERE contract_id = ?")
        .run(orderId ?? "");
    console.log(result.changes ? "License revoked." : "Order not found.");
    process.exitCode = result.changes ? 0 : 1;
    database.close();
} else {
    const webhookSecret = setting("QC_LAVA_WEBHOOK_KEY", 32);
    const licenseSecret = setting("QC_LICENSE_SECRET", 32);
    const from = setting("SMTP_FROM");
    const port = Number(process.env.SMTP_PORT || 587);
    const transport = nodemailer.createTransport({
        host: setting("SMTP_HOST"),
        port,
        secure: port === 465,
        requireTLS: port !== 465,
        auth: { user: setting("SMTP_USER"), pass: setting("SMTP_PASSWORD") },
        connectionTimeout: 10_000,
        socketTimeout: 15_000
    });

    const { server } = createLicenseServer({
        database,
        webhookSecret,
        licenseSecret,
        async sendLicense(email, key, contractId) {
            const result = await transport.sendMail({
                from,
                to: email,
                subject: "Your QuietCinema Pro key / Ключ QuietCinema Pro",
                text: [
                    "Thanks for purchasing QuietCinema Pro!",
                    "",
                    key,
                    "",
                    "Open QuietCinema, choose “Already have a key?” (“Уже есть ключ”), and paste the key.",
                    "Keep this email to restore Pro after reinstalling the extension.",
                    "",
                    "Открой QuietCinema, нажми «Уже есть ключ», вставь ключ и нажми «Активировать».",
                    "Сохрани письмо, чтобы восстановить Pro после переустановки.",
                    "",
                    "Order / Заказ: " + contractId
                ].join("\n")
            });
            if (result.accepted.length === 0) {
                throw new Error("Mail relay rejected the recipient.");
            }
        }
    });
    const host = process.env.HOST || "127.0.0.1";
    const httpPort = Number(process.env.PORT || 8787);
    server.listen(httpPort, host, () => console.log("License server listening on %s:%s", host, httpPort));
}
