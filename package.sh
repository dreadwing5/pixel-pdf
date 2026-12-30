#!/bin/bash
# Builds the program into a package for Ubuntu 24.04 and later: dist/pixel-pdf_<version>_amd64.deb
set -euo pipefail

id=dev.dreadwing5.PixelPdf
here=$(cd "$(dirname "$0")" && pwd)
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$here/Directory.Build.props")
package=$here/dist/pixel-pdf_${version}_amd64.deb
nuget=${NUGET_PACKAGES:-$HOME/.nuget/packages}
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT

program=$root/usr/lib/pixel-pdf
docs=$root/usr/share/doc/pixel-pdf
dotnet publish "$here/src/PixelPdf" -c Release -o "$program" --nologo -v quiet
rm -f "$program"/*.dbg

install -Dm644 "$here/install/$id.desktop" "$root/usr/share/applications/$id.desktop"
install -Dm644 "$here/install/$id.svg" "$root/usr/share/icons/hicolor/scalable/apps/$id.svg"
install -Dm644 "$here/install/copyright" "$docs/copyright"
install -Dm644 "$here/LICENSE" "$docs/licences/pixel-pdf.txt"
install -Dm644 -t "$docs/licences" "$here"/install/licences/*.txt
mkdir -p "$root/usr/bin" "$root/DEBIAN" "$here/dist"
ln -s ../lib/pixel-pdf/pixel-pdf "$root/usr/bin/pixel-pdf"

# NOTE: these licences ask for their text to go with the program. Where a download does not hold it, it is in install/licences. The project knows which of the downloaded versions it uses.
for part in rapidocrnet skiasharp skiasharp.nativeassets.linux.nodependencies microsoft.ml.onnxruntime clipper2; do
    used=$(sed -n "s|^ *\"$part/\([^\"]*\)\": {\$|\1|Ip" "$here/src/PixelPdf/obj/project.assets.json" | head -1)
    find "$nuget/$part/$used" -maxdepth 1 -iregex '.*/\(licen[sc]e\|third-?party-?notices\).*' | while read -r file; do
        install -Dm644 "$file" "$docs/licences/$part-$(basename "$file")"
    done
done

chmod -R u=rwX,go=rX "$root"
find "$root/usr" -type f ! -name pixel-pdf -exec chmod 644 {} +
cat > "$root/DEBIAN/control" <<CONTROL
Package: pixel-pdf
Version: $version
Architecture: amd64
Maintainer: dreadwing5 <dreadwing5@users.noreply.github.com>
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: libc6 (>= 2.38), libstdc++6, libgcc-s1, libgtk-4-1 (>= 4.14), libadwaita-1-0 (>= 1.5), libfontconfig1
Recommends: openssh-client, libssl3t64 | libssl3
Section: text
Priority: optional
Homepage: https://github.com/dreadwing5/pixel-pdf
Description: PDF reader that annotates, tracks reading and answers questions
 Reads, annotates and fills in PDFs, recognises the words on scanned pages,
 shows how much of a book was really read, and asks an AI of your choice.
CONTROL
dpkg-deb --build --root-owner-group -Zxz "$root" "$package" > /dev/null
echo "$package: $(du -h "$package" | cut -f1)"
