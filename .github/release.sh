#!/bin/bash
# Makes the archive and the notes of a release: release.sh <folder with the program> <output folder> [tag]
# The version comes from the project; CHANGELOG.md must describe it in English and Russian. A tag must be "v" + version.
set -euo pipefail
package="$(realpath "$1")"; mkdir -p "$2"; out="$(realpath "$2")"; tag="${3:-}"
cd "$(dirname "$0")/.."
version() { sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$1"; }
v="$(version src/AstroZetMcp.App/AstroZetMcp.App.csproj)"
[ "$v" = "$(version src/AstroZetMcp/AstroZetMcp.csproj)" ] || { echo "The two projects have different versions." >&2; exit 1; }
[ -z "$tag" ] || [ "$tag" = "v$v" ] || { echo "The tag is $tag, the program is $v." >&2; exit 1; }
archive="$out/astrozet-mcp-$v-win-x64.zip"
rm -f "$archive"; (cd "$package" && zip -qr "$archive" .)
.github/notes.sh "$v" "$(sha256sum "$archive" | cut -d' ' -f1)" > "$out/notes.md"
echo "$v"
