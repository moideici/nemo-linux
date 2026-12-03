#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <published-linux-folder>" >&2
  exit 2
fi

source_dir="$(realpath "$1")"
app_name="NemoLinux"
source_app="$source_dir/$app_name"
if [[ ! -x "$source_app" ]]; then
  echo "Published apphost not found or not executable: $source_app" >&2
  exit 1
fi

home_dir="$(realpath "$HOME")"
install_root="$home_dir/.local/opt"
destination="$install_root/nemo-linux"
applications="$home_dir/.local/share/applications"
desktop_file="$applications/nemo-linux.desktop"
if [[ -L "$desktop_file" || ( -e "$desktop_file" && ! -f "$desktop_file" ) ]]; then
  echo "Refusing to overwrite an unexpected desktop entry path: $desktop_file" >&2
  exit 1
fi
mkdir -p "$install_root" "$applications"
install_root="$(realpath "$install_root")"
applications="$(realpath "$applications")"
case "$install_root" in "$home_dir"/*) ;; *) echo "Install directory resolves outside your home: $install_root" >&2; exit 1 ;; esac
case "$applications" in "$home_dir"/*) ;; *) echo "Applications directory resolves outside your home: $applications" >&2; exit 1 ;; esac
destination="$install_root/nemo-linux"
desktop_file="$applications/nemo-linux.desktop"
if [[ -L "$desktop_file" || ( -e "$desktop_file" && ! -f "$desktop_file" ) ]]; then
  echo "Refusing to overwrite an unexpected desktop entry path: $desktop_file" >&2
  exit 1
fi

staging="$(mktemp -d "$install_root/.nemo-linux.install.XXXXXX")"
backup=""
cleanup() {
  [[ -z "$staging" || ! -d "$staging" ]] || rm -rf -- "$staging"
}
trap cleanup EXIT
cp -a "$source_dir/." "$staging/"
chmod u+x "$staging/$app_name"

if [[ -e "$destination" || -L "$destination" ]]; then
  if [[ -L "$destination" || ! -d "$destination" ]]; then
    echo "Refusing to replace a non-directory install path: $destination" >&2
    exit 1
  fi
  backup="$install_root/.nemo-linux.previous.$$"
  mv -- "$destination" "$backup"
fi
if ! mv -- "$staging" "$destination"; then
  [[ -z "$backup" ]] || mv -- "$backup" "$destination"
  exit 1
fi
staging=""
[[ -z "$backup" ]] || rm -rf -- "$backup"

desktop_exec="$destination/$app_name"
desktop_exec="${desktop_exec//\\/\\\\}"
desktop_exec="${desktop_exec//\"/\\\"}"
desktop_exec="${desktop_exec//%/%%}"
cat > "$desktop_file" <<EOF
[Desktop Entry]
Type=Application
Name=Nemo Linux
Comment=Planning et révisions Nemo
Exec="$desktop_exec"
Icon=applications-education
Terminal=false
Categories=Education;
StartupNotify=true
EOF
chmod 600 "$desktop_file"
echo "Nemo Linux installed for $USER. Launch it from the Education menu or run: $destination/$app_name"
