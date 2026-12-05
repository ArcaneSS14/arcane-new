<p align="center">
  <img alt="Arcane Station" width="500" height="145" src="https://github.com/user-attachments/assets/082b7cc8-5930-40ff-8bfa-9c2d36f6d1fb" />
</p>

<p align="center">
  Ваш проводник в космический симулятор безумия!<br>
  Основан на идеях <a href="https://github.com/tgstation/tgstation">/tg/station</a> и <a href="https://github.com/shiptest-ss13/Shiptest">Shiptest</a> из Space Station 13.
</p>

<div align="center">

  [![Steam](https://img.shields.io/badge/Steam-Страница-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
  [![Client](https://img.shields.io/badge/Клиент-Скачать-purple?style=for-the-badge)](https://spacestation14.com/about/download/)

</div>


**Arcane Station** — это форк [Trauma Station](https://github.com/Trauma-Station/Trauma-Station), в свою очередь являющийся форком [WizDen](https://github.com/space-wizards/space-station-14) и [Goob Station](https://github.com/Goob-Station/Goob-Station), который стремится возродить дух классического геймплея Space Station 13, черпая вдохновение из таких проектов, как [/tg/station](https://github.com/tgstation/tgstation) и [Shiptest](https://github.com/shiptest-ss13/Shiptest).

Ранее проект являлся форком русскоязычного репозитория [Orion-Station-14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14), в свою очередь являющийся форком [Goob Station](https://github.com/Goob-Station/Goob-Station).

Мы используем движок — [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox).

<div align="center">

## Активность репозитория

![Активность PR](https://repobeats.axiom.co/api/embed/ed58486270846aa62ad2b577f1e6624a64d464b5.svg "Repobeats")

</div>

<div align="center">

## Контрибуция

</div>

Мы всегда рады помощи в разработке, если вы хотите внести свой вклад, присоединяйтесь к [серверу разработки в Discord](https://discord.gg/T7QnvQ5W7z). Вы можете помочь нам, решая проблемы из [списка открытых проблем](https://github.com/ArcaneSS14/arcane-new/issues) или предлагая свои идеи. Перед первым PR загляните в [CONTRIBUTING.md](https://github.com/ArcaneSS14/arcane-new/blob/master/CONTRIBUTING.md) и [шаблон PR](https://github.com/ArcaneSS14/arcane-new/blob/master/.github/PULL_REQUEST_TEMPLATE.md).

<div align="center">

## Сборка

</div>

### Требования

- [Git](https://git-scm.com/downloads).
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). В [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json) указана базовая версия `10.0.100` и разрешено использовать более новые версии SDK в той же линейке .NET 10.

### Windows

1. Откройте PowerShell, клонируйте репозиторий с подмодулями и соберите решение:

   ```powershell
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Из папки `arcane-new` запустите сервер. Оставьте этот терминал открытым:

   ```powershell
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. Откройте второй терминал в той же папке и запустите клиент:

   ```powershell
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

### Linux

1. Откройте терминал в графическом сеансе, клонируйте репозиторий с подмодулями и соберите решение:

   ```bash
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Из папки `arcane-new` запустите сервер. Оставьте этот терминал открытым:

   ```bash
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. Откройте второй терминал в той же папке и запустите клиент:

   ```bash
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

Клиент подключится к локальному серверу автоматически. Если сервер ещё не успел запуститься, дождитесь запуска и подключитесь в клиенте вручную по адресу `localhost:1212`.

> Если репозиторий уже клонирован без подмодулей, перед сборкой выполните `git submodule update --init --recursive` из папки `arcane-new`.

<div align="center">

## Лицензия

</div>

All code in this codebase is released under the [AGPL-3.0](LICENSE-AGPLv3.TXT)-or-later license. Check each file’s SPDX header or its accompanying license file for the applicable terms.

Most media assets are licensed under [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) unless stated otherwise. Assets have their license and the copyright in the metadata file. [Example](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

By submitting a pull request or making a commit to the Arcane Station, you agree to the terms of our [Contributor License Agreement](LICENSE-CLA.TXT). This agreement grants us the right to distribute your contributions under any license we choose, while you retain your copyright ownership.

> [!NOTE]
> Some assets are licensed under the non-commercial [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or similar non-commercial licenses and will need to be removed if you wish to use this project commercially.
