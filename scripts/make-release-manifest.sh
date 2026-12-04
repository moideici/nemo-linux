#!/usr/bin/env bash
# Fabrique le manifest.json d'une release Linux à partir du zip publié par la CI.
#
# Usage :
#   scripts/make-release-manifest.sh <nemo-linux.zip> <version> [url-de-téléchargement] [notes] [sortie]
#
# Sans URL, le nom du zip est utilisé : le manifeste et le zip doivent alors être publiés côte à côte.
set -euo pipefail

if [[ $# -lt 2 ]]; then
  sed -n '2,8p' "$0" >&2
  exit 2
fi

zip="$1"
version="$2"
download="${3:-$(basename "$zip")}"
notes="${4:-}"
output="${5:-manifest.json}"

[[ -f "$zip" ]] || { echo "zip introuvable : $zip" >&2; exit 1; }
[[ "$version" =~ ^[0-9]{1,6}(\.[0-9]{1,6}){1,3}$ ]] || { echo "version invalide : $version" >&2; exit 1; }

sha="$(sha256sum "$zip" | cut -d' ' -f1)"
size="$(stat -c%s "$zip")"

python3 - "$version" "$download" "$sha" "$size" "$notes" "$output" <<'PY'
import json
import sys

version, download, sha, size, notes, output = sys.argv[1:7]
manifest = {
    "version": version,
    "download": download,
    "sha256": sha,
    "size": int(size),
    "notes": notes,
}
with open(output, "w", encoding="utf-8") as handle:
    json.dump(manifest, handle, ensure_ascii=False, indent=2)
    handle.write("\n")
PY

echo "Manifeste écrit dans $output (version $version, $size octets)."
