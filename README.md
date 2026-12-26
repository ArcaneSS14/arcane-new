<p align="center">
  <img alt="Arcane Station" width="500" height="145" src="https://github.com/user-attachments/assets/082b7cc8-5930-40ff-8bfa-9c2d36f6d1fb" />
</p>

<p align="center">
  Ваш проводник в космический симулятор безумия!<br>
  Основан на идеях <a href="https://github.com/tgstation/tgstation">/tg/station</a> и <a href="https://github.com/shiptest-ss13/Shiptest">Shiptest</a> из Space Station 13.
</p>

<div align="center">

[![Steam](https://img.shields.io/badge/Steam-Store-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
[![Скачать клиент](https://img.shields.io/badge/Client-Download-purple?style=for-the-badge)](https://spacestation14.com/about/download/)
[![EN: English README](https://img.shields.io/badge/LANGUAGE-EN-1a7f37?style=for-the-badge&labelColor=555555)](./README-EN.md)

[Discord](https://discord.gg/T7QnvQ5W7z) · [Репозиторий](https://github.com/ArcaneSS14/arcane-new) · [Лицензия](./LICENSE-AGPLv3.TXT)

</div>

## О проекте

**Arcane Station** — форк [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) на движке [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox). В основе проекта лежат [Space Station 14](https://github.com/space-wizards/space-station-14) и [Goob Station](https://github.com/Goob-Station/Goob-Station). Arcane вырос из русскоязычного [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) и вдохновлён [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest).

<div align="center">

## Сборка и запуск

</div>

### Требования

- [Git](https://git-scm.com/downloads).
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) версии 10.0.100 или новее в линейке 10.0, как указано в [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json).

После установки проверьте, что терминал видит Git и SDK: `git --version` и `dotnet --list-sdks`.

> [!TIP]
> Для локального запуска используйте конфигурацию `Tools`, как в командах ниже. `Debug` пригодится для отладки, а `Release` включает оптимизации. Если меняете конфигурацию, укажите её и при сборке, и при запуске обоих проектов.

### Windows

Откройте PowerShell. Если установили Git или SDK только что, откройте новое окно, чтобы обновился `PATH`.

> **1. Клонируйте Arcane Station.** Выполните команду в папке, где хотите сохранить исходники.

```powershell
git clone https://github.com/ArcaneSS14/arcane-new.git
```

> **2. Загрузите движок.** Перейдите в папку проекта и инициализируйте подмодули, включая QuietToolbox.

```powershell
cd arcane-new
git submodule update --init --recursive
```

> **3. Соберите проект.** Первый запуск команды также скачает зависимости NuGet.

```powershell
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Запустите сервер.** Оставьте терминал открытым и дождитесь завершения запуска.

```powershell
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Запустите клиент.** Откройте второй терминал в папке `arcane-new`. Команда запустит клиент и подключит его к локальному серверу.

```powershell
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

### Linux / macOS

**Linux:** установите SDK по [инструкции для своего дистрибутива](https://learn.microsoft.com/en-us/dotnet/core/install/linux). Для клиента откройте терминал в графическом сеансе.

**macOS:** установите [SDK для macOS](https://learn.microsoft.com/en-us/dotnet/core/install/macos): Arm64 для Apple Silicon или x64 для Intel. Если при запуске `git` система предлагает установить инструменты командной строки Apple, установите их и снова откройте Terminal.

> **1. Клонируйте Arcane Station.** Выполните команду в папке, где хотите сохранить исходники.

```bash
git clone https://github.com/ArcaneSS14/arcane-new.git
```

> **2. Загрузите движок.** Перейдите в папку проекта и инициализируйте подмодули, включая QuietToolbox.

```bash
cd arcane-new
git submodule update --init --recursive
```

> **3. Соберите проект.** Первый запуск команды также скачает зависимости NuGet.

```bash
dotnet build SpaceStation14.slnx -c Tools
```

> **4. Запустите сервер.** Оставьте терминал открытым и дождитесь завершения запуска.

```bash
dotnet run --project Content.Trauma.Server/Content.Trauma.Server.csproj -c Tools
```

> **5. Запустите клиент.** Откройте второй терминал в папке `arcane-new`. Команда запустит клиент и подключит его к локальному серверу.

```bash
dotnet run --project Content.Trauma.Client/Content.Trauma.Client.csproj -c Tools -- --connect --connect-address localhost:1212
```

Если клиент открылся, но не подключился, дождитесь запуска сервера и подключитесь вручную к `localhost:1212`. Если исходники уже скачаны, повторно клонировать репозиторий не нужно: начните со второго шага.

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
