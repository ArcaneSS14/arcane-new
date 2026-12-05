<p align="center">
  <img alt="Space Station 14" width="500" src="https://github.com/user-attachments/assets/082b7cc8-5930-40ff-8bfa-9c2d36f6d1fb">
</p>

<p align="center">
  Ваш проводник в космический симулятор безумия!<br>
  Вдохновлён <a href="https://github.com/tgstation/tgstation">/tg/station</a> и <a href="https://github.com/shiptest-ss13/Shiptest">Shiptest</a> из Space Station 13.
</p>

<p align="center">
  <a href="https://spacestation14.com/about/download/">Скачать клиент SS14</a> ·
  <a href="https://store.steampowered.com/app/1255460/Space_Station_14/">Страница в Steam</a> ·
  <a href="https://discord.gg/T7QnvQ5W7z">Discord Arcane (18+)</a>
</p>

**Arcane Station** — русскоязычный форк [Trauma Station](https://github.com/Trauma-Station/Trauma-Station). Ранее проект развивался на базе [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14). Сейчас используется движок [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox), подключённый как подмодуль `RobustToolbox`.

Основной репозиторий: [ArcaneSS14/arcane-new](https://github.com/ArcaneSS14/arcane-new).

## Как помочь

Перед первым PR прочитайте [CONTRIBUTING.md](https://github.com/ArcaneSS14/arcane-new/blob/master/CONTRIBUTING.md). Об ошибках и идеях можно написать в [Issues](https://github.com/ArcaneSS14/arcane-new/issues). Изменения отправляйте в [Pull requests](https://github.com/ArcaneSS14/arcane-new/pulls), заполняя [шаблон PR](https://github.com/ArcaneSS14/arcane-new/blob/master/.github/PULL_REQUEST_TEMPLATE.md). Сборки и тесты видны в [GitHub Actions](https://github.com/ArcaneSS14/arcane-new/actions).

## Сборка

Понадобятся Git и [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Поддерживаемая версия SDK указана в [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json).

Клонируйте репозиторий с подмодулями и соберите решение в конфигурации `Tools`:

```bash
git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
cd arcane-new
dotnet build SpaceStation14.slnx -c Tools
```

Если репозиторий уже клонирован без подмодулей, перед сборкой выполните `git submodule update --init --recursive`.

Запустите сервер из корня репозитория:

```bash
dotnet run --project Content.Server/Content.Server.csproj -c Tools
```

В другом терминале запустите клиент и подключитесь к `localhost:1212`:

```bash
dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

## Лицензия

- **Код:** [AGPL-3.0](LICENSE-AGPLv3.TXT), [MIT](LICENSE-MIT.TXT) и указания SPDX в конкретных файлах.
- **Ассеты:** лицензия и авторство указаны в метаданных или сопутствующих файлах лицензии. Для отдельных материалов действуют некоммерческие ограничения.
- **Вклад в проект:** [Contributor License Agreement](LICENSE-CLA.TXT).
