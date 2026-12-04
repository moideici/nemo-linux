#!/usr/bin/env bash
# Remplace une installation utilisateur de Nemo Linux par un paquet déjà téléchargé et vérifié.
# Garde l'ancienne version, lance la nouvelle avec --self-check, et remet l'ancienne si elle ne démarre pas.
#
# Usage:
#   update-linux.sh --package <dossier-publié> --install-dir <dossier-installé> [options]
#
# Options:
#   --wait-pid <pid>     attend la fin de l'application avant de basculer (30 s, puis SIGTERM)
#   --relaunch           relance Nemo après une mise à jour réussie
#   --result <fichier>   écrit le résultat JSON (ok, version, message)
#   --version <version>  version installée, recopiée dans le résultat
#   --allow-system       autorise un dossier hors du HOME (root uniquement)
set -euo pipefail

package=""
install_dir=""
wait_pid=""
relaunch=0
result=""
version=""
allow_system=0

fail() {
  echo "update-linux: $*" >&2
  exit 1
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --package) package="${2:-}"; shift 2 ;;
    --install-dir) install_dir="${2:-}"; shift 2 ;;
    --wait-pid) wait_pid="${2:-}"; shift 2 ;;
    --result) result="${2:-}"; shift 2 ;;
    --version) version="${2:-}"; shift 2 ;;
    --relaunch) relaunch=1; shift ;;
    --allow-system) allow_system=1; shift ;;
    -h|--help) sed -n '2,20p' "$0"; exit 0 ;;
    *) fail "option inconnue : $1" ;;
  esac
done

[[ -n "$package" ]] || fail "--package est obligatoire"
[[ -n "$install_dir" ]] || fail "--install-dir est obligatoire"
[[ -d "$package" ]] || fail "paquet introuvable : $package"
[[ -x "$package/NemoLinux" ]] || fail "apphost absent ou non exécutable : $package/NemoLinux"

package="$(realpath "$package")"
install_dir="$(realpath -m "$install_dir")"
home_dir="$(realpath "$HOME")"
if [[ "$install_dir" != "$home_dir"/* ]]; then
  [[ "$allow_system" -eq 1 && "$(id -u)" -eq 0 ]] || fail "dossier d'installation hors du HOME : $install_dir"
fi
[[ "$install_dir" != "/" && "$install_dir" != "$home_dir" ]] || fail "dossier d'installation refusé : $install_dir"
[[ -d "$install_dir" ]] || fail "installation introuvable : $install_dir"

write_result() {
  local ok="$1" message="$2"
  [[ -n "$result" ]] || return 0
  mkdir -p "$(dirname "$result")"
  printf '{"ok":%s,"version":"%s","message":"%s"}\n' "$ok" "$version" "$message" > "$result"
}

wait_for_pid() {
  [[ -n "$wait_pid" ]] || return 0
  local tries=60
  while kill -0 "$wait_pid" 2>/dev/null; do
    tries=$((tries - 1))
    if [[ "$tries" -le 0 ]]; then
      kill -TERM "$wait_pid" 2>/dev/null || true
      sleep 3
      kill -KILL "$wait_pid" 2>/dev/null || true
      break
    fi
    sleep 0.5
  done
}

parent="$(dirname "$install_dir")"
mkdir -p "$parent"
staging="$(mktemp -d "$parent/.nemo-linux.update.XXXXXX")"
backup="$parent/.nemo-linux.previous.$$"
cleanup() {
  [[ -z "$staging" || ! -d "$staging" ]] || rm -rf -- "$staging"
}
trap cleanup EXIT

cp -a "$package/." "$staging/"
chmod u+x "$staging/NemoLinux"

wait_for_pid

if ! mv -- "$install_dir" "$backup"; then
  fail "impossible de déplacer l'installation actuelle"
fi
if ! mv -- "$staging" "$install_dir"; then
  mv -- "$backup" "$install_dir" || true
  fail "impossible d'installer la nouvelle version"
fi
staging=""

if command -v timeout >/dev/null 2>&1; then
  if ! timeout 25 "$install_dir/NemoLinux" --self-check >/dev/null 2>&1; then
    rm -rf -- "$install_dir"
    mv -- "$backup" "$install_dir" || true
    write_result false "La nouvelle version n'a pas démarré : l'ancienne a été remise en place."
    fail "la nouvelle version n'a pas passé --self-check ; ancienne version restaurée"
  fi
else
  if ! "$install_dir/NemoLinux" --self-check >/dev/null 2>&1; then
    rm -rf -- "$install_dir"
    mv -- "$backup" "$install_dir" || true
    write_result false "La nouvelle version n'a pas démarré : l'ancienne a été remise en place."
    fail "la nouvelle version n'a pas passé --self-check ; ancienne version restaurée"
  fi
fi

rm -rf -- "$backup"
write_result true "Nemo a été mis à jour."
echo "Nemo Linux mis à jour dans $install_dir"

if [[ "$relaunch" -eq 1 ]]; then
  if command -v setsid >/dev/null 2>&1; then
    setsid "$install_dir/NemoLinux" >/dev/null 2>&1 &
  else
    nohup "$install_dir/NemoLinux" >/dev/null 2>&1 &
  fi
fi
