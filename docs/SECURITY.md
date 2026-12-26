# Security and privacy boundaries

## What must remain private

Keep webhook credentials, license generation secrets, SMTP credentials, license keys, customer records, mail transcripts, database files and backups outside version control. The API hostname, product identifier and purchase URL are visible to clients. They cannot act as credentials.

- Keep distinct, independently generated values for the two service secrets. Startup enforces a minimum of 32 trimmed characters for each. Never put real values in the example file.
- Restrict access to SQLite, logs and encrypted backups. The database holds an order ID, key digest, retry and revocation state, and an email address while delivery is pending. A prolonged failure may retain an address indefinitely. Define alerting, retention and deletion procedures.
- A browser-local key is sensitive. Local Pro state controls client preferences. Do not rely on client state for authorizing server-side operations.
- Keep the service on loopback behind HTTPS. Apply request limits and monitoring at the proxy. The service limits JSON bodies to 16 KiB. Suppress request bodies, authorization headers and raw provider replies in logs and telemetry.

## Operations

Maintain separate test and production environments. Use the test fixture for payment and mail logic. Review host changes before running any installer. Test restoration with a disposable copy and the matching secret. Changing the derivation secret while deliveries are queued can produce keys that no longer match stored digests.

If a credential is exposed, restrict access, revoke or rotate the affected value and assess the impact on pending orders before resuming mail. Review history, logs, backups and existing copies. Deleting a file from the latest commit alone cannot remove older copies.

Report sensitive findings privately to the maintainer. Do not post real keys, mail, order identifiers or database extracts in issues or pull requests.

## References

- [OWASP logging guidance](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html)
- [GitHub guidance on sensitive history](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository)
- [GitHub Actions security guidance](https://docs.github.com/en/actions/reference/security/secure-use)
