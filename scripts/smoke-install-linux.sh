#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <published-linux-folder>" >&2
  exit 2
fi

test_home="$(mktemp -d "${TMPDIR:-/tmp}/nemo-linux-install-test.XXXXXX")"
cleanup() { rm -rf -- "$test_home"; }
trap cleanup EXIT
export HOME="$test_home"

bash "$(dirname -- "$0")/install-linux.sh" "$1"
installed="$test_home/.local/opt/nemo-linux"
desktop_file="$test_home/.local/share/applications/nemo-linux.desktop"
test -x "$installed/NemoLinux"
test -f "$desktop_file"
grep -Fq "Exec=\"$installed/NemoLinux\"" "$desktop_file"

mkdir -p "$test_home/.config/nemo-linux" "$test_home/.local/state/nemo-linux"
printf 'keep' > "$test_home/.config/nemo-linux/settings.json"
bash "$(dirname -- "$0")/uninstall-linux.sh"
test ! -e "$installed"
test ! -e "$desktop_file"
test -f "$test_home/.config/nemo-linux/settings.json"

bash "$(dirname -- "$0")/install-linux.sh" "$1"
bash "$(dirname -- "$0")/uninstall-linux.sh" --purge-data
test ! -e "$test_home/.config/nemo-linux"
test ! -e "$test_home/.local/share/nemo-linux"
test ! -e "$test_home/.local/state/nemo-linux"
echo "Current-user install, retained-data uninstall, and purge smoke tests passed."
