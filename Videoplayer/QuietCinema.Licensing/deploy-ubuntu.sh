#!/usr/bin/env bash
set -euo pipefail

app=/opt/quietcinema-licensing
env_file=/etc/quietcinema-licensing.env
host=licenses.skarsite.site
service=quietcinema-licensing

if [[ $EUID -ne 0 ]]; then
    echo 'Run this installer as root.' >&2
    exit 1
fi

cd -- "$(dirname -- "$0")"
exec 9>/run/lock/quietcinema-licensing.lock
flock -n 9

if [[ ! -e "$app/owns-caddy" ]] && {
    command -v caddy >/dev/null || [[ -e /etc/caddy/Caddyfile ]] ||
        [[ -n $(ss -H -ltn '( sport = :80 or sport = :443 )') ]]
}; then
    echo 'An existing web server or Caddy configuration needs to be reviewed first.' >&2
    exit 1
fi
if ! systemctl is-active --quiet "$service" && [[ -n $(ss -H -ltn 'sport = :8787') ]]; then
    echo 'Port 8787 is already in use.' >&2
    exit 1
fi

case $(uname -m) in
    x86_64) node_arch=x64 ;;
    aarch64) node_arch=arm64 ;;
    *) echo 'This installer supports x86-64 and ARM64.' >&2; exit 1 ;;
esac

install -d -m 0755 "$app"
tmp=$(mktemp -d "$app/.deploy.XXXXXXXX")
trap 'rm -rf -- "$tmp"' EXIT

if [[ ! -x "$app/node/bin/node" ]]; then
    releases=https://nodejs.org/download/release/latest-jod
    curl -fsSL "$releases/SHASUMS256.txt" -o "$tmp/SHASUMS256.txt"
    node_release=$(awk -v arch="$node_arch" '$2 ~ ("^node-v22[.][0-9]+[.][0-9]+-linux-" arch "[.]tar[.]xz$") {print $2}' "$tmp/SHASUMS256.txt")
    [[ -n $node_release ]]
    node_version=${node_release#node-}
    node_version=${node_version%%-linux-*}
    node_url="https://nodejs.org/download/release/$node_version/$node_release"
    if ! curl -fsSL "$node_url" -o "$tmp/$node_release"; then
        printf 'Could not download Node.js from %s\n' "$node_url" >&2
        exit 1
    fi
    (cd "$tmp" && sha256sum --ignore-missing --check SHASUMS256.txt)
    install -d -m 0755 "$tmp/node"
    tar -xJf "$tmp/$node_release" -C "$tmp/node" --strip-components=1 --no-same-owner
    mv -T -- "$tmp/node" "$app/node"
fi
export PATH="$app/node/bin:$PATH"

if [[ ! -e "$env_file" ]]; then
    read -rp 'Postbox API key ID: ' smtp_user </dev/tty
    read -rsp 'Postbox API key secret: ' smtp_password </dev/tty
    printf '\n'
    if [[ ! $smtp_user =~ ^[A-Za-z0-9_+/=.-]+$ || ! $smtp_password =~ ^[A-Za-z0-9_+/=.-]+$ ]]; then
        echo 'Enter a valid Postbox API key ID and secret.' >&2
        exit 1
    fi
    (
        umask 077
        webhook_key=$(openssl rand -hex 32)
        license_secret=$(openssl rand -hex 32)
        cat >"$tmp/settings" <<EOF
QC_LAVA_WEBHOOK_KEY=$webhook_key
QC_LICENSE_SECRET=$license_secret
QC_LICENSE_DB=/var/lib/quietcinema-licensing/licenses.sqlite
SMTP_HOST=postbox.cloud.yandex.net
SMTP_PORT=587
SMTP_USER=$smtp_user
SMTP_PASSWORD=$smtp_password
SMTP_FROM=licenses@skarsite.site
EOF
    )
    chmod 0600 "$tmp/settings"
    mv -- "$tmp/settings" "$env_file"
    unset smtp_password smtp_user
fi

install -m 0644 package.json package-lock.json start.mjs server.mjs "$app/"
(cd "$app" && npm ci --omit=dev --ignore-scripts --no-audit --no-fund)

cat >/etc/systemd/system/quietcinema-licensing.service <<'EOF'
[Unit]
Description=QuietCinema Pro licensing service
After=network.target

[Service]
ExecStart=/opt/quietcinema-licensing/node/bin/node /opt/quietcinema-licensing/start.mjs
WorkingDirectory=/opt/quietcinema-licensing
EnvironmentFile=/etc/quietcinema-licensing.env
DynamicUser=yes
StateDirectory=quietcinema-licensing
StateDirectoryMode=0700
Restart=on-failure
RestartSec=5s

[Install]
WantedBy=multi-user.target
EOF
systemctl daemon-reload
systemctl enable "$service"
systemctl restart "$service"

if ! dpkg-query -W -f='${db:Status-Status}' caddy 2>/dev/null | grep -qx installed; then
    export NEEDRESTART_MODE=l
    apt-get update
    apt-get install -y curl gnupg debian-keyring debian-archive-keyring apt-transport-https
    caddy_repo=https://dl.cloudsmith.io/public/caddy/stable
    curl -fsSL "$caddy_repo/gpg.key" | gpg --batch --yes --dearmor -o /usr/share/keyrings/caddy-stable-archive-keyring.gpg
    curl -fsSL "$caddy_repo/debian.deb.txt" -o /etc/apt/sources.list.d/caddy-stable.list
    chmod 0644 /usr/share/keyrings/caddy-stable-archive-keyring.gpg /etc/apt/sources.list.d/caddy-stable.list
    apt-get update
    touch "$app/owns-caddy"
    apt-get install -y caddy
fi

if ! grep -Fxq '# QuietCinema Pro managed site' /etc/caddy/Caddyfile; then
    original=/etc/caddy/Caddyfile.quietcinema-original
    if [[ -e "$original" ]] && ! cmp -s /etc/caddy/Caddyfile "$original"; then
        echo 'The Caddyfile has changed since setup. Review it before rerunning.' >&2
        exit 1
    fi
    cat >"$tmp/Caddyfile" <<EOF
# QuietCinema Pro managed site
$host {
    reverse_proxy 127.0.0.1:8787
}
EOF
    caddy validate --config "$tmp/Caddyfile" --adapter caddyfile
    cp -n -- /etc/caddy/Caddyfile "$original"
    install -m 0644 "$tmp/Caddyfile" /etc/caddy/Caddyfile
fi
systemctl enable --now caddy
systemctl reload caddy

status=$(curl --silent --show-error --connect-timeout 5 --max-time 10 \
    --retry 12 --retry-all-errors --retry-delay 5 --retry-max-time 75 \
    --header 'Content-Type: application/json' --data '{' --output /dev/null \
    --write-out '%{http_code}' "https://$host/licenses/validate")
if [[ $status != 400 ]]; then
    echo "License endpoint returned HTTP $status. Expected 400 for malformed JSON." >&2
    exit 1
fi
echo "QuietCinema HTTPS OK at https://$host/licenses/validate"
