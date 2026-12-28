#!/usr/bin/env bash
# Construit le paquet de Nemo pour Linux Mint. Demande le SDK .NET 9.
# Usage : scripts/construire-deb.sh   → dist/nemo-revision_<version>_amd64.deb
set -euo pipefail
cd "$(dirname "$0")/.."

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' src/NemoRevision/NemoRevision.csproj)
racine=$(mktemp -d)
trap 'rm -rf "$racine"' EXIT
chmod 755 "$racine"

# Autonome : pas besoin d'installer .NET sur le PC.
dotnet publish src/NemoRevision -c Release -r linux-x64 --self-contained -p:DebugType=none -o "$racine/usr/lib/nemo-revision"
mkdir -p "$racine/usr/bin"
ln -s ../lib/nemo-revision/nemo-revision "$racine/usr/bin/nemo-revision"
install -Dm644 -t "$racine/usr/share/applications" linux/nemo-revision.desktop
for icone in linux/icones/*.png; do
    taille=$(basename "$icone" .png)
    install -Dm644 "$icone" "$racine/usr/share/icons/hicolor/${taille}x$taille/apps/nemo-revision.png"
done

mkdir -p "$racine/DEBIAN"
cat > "$racine/DEBIAN/control" <<FIN
Package: nemo-revision
Version: $version
Architecture: amd64
Maintainer: moideici
Section: education
Priority: optional
Depends: libc6, libgcc-s1, libstdc++6, libfontconfig1, libx11-6, libice6, libsm6, libgtk-3-0 | libgtk-3-0t64, libwebkit2gtk-4.1-0, libicu78 | libicu76 | libicu74, libnotify-bin
Description: Séances de révision Nemo à l'heure prévue
 Lit ton planning et ouvre ta séance, avec ou sans blocage du PC.
FIN

mkdir -p dist
dpkg-deb --root-owner-group --build "$racine" "dist/nemo-revision_${version}_amd64.deb"

# Le service de blocage des sites : à part, car il tourne avec les droits administrateur.
blocage=$(mktemp -d)
trap 'rm -rf "$racine" "$blocage"' EXIT
chmod 755 "$blocage"
install -Dm644 -t "$blocage/usr/lib/systemd/system" linux/blocage/nemo-revision-blocage.service
install -Dm755 -t "$blocage/DEBIAN" linux/blocage/postinst linux/blocage/prerm
cat > "$blocage/DEBIAN/control" <<FIN
Package: nemo-revision-blocage
Version: $version
Architecture: all
Maintainer: moideici
Section: education
Priority: optional
Depends: nemo-revision (= $version)
Description: Blocage des sites pendant le mode concentration de Nemo
 Installe un service administrateur qui écrit la liste des sites bloqués dans /etc/hosts.
FIN
dpkg-deb --root-owner-group --build "$blocage" "dist/nemo-revision-blocage_${version}_all.deb"
