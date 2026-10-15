#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
cert_dir="$repo_root/src/infrastructure/compose/mailpit/certs"

mkdir -p "$cert_dir"

if [[ -s "$cert_dir/ca.crt" && -s "$cert_dir/ca.key" \
    && -s "$cert_dir/mailpit.crt" && -s "$cert_dir/mailpit.key" ]]; then
  echo "Mailpit development certificates already exist in $cert_dir"
  exit 0
fi

for file in ca.crt ca.key mailpit.crt mailpit.key; do
  if [[ -e "$cert_dir/$file" ]]; then
    echo "Incomplete Mailpit certificate set in $cert_dir; resolve it before regenerating." >&2
    exit 1
  fi
done

umask 077

openssl req -x509 -newkey rsa:4096 -sha256 -days 3650 -nodes \
  -keyout "$cert_dir/ca.key" \
  -out "$cert_dir/ca.crt" \
  -subj "/CN=PlayVia Dev Mailpit CA" \
  -addext "basicConstraints=critical,CA:TRUE" \
  -addext "keyUsage=critical,keyCertSign,cRLSign"

openssl req -new -newkey rsa:2048 -nodes \
  -keyout "$cert_dir/mailpit.key" \
  -out "$cert_dir/mailpit.csr" \
  -subj "/CN=mailpit"

printf '%s\n' \
  'basicConstraints=critical,CA:FALSE' \
  'keyUsage=critical,digitalSignature,keyEncipherment' \
  'extendedKeyUsage=serverAuth' \
  'subjectAltName=DNS:mailpit' > "$cert_dir/mailpit.ext"

openssl x509 -req -in "$cert_dir/mailpit.csr" \
  -CA "$cert_dir/ca.crt" \
  -CAkey "$cert_dir/ca.key" \
  -CAcreateserial \
  -out "$cert_dir/mailpit.crt" \
  -days 825 \
  -sha256 \
  -extfile "$cert_dir/mailpit.ext"

echo "Generated Mailpit development certificates in $cert_dir"
