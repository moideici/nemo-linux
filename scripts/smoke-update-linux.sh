#!/usr/bin/env bash
# Vérifie la bascule de mise à jour par script : succès, puis retour arrière quand la nouvelle version ne démarre pas.
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <published-linux-folder>" >&2
  exit 2
fi

publish="$(realpath "$1")"
test_home="$(mktemp -d "${TMPDIR:-/tmp}/nemo-linux-update-test.XXXXXX")"
cleanup() { rm -rf -- "$test_home"; }
trap cleanup EXIT
export HOME="$test_home"

install="$test_home/.local/opt/nemo-linux"
mkdir -p "$install"
cp -a "$publish/." "$install/"
printf 'ancienne' > "$install/.version-marker"

result="$test_home/update-result.json"
package="$test_home/package"
cp -a "$publish/." "$package"
printf 'nouvelle' > "$package/.version-marker"

bash "$(dirname -- "$0")/update-linux.sh" \
  --package "$package" \
  --install-dir "$install" \
  --result "$result" \
  --version 9.9.9

test "$(cat "$install/.version-marker")" = "nouvelle"
test ! -e "$test_home/.local/opt/.nemo-linux.previous."*
python3 - "$result" <<'PY'
import json, sys
result = json.load(open(sys.argv[1], encoding="utf-8"))
assert result["ok"] is True, result
assert result["version"] == "9.9.9", result
PY

# La nouvelle version ne démarre pas : l'ancienne doit revenir en place.
printf 'ancienne-2' > "$install/.version-marker"
broken="$test_home/broken"
cp -a "$publish/." "$broken"
printf '#!/bin/sh\nexit 1\n' > "$broken/NemoLinux"
chmod u+x "$broken/NemoLinux"
if bash "$(dirname -- "$0")/update-linux.sh" \
  --package "$broken" \
  --install-dir "$install" \
  --result "$result" \
  --version 9.9.10; then
  echo "The update script accepted a version that does not start." >&2
  exit 1
fi

test "$(cat "$install/.version-marker")" = "ancienne-2"
python3 - "$result" <<'PY'
import json, sys
result = json.load(open(sys.argv[1], encoding="utf-8"))
assert result["ok"] is False, result
assert "ancienne" in result["message"].lower(), result
PY

echo "Script update success and rollback smoke tests passed."
