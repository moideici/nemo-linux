#!/usr/bin/env bash
# Offline checks for the Omarchy/Arch packaging files. No makepkg or network access is required.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"

fail() {
  echo "packaging check failed: $*" >&2
  exit 1
}

for file in packaging/PKGBUILD packaging/nemo-linux.desktop packaging/nemo-linux.sh scripts/install-linux.sh scripts/uninstall-linux.sh scripts/update-linux.sh scripts/make-release-manifest.sh scripts/smoke-update-linux.sh; do
  [[ -f "$file" ]] || fail "missing $file"
done

bash -n packaging/PKGBUILD
bash -n packaging/nemo-linux.sh
bash -n scripts/install-linux.sh
bash -n scripts/uninstall-linux.sh
bash -n scripts/update-linux.sh
bash -n scripts/make-release-manifest.sh
bash -n scripts/smoke-update-linux.sh

grep -q '^pkgname=nemo-linux-git$' packaging/PKGBUILD || fail "unexpected package name"
grep -q '^arch=.*x86_64' packaging/PKGBUILD || fail "x86_64 must be supported"
grep -q 'dotnet publish src/NemoLinux/NemoLinux.csproj' packaging/PKGBUILD || fail "the package must publish the Linux app"
grep -q '/opt/nemo-linux' packaging/PKGBUILD || fail "the package must install under /opt/nemo-linux"
grep -q '^Exec=/usr/bin/nemo-linux$' packaging/nemo-linux.desktop || fail "the desktop entry must use the installed launcher"
grep -q '^Icon=applications-education$' packaging/nemo-linux.desktop || fail "the desktop entry must use a system icon"
grep -q '^exec /opt/nemo-linux/NemoLinux ' packaging/nemo-linux.sh || fail "the launcher must exec the packaged apphost"

if command -v desktop-file-validate >/dev/null 2>&1; then
  desktop-file-validate packaging/nemo-linux.desktop
fi

echo "Omarchy/Arch packaging files are consistent."
