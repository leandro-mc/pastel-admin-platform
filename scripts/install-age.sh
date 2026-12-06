#!/usr/bin/env bash
# Instala age en un runner de GitHub (Linux amd64). Lo usan Backup y Deploy (respaldo previo).
# Las claves poscuánticas (age1pq1…) exigen age >= 1.3; la de apt (1.1) no las entiende. Versión y suma fijadas.
set -euo pipefail

AGE_VERSION="v1.4.0"
AGE_SHA256="63d2f666efd5456eff86c956449ecb322f2b6eb6c5a5af4714ebb318650867cd"

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

curl -fsSL -o "$tmp/age.tar.gz" "https://github.com/FiloSottile/age/releases/download/${AGE_VERSION}/age-${AGE_VERSION}-linux-amd64.tar.gz"
echo "${AGE_SHA256}  $tmp/age.tar.gz" | sha256sum --check -
tar -xzf "$tmp/age.tar.gz" -C "$tmp"
sudo install -m 0755 "$tmp"/age/age "$tmp"/age/age-keygen "$tmp"/age/age-plugin-* /usr/local/bin/
age --version
