<div align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/readme/hero-dark.svg">
    <img src="docs/readme/hero-light.svg" alt="Arcane Station — русскоязычный форк Space Station 14" width="100%">
  </picture>
</div>

<p align="center">
  <a href="https://github.com/ArcaneSS14/arcane-new"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/readme/source-dark.svg"><img src="docs/readme/source-light.svg" alt="Исходный код ArcaneSS14/arcane-new" width="48%"></picture></a>
  <a href="https://spacestation14.com/about/download/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/readme/client-dark.svg"><img src="docs/readme/client-light.svg" alt="Официальные сборки клиента Space Station 14" width="48%"></picture></a>
</p>

<p align="center">
  <a href="https://discord.gg/T7QnvQ5W7z">Discord Arcane (18+)</a>
  · <a href="https://github.com/ArcaneSS14/arcane-new/issues">Ошибки и предложения</a>
  · <a href="https://github.com/ArcaneSS14/arcane-new/pulls">Pull requests</a>
  · <a href="https://github.com/ArcaneSS14/arcane-new/actions">GitHub Actions</a>
</p>

## О проекте

**Arcane Station** — русскоязычная сборка [Space Station 14](https://spacestation14.com/) на базе [Trauma Station](https://github.com/Trauma-Station/Trauma-Station). На космической станции игроки берут на себя разные роли, поддерживают работу отделов и вместе разбираются с тем, что пошло не по плану.

Текущая ветка разработки следует за Trauma Station и использует движок [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox), закреплённый как подмодуль `RobustToolbox`. Раньше Arcane развивался на базе [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14). Среди источников вдохновения — [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest) из Space Station 13.

## Игрокам

- [Сборки клиента Space Station 14](https://spacestation14.com/about/download/) — официальный лаунчер и загрузки проекта SS14.
- [Space Station 14 в Steam](https://store.steampowered.com/app/1255460/Space_Station_14/) — страница игры.
- [Discord Arcane (18+)](https://discord.gg/T7QnvQ5W7z) — сообщество проекта.

## Локальная сборка

Понадобятся **Git** и [SDK .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). Версия SDK и правило выбора совместимой версии заданы в [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json).

Клонируйте основной репозиторий вместе с подмодулями и соберите решение в конфигурации `Tools`:

```bash
git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
cd arcane-new
dotnet build SpaceStation14.slnx -c Tools
```

Если клонировали репозиторий без подмодулей, перед сборкой выполните `git submodule update --init --recursive`.

В первом терминале запустите сервер:

```bash
dotnet run --project Content.Server/Content.Server.csproj -c Tools
```

Во втором терминале запустите клиент и подключитесь к локальному серверу:

```bash
dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

Команды запускайте из корня репозитория.

## Как помочь

Перед первым PR загляните в [CONTRIBUTING.md](https://github.com/ArcaneSS14/arcane-new/blob/master/CONTRIBUTING.md). Об ошибках и идеях можно написать в [Issues](https://github.com/ArcaneSS14/arcane-new/issues). Изменения отправляйте в [основной репозиторий](https://github.com/ArcaneSS14/arcane-new/pulls), заполняя его [шаблон PR](https://github.com/ArcaneSS14/arcane-new/blob/master/.github/PULL_REQUEST_TEMPLATE.md).

## Лицензии

- **Код:** см. [AGPL-3.0](LICENSE-AGPLv3.TXT), [MIT](LICENSE-MIT.TXT) и указания SPDX в конкретных файлах.
- **Ассеты:** лицензии и авторство указаны в метаданных или сопутствующих файлах лицензии. У отдельных материалов есть некоммерческие ограничения.
- **Вклад в проект:** см. [Contributor License Agreement](LICENSE-CLA.TXT).
