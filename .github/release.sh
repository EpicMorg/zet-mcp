#!/bin/bash
# Makes the archive and the notes of a release: release.sh <folder with the program> <output folder> [tag]
# The version comes from the project; it needs a section "## <version>" in CHANGELOG.md. A tag must be "v" + version.
set -euo pipefail
package="$(realpath "$1")"; mkdir -p "$2"; out="$(realpath "$2")"; tag="${3:-}"
cd "$(dirname "$0")/.."
version() { sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$1"; }
v="$(version src/AstroZetMcp.App/AstroZetMcp.App.csproj)"
[ "$v" = "$(version src/AstroZetMcp/AstroZetMcp.csproj)" ] || { echo "The two projects have different versions." >&2; exit 1; }
[ -z "$tag" ] || [ "$tag" = "v$v" ] || { echo "The tag is $tag, the program is $v." >&2; exit 1; }
changes="$(awk -v head="## $v" '$0 == head { on = 1; next } /^## / { on = 0 } on' CHANGELOG.md)"
[ -n "${changes//[[:space:]]/}" ] || { echo "CHANGELOG.md has no section \"## $v\"." >&2; exit 1; }
archive="$out/astrozet-mcp-$v-win-x64.zip"
rm -f "$archive"; (cd "$package" && zip -qr "$archive" .)
{
  [[ "$v" != 0.* ]] || printf 'Предварительная версия: начните с пробной базы.\n\n'
  printf '%s\n\n' "$changes"
  printf '**Установка:** распакуйте архив, запустите `astrozet-mcp.exe`, подключите ZET и запустите сервер. Подробности в `README.ru.md`. Файл не подписан, поэтому Windows может показать предупреждение.\n\n'
  printf 'SHA-256 архива: `%s`\n\n' "$(sha256sum "$archive" | cut -d' ' -f1)"
  printf 'Icon: Astro icons created by Deaology - [Flaticon](https://www.flaticon.com/free-icons/astro).\n'
} | sed '/./,$!d' > "$out/notes.md"
echo "$v"
