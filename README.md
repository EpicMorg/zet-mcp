# <img src="media/zet-mcp.png" width="96" alt=""> AstroZET MCP Server

[Русский](README.ru.md)

An unofficial [MCP](https://modelcontextprotocol.io) server for the astrology program ZET 9. It lets an AI assistant read and extend ZET databases, compute charts and read the texts of ZET's last calculations. It works with files only: ZET itself is not changed or controlled yet.

**Status:** early. Not yet checked against a running ZET 9; try it on a test database first.

| Tool | What it does |
|---|---|
| `zet_list_databases` | lists the databases |
| `zet_read_database` | reads and searches records |
| `zet_format_record` | makes a line to paste into a ZET database window; changes nothing |
| `zet_add_record` | adds a record to the end of a database and keeps a copy of the file in `%LOCALAPPDATA%\zet9-mcp\backups` first |
| `zet_chart_of_record` | chart of a record: planets, houses, aspects |
| `zet_history` | charts saved in ZET's history; press Alt+S in ZET to add the one on the screen |
| `zet_chart_of_history` | chart of a history entry |
| `zet_calculate_chart` | the same for any date and place |
| `zet_list_results`, `zet_read_result` | texts from ZET's `Wrk` and `Reports` folders |

## Install

Build it (see below) or take a ready `zet9-mcp.exe`. Start it, connect the running ZET or choose its folder, press "Запустить сервер" and add the server to Claude Code:

    claude mcp add --transport http zet9 http://127.0.0.1:47810/mcp

It answers this computer only. Or without the window, started by the client itself; the second path is the folder with `zet.exe`:

    claude mcp add zet9 -- C:\Tools\zet9-mcp.exe "C:\path\to\ZET 9"

## Check of ZET

The tab "Проверка ZET" looks at what a running ZET shows to other programs: windows, fields, menu and changed files. It reads only. Letters and digits are masked in the report, so it can be sent to the developer; look through it first.

## Good to know

- **Privacy:** whatever the assistant reads, names and birth dates included, goes to the provider of the AI model.
- Add records while ZET is closed: a running ZET may miss the change or write over it.
- Databases and history are looked for in the ZET folder. If you moved them elsewhere, the server does not see them yet.
- Charts are tropical and geocentric, computed with the Swiss Ephemeris. ZET's settings (orbs, node, house system, sidereal zodiac) are not read, so results can differ from ZET.

## Build

.NET 10 SDK:

    dotnet test --project tests/Zet9Mcp.Tests
    dotnet publish src/Zet9Mcp.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist/win-x64

## Licence

[AGPL-3.0-or-later](LICENSE). Other parts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Icon: <a href="https://www.flaticon.com/free-icons/astro" title="astro icons">Astro icons created by Deaology - Flaticon</a>.
