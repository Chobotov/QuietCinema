# Release checklist

Record the candidate commit, reviewer, target platform and evidence for each applicable check. Source visibility, binary distribution and production deployment require separate decisions.

## Before changing repository visibility

- [ ] Verify the final revision of the player, extension and licensing service. Retain the original proprietary [LICENSE](../LICENSE). Check ownership of the included artwork and template assets.
- [ ] Review the [GitHub viewing and forking terms](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository). Decide whether the existing history, author addresses, service domain and order integration references are suitable for display.
- [ ] Enumerate branches, tags, old commits, LFS objects if present, Actions logs, artifacts and release attachments. Scan for secrets and personal data. Resolve all findings. Verify the proposed diff contains no configuration values or database files.
- [ ] Run verification in a private environment, review workflow permissions and confirm that no job deploys or uploads assets. Confirm links and platform claims in the README.
- [ ] Obtain explicit approval of the exact source revision and visibility change.

## Before shipping an application

- [ ] Build on a supported runtime. Capture the full dependency graph, check advisories, inspect the actual package and prepare [third-party notices](DEPENDENCIES.md).
- [ ] Check Windows playback, seeking and A/V sync. Compare left and right channels with identical input. Verify the attack and release timing.
- [ ] Exercise capture, popup reopening, tab switching and recovery after capture ends in Chrome and Edge. Confirm that only intended extension assets are packaged.
- [ ] Verify Free and Pro behavior in staging, including a denial, a temporary outage and a seven-day expiry. Check that privacy disclosures match storage and network traffic.

## Before operating a service

- [ ] Verify TLS, proxy limits, credentials, backup restoration, log sanitization and mail failure alerts. Test with synthetic orders and a mail sink.
- [ ] Check duplicate notification handling, pending delivery across restart and manual revocation. Confirm product, price and refund rules with the provider.
- [ ] Review the deployment script and rollback procedure in an isolated environment. Obtain separate deployment approval.
