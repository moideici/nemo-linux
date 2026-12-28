#!/usr/bin/env bash
# Recopie NemoPc.Core depuis un clone de nemo-pc et note sa version.
# Usage : scripts/synchroniser-coeur.sh ../nemo-pc
set -euo pipefail
source_pc=$(realpath "${1:?usage : $0 <clone de nemo-pc>}")
cd "$(dirname "$0")/.."
git -C "$source_pc" diff --quiet HEAD -- src/NemoPc.Core 2>/dev/null \
    || { echo "nemo-pc a des modifications non enregistrées dans le cœur." >&2; exit 1; }
rm -rf coeur/NemoPc.Core
cp -r "$source_pc/src/NemoPc.Core" coeur/
rm -rf coeur/NemoPc.Core/bin coeur/NemoPc.Core/obj
# La page de Jacob et les rendus (Markdown, maths) qu'elle emprunte à Phiby.
rm -rf coeur/Jacob
cp -r "$source_pc/src/NemoPc/Assets/Jacob" coeur/Jacob
cp -r "$source_pc/src/NemoPc/Assets/Phiby/vendor" coeur/Jacob/vendor
git -C "$source_pc" log -1 --format='%H %cI' > coeur/VERSION-SOURCE
