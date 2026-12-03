#!/usr/bin/env bash
set -euo pipefail

purge_data=false
if [[ $# -gt 1 || ( $# -eq 1 && "$1" != "--purge-data" ) ]]; then
  echo "Usage: $0 [--purge-data]" >&2
  exit 2
fi
[[ $# -eq 0 ]] || purge_data=true

home_dir="$(realpath "$HOME")"
if [[ "$home_dir" == "/" ]]; then
  echo "Refusing to uninstall from a root home directory." >&2
  exit 1
fi

safe_remove() {
  local target="$1" parent resolved
  parent="$(realpath -m -- "$(dirname -- "$target")")"
  case "$parent" in
    "$home_dir"/*) ;;
    *) echo "Refusing to remove a path outside your home: $parent" >&2; exit 1 ;;
  esac
  if [[ -L "$target" ]]; then
    rm -f -- "$target"
    return
  fi
  resolved="$parent/$(basename -- "$target")"
  rm -rf -- "$resolved"
}
safe_remove "$home_dir/.local/opt/nemo-linux"
safe_remove "$home_dir/.local/share/applications/nemo-linux.desktop"
safe_remove "$home_dir/.config/autostart/nemo-linux.desktop"
if [[ "$purge_data" == true ]]; then
  safe_remove "$home_dir/.config/nemo-linux"
  safe_remove "$home_dir/.local/share/nemo-linux"
  safe_remove "$home_dir/.local/state/nemo-linux"
  echo "Nemo Linux and its local files were removed. Secret Service items remain in your keyring."
else
  echo "Nemo Linux removed. Settings, account secrets and study state were kept."
fi
