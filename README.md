<p align="center">
  <img alt="Arcane Station" width="500" height="145" src="https://github.com/user-attachments/assets/082b7cc8-5930-40ff-8bfa-9c2d36f6d1fb" />
</p>

<p align="center">
  <strong>Русскоязычный форк Space Station 14</strong>
</p>

<div align="center">

[![Steam](https://img.shields.io/badge/Steam-Store-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
[![Скачать клиент](https://img.shields.io/badge/Client-Download-purple?style=for-the-badge)](https://spacestation14.com/about/download/)
[![EN: English README](https://img.shields.io/badge/EN-1f6feb?style=for-the-badge)](./README-EN.md)

[Discord](https://discord.gg/T7QnvQ5W7z) · [Репозиторий](https://github.com/ArcaneSS14/arcane-new) · [Лицензия](./LICENSE-AGPLv3.TXT)

</div>

## О проекте

**Arcane Station** — форк [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) на движке [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox). В основе проекта лежат [Space Station 14](https://github.com/space-wizards/space-station-14) и [Goob Station](https://github.com/Goob-Station/Goob-Station). Arcane вырос из русскоязычного [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) и вдохновлён [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest).

## Быстрый старт

Понадобятся [Git](https://git-scm.com/downloads) и [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (от 10.0.100 в линейке 10.0). См. [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json).

### Windows (PowerShell)

1. Клонируйте репозиторий с подмодулями и соберите проект:

   ```powershell
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Запустите сервер и оставьте терминал открытым:

   ```powershell
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. В другом терминале из папки `arcane-new` запустите клиент:

   ```powershell
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

### Linux

Откройте терминал в графическом сеансе.

1. Клонируйте репозиторий с подмодулями и соберите проект:

   ```bash
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Запустите сервер и оставьте терминал открытым:

   ```bash
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. В другом терминале из папки `arcane-new` запустите клиент:

   ```bash
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

Клиент подключится автоматически. Если сервер ещё запускается, дождитесь его и подключитесь вручную к `localhost:1212`.

> Если репозиторий уже клонирован без подмодулей, перед сборкой выполните `git submodule update --init --recursive` из папки репозитория.

## Как помочь

Обсуждения и идеи в [Discord](https://discord.gg/T7QnvQ5W7z). Задачи на [GitHub](https://github.com/ArcaneSS14/arcane-new/issues). Перед первым PR загляните в [CONTRIBUTING.md](https://github.com/ArcaneSS14/arcane-new/blob/master/CONTRIBUTING.md) и [шаблон PR](https://github.com/ArcaneSS14/arcane-new/blob/master/.github/PULL_REQUEST_TEMPLATE.md).

## Активность репозитория

![Активность PR](https://repobeats.axiom.co/api/embed/ed58486270846aa62ad2b577f1e6624a64d464b5.svg "Repobeats")

<div align="center">

## Лицензия

</div>

Весь код проекта распространяется по лицензии [AGPL-3.0](LICENSE-AGPLv3.TXT) или любой более поздней версии. Для каждого файла вариант двойного лицензирования указан в заголовке по спецификации REUSE или в отдельном файле `.license`. Двойное лицензирование упрощает использование отдельных частей кода в проектах, которые не используют AGPL: они могут взять эти части на условиях альтернативной лицензии.

Большинство медиафайлов распространяется по лицензии [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/), если не указано иное. Лицензия и сведения об авторских правах указаны в файле метаданных ресурса. [Пример](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

Отправляя pull request или делая коммит в Arcane Station, вы соглашаетесь с условиями нашего [лицензионного соглашения с участниками (CLA)](LICENSE-CLA.TXT). Оно даёт нам право распространять ваш вклад под любой выбранной нами лицензией, при этом авторские права остаются у вас.

> [!NOTE]
> Некоторые ресурсы распространяются по некоммерческой лицензии [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) или аналогичным некоммерческим лицензиям. Если вы хотите использовать проект в коммерческих целях, эти ресурсы нужно удалить.
