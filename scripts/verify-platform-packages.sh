#!/usr/bin/env bash
set -euo pipefail

package_dir="${1:-.}"
public_key="${2:?Usage: verify-platform-packages.sh <package-dir> <trusted-public-key.pem>}"

if [[ ! -d "$package_dir" ]]; then
  echo "Package directory does not exist: $package_dir" >&2
  exit 2
fi
if [[ ! -f "$public_key" ]]; then
  echo "Trusted public key does not exist: $public_key" >&2
  exit 2
fi
package_dir="$(cd "$package_dir" && pwd)"
public_key="$(realpath "$public_key")"

cd "$package_dir"
openssl dgst -sha256 -verify "$public_key" -signature SHA256SUMS.sig SHA256SUMS
sha256sum --check --strict SHA256SUMS
