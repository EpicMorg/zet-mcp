#!/bin/bash
# Release notes in English and Russian from CHANGELOG.md: notes.sh <version> <SHA-256 of the archive> [name of the exe]
set -euo pipefail
v="$1"; sha="$2"; exe="${3:-astrozet-mcp.exe}"
part() { # the lines of one language in the section of this version
  local text
  text="$(awk -v head="## $v" -v lang="### $1" '/^## / { on = $0 == head; here = 0; next } on && /^### / { here = $0 == lang; next } on && here && NF' "$(dirname "$0")/../CHANGELOG.md")"
  [ -n "$text" ] || { echo "CHANGELOG.md has no part \"### $1\" for $v." >&2; exit 1; }
  printf '%s\n' "$text"
}
english="$(part English)"; russian="$(part Русский)"
early_en=; early_ru=
if [[ "$v" == 0.* ]]; then
  early_en=$'Early version, not yet checked with a real ZET: start with a test database.\n\n'
  early_ru=$'Предварительная версия, с настоящей ZET ещё не проверена: начните с пробной базы.\n\n'
fi
cat <<END
## English

$early_en$english

**Install:** unpack the archive, run \`$exe\`, connect ZET and start the server. Details are in \`README.md\`. The file is not signed, so Windows may show a warning.

## Русский

$early_ru$russian

**Установка:** распакуйте архив, запустите \`$exe\`, подключите ZET и запустите сервер. Подробности в \`README.ru.md\`. Файл не подписан, поэтому Windows может показать предупреждение.

---

SHA-256: \`$sha\`

Icon: Astro icons created by Deaology - [Flaticon](https://www.flaticon.com/free-icons/astro).
END
