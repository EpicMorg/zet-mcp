# <img src="media/zet-mcp.png" width="96" alt=""> AstroZET MCP Server

[Русский](README.ru.md)

An unofficial [MCP](https://modelcontextprotocol.io) server for the astrology program ZET, versions 5 to 9. It lets an AI assistant read and extend ZET databases, compute charts and read the texts of ZET's last calculations. It works with files only: ZET itself is not changed or controlled yet.

**Status:** early. Not yet checked against a running ZET of any version; try it on a test database first.

| Tool | What it does |
|---|---|
| `zet_list_databases` | lists the databases |
| `zet_read_database` | reads and searches records |
| `zet_format_record` | makes a line to paste into a ZET database window; changes nothing |
| `zet_add_record` | adds a record to the end of a database and keeps a copy of the file in `%LOCALAPPDATA%\astrozet-mcp\backups` first |
| `zet_chart_of_record` | chart of a record: planets, houses, aspects |
| `zet_history` | charts saved in ZET's history; press Alt+S in ZET to add the one on the screen |
| `zet_chart_of_history` | chart of a history entry |
| `zet_calculate_chart` | the same for any date and place |
| `zet_list_results`, `zet_read_result` | texts from ZET's `Wrk` and `Reports` folders |

## ZET versions

| | 5 | 6 | 7 | 8 | 9 |
|---|---|---|---|---|---|
| Reading databases | ✓ | ✓ | ✓ | ✓ | ✓ |
| Charts | ✓ | ✓ | ✓ | ✓ | ✓ |
| Reading history | ? | ✓ | ? | ? | ✓ |
| Adding records | ? | ? | ? | ? | ? |
| Texts from `Wrk`, `Reports` | ? | ? | ? | ? | ? |

✓ checked on files of that version; ? should work, not checked yet. Reading was tried on 75,630 records from the databases of ZET 5-9. Charts do not depend on ZET at all.

## Install

Build it (see below) or take a ready `astrozet-mcp.exe`. Start it, connect the running ZET or choose its folder, press "Запустить сервер" and add the server to Claude Code:

    claude mcp add --transport http zet http://127.0.0.1:47810/mcp

For OpenCode, Codex, Gemini CLI, Cursor, VS Code and Claude Desktop the button "Настройки для ИИ-клиента" copies ready settings.

By default the server answers this computer only. The tab "Настройки" has the network adapter and the port; access from the network needs a token, which the program creates itself. The data is not encrypted on the way: open it only in your home network.

The program asks you before it adds a record. This can be switched off on the tab "Главная"; without the window there is no question.

Or without the window, started by the client itself; the second path is the folder with `zet.exe`:

    claude mcp add zet -- C:\Tools\astrozet-mcp.exe "C:\path\to\ZET"

## OpenCode

The tab "OpenCode" sends a message to an assistant working in OpenCode: enter the address of its server and the password, if any, and test the connection. The answer appears in OpenCode itself.

## Check of ZET

The tab "Проверка ZET" looks at what a running ZET shows to other programs: windows, fields, menu and changed files. It reads only. Letters and digits are masked in the report, so it can be sent to the developer; look through it first.

## Good to know

- **Privacy:** whatever the assistant reads, names and birth dates included, goes to the provider of the AI model.
- Settings, the token and the OpenCode password are kept in `%APPDATA%\EpicMorg\AstroZET-MCP` unencrypted. The log in the same folder holds only the names of the tools called.
- Add records while ZET is closed: a running ZET may miss the change or write over it.
- Databases and history are looked for in the ZET folder. If you moved them elsewhere, the server does not see them yet.
- Charts are tropical and geocentric, computed with the Swiss Ephemeris. ZET's settings (orbs, node, house system, sidereal zodiac) are not read, so results can differ from ZET.

## Build

.NET 10 SDK:

    dotnet test --project tests/AstroZetMcp.Tests
    dotnet publish src/AstroZetMcp.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist/win-x64

## Licence

[AGPL-3.0-or-later](LICENSE). Other parts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Icon: <a href="https://www.flaticon.com/free-icons/astro" title="astro icons">Astro icons created by Deaology - Flaticon</a>.
