#!/usr/bin/env bash
set -euo pipefail

runtimes=(win-x64 win-arm64 linux-x64 linux-arm64 osx-x64 osx-arm64)
archive_formats=(zip zip tar.gz tar.gz tar.gz tar.gz)
signing_key="${JIAOWU_PACKAGE_SIGNING_KEY:-}"

usage() {
  cat >&2 <<'EOF'
Usage: publish-platform-packages.sh <version> [output-dir]
       publish-platform-packages.sh build <version> <runtime> <output-dir>
       publish-platform-packages.sh finalize <version> <output-dir>
EOF
}

archive_format_for_runtime() {
  local candidate="$1"
  local index
  for index in "${!runtimes[@]}"; do
    if [[ "${runtimes[$index]}" == "$candidate" ]]; then
      printf '%s\n' "${archive_formats[$index]}"
      return 0
    fi
  done
  return 1
}

require_signing_key() {
  if [[ -z "$signing_key" || ! -f "$signing_key" ]]; then
    echo "Set JIAOWU_PACKAGE_SIGNING_KEY to the offline-protected PEM private key used to sign releases." >&2
    exit 2
  fi
  if ! command -v openssl >/dev/null 2>&1; then
    echo "OpenSSL is required to sign release packages." >&2
    exit 2
  fi
  signing_key="$(realpath "$signing_key")"
}

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repository_root="$(cd "$script_dir/.." && pwd)"
project="$repository_root/src/Jiaowu.Api/Jiaowu.Api.csproj"

mode="all"
case "${1:-}" in
  build)
    if [[ $# -ne 4 ]]; then
      usage
      exit 2
    fi
    mode="build"
    version="$2"
    runtime="$3"
    output_dir="$4"
    archive_format="$(archive_format_for_runtime "$runtime")" || {
      echo "Unknown runtime: $runtime" >&2
      exit 2
    }
    ;;
  finalize)
    if [[ $# -ne 3 ]]; then
      usage
      exit 2
    fi
    mode="finalize"
    version="$2"
    output_dir="$3"
    ;;
  *)
    if [[ $# -lt 1 || $# -gt 2 ]]; then
      usage
      exit 2
    fi
    version="$1"
    output_dir="${2:-artifacts/packages}"
    ;;
esac

prepare_empty_output_dir() {
  mkdir -p "$output_dir"
  output_dir="$(cd "$output_dir" && pwd)"
  if find "$output_dir" -mindepth 1 -maxdepth 1 -print -quit | grep -q .; then
    echo "Output directory must be empty: $output_dir" >&2
    exit 2
  fi
}

temporary_root=""
build_package() {
  local runtime="$1"
  local archive_format="$2"
  local package_name="jiaowu-${version}-${runtime}"
  local package_root="$temporary_root/$package_name"

  dotnet publish "$project" \
    --configuration Release \
    --runtime "$runtime" \
    --self-contained false \
    --output "$package_root" \
    -p:BuildFrontendOnPublish=false \
    -p:Version="$version" \
    -p:DebugSymbols=false \
    -p:DebugType=None \
    -p:PublishReadyToRun=false

  cp "$repository_root/.env.example" "$package_root/.env.example"
  cp "$repository_root/README.md" "$package_root/README.md"

  case "$archive_format" in
    zip)
      (
        cd "$temporary_root"
        zip -q -r "$output_dir/$package_name.zip" "$package_name"
      )
      ;;
    tar.gz)
      tar -C "$temporary_root" -czf "$output_dir/$package_name.tar.gz" "$package_name"
      ;;
    *)
      echo "Unsupported archive format: $archive_format" >&2
      exit 2
      ;;
  esac

  rm -rf "$package_root"
}

finalize_packages() {
  local expected_packages=()
  local index package_name
  for index in "${!runtimes[@]}"; do
    package_name="jiaowu-${version}-${runtimes[$index]}.${archive_formats[$index]}"
    if [[ ! -f "$output_dir/$package_name" ]]; then
      echo "Missing platform package: $output_dir/$package_name" >&2
      exit 2
    fi
    expected_packages+=("$package_name")
  done

  (
    cd "$output_dir"
    printf '%s\n' "${expected_packages[@]}" |
      sort |
      xargs sha256sum > SHA256SUMS
    openssl dgst -sha256 -sign "$signing_key" \
      -out SHA256SUMS.sig SHA256SUMS
  )

  cp "$script_dir/verify-platform-packages.sh" "$output_dir/verify-platform-packages.sh"
  cp "$script_dir/Verify-PlatformPackages.ps1" "$output_dir/Verify-PlatformPackages.ps1"
}

case "$mode" in
  build)
    prepare_empty_output_dir
    temporary_root="$(mktemp -d)"
    trap 'rm -rf "$temporary_root"' EXIT
    build_package "$runtime" "$archive_format"
    ;;
  finalize)
    require_signing_key
    if [[ ! -d "$output_dir" ]]; then
      echo "Output directory does not exist: $output_dir" >&2
      exit 2
    fi
    output_dir="$(cd "$output_dir" && pwd)"
    finalize_packages
    ;;
  all)
    require_signing_key
    prepare_empty_output_dir
    temporary_root="$(mktemp -d)"
    trap 'rm -rf "$temporary_root"' EXIT
    for index in "${!runtimes[@]}"; do
      build_package "${runtimes[$index]}" "${archive_formats[$index]}"
    done
    finalize_packages
    ;;
esac
