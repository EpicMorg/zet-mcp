# zet9-mcp

[English](README.md)

Неофициальный [MCP](https://modelcontextprotocol.io)-сервер для астропроцессора ZET 9. С ним ИИ-помощник читает и пополняет базы ZET, строит карты и читает тексты последних расчётов программы. Сервер работает только с файлами: саму ZET он не меняет и не управляет ею.

**Состояние:** ранняя версия. С запущенной ZET 9 ещё не проверена, начните с пробной базы.

| Инструмент | Что делает |
|---|---|
| `zet_list_databases` | список баз |
| `zet_read_database` | чтение и поиск записей |
| `zet_format_record` | строка для вставки в окно базы ZET, ничего не меняет |
| `zet_add_record` | добавляет запись в конец базы, перед этим сохраняет копию в `%LOCALAPPDATA%\zet9-mcp\backups` |
| `zet_chart_of_record` | карта по записи: планеты, дома, аспекты |
| `zet_calculate_chart` | то же для любой даты и места |
| `zet_list_results`, `zet_read_result` | тексты из папок ZET `Wrk` и `Reports` |

## Установка

Соберите программу (см. ниже) или возьмите готовый `zet9-mcp.exe`. Claude Code на Windows; второй путь - папка, где лежит `zet.exe`:

    claude mcp add zet9 -- C:\Tools\zet9-mcp.exe "C:\путь\к\ZET 9"

## Важно знать

- **Личные данные:** всё, что прочитал помощник, включая имена и даты рождения, уходит поставщику модели ИИ.
- Добавляйте записи при закрытой ZET: открытая программа может не увидеть изменения или затереть их.
- Карты тропические и геоцентрические, их считает Swiss Ephemeris. Настройки ZET (орбисы, узел, система домов, сидерический зодиак) не читаются, поэтому результаты могут отличаться.

## Сборка

Нужен .NET 10 SDK:

    dotnet test --project tests/Zet9Mcp.Tests
    dotnet publish src/Zet9Mcp -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o dist/win-x64

## Лицензия

[AGPL-3.0-or-later](LICENSE). Остальные части: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
