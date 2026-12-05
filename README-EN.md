<p align="center">
  <img alt="Arcane Station" width="500" height="145" src="https://github.com/user-attachments/assets/082b7cc8-5930-40ff-8bfa-9c2d36f6d1fb" />
</p>

<p align="center">
  <strong>A Russian-language fork of Space Station 14</strong>
</p>

<div align="center">

[![Steam](https://img.shields.io/badge/Steam-Store-blue?style=for-the-badge)](https://store.steampowered.com/app/1255460/Space_Station_14/)
[![Download the client](https://img.shields.io/badge/Client-Download-purple?style=for-the-badge)](https://spacestation14.com/about/download/)
[![RU: Читать по-русски](https://img.shields.io/badge/RU-1f6feb?style=for-the-badge)](./README.md)

[Discord](https://discord.gg/T7QnvQ5W7z) · [Repository](https://github.com/ArcaneSS14/arcane-new) · [License](./LICENSE-AGPLv3.TXT)

</div>

## About

**Arcane Station** is based on [Trauma Station](https://github.com/Trauma-Station/Trauma-Station) and runs on [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox). It builds on [Space Station 14](https://github.com/space-wizards/space-station-14) and [Goob Station](https://github.com/Goob-Station/Goob-Station). Arcane grew out of the Russian-language [Orion Station 14](https://github.com/AtaraxiaSpaceFoundation/Orion-Station-14) and takes inspiration from [/tg/station](https://github.com/tgstation/tgstation) and [Shiptest](https://github.com/shiptest-ss13/Shiptest).

## Quick start

You’ll need [Git](https://git-scm.com/downloads) and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.100 or newer within the 10.0 series). See [`global.json`](https://github.com/ArcaneSS14/arcane-new/blob/master/global.json).

### Windows (PowerShell)

1. Clone the repository with its submodules and build:

   ```powershell
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Start the server and leave that terminal open:

   ```powershell
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. Open another terminal in `arcane-new` and start the client:

   ```powershell
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

### Linux

Open a terminal in a graphical desktop session.

1. Clone the repository with its submodules and build:

   ```bash
   git clone --recurse-submodules https://github.com/ArcaneSS14/arcane-new.git
   cd arcane-new
   dotnet build SpaceStation14.slnx -c Tools
   ```

2. Start the server and leave that terminal open:

   ```bash
   dotnet run --project Content.Server/Content.Server.csproj -c Tools
   ```

3. Open another terminal in `arcane-new` and start the client:

   ```bash
   dotnet run --project Content.Client/Content.Client.csproj -c Tools -- --connect --connect-address localhost:1212
   ```

The client connects automatically. If the server is still starting, wait for it and connect manually to `localhost:1212`.

> If you already cloned the repository without submodules, run `git submodule update --init --recursive` from the repository directory before building.

## Contributing

Discuss ideas on [Discord](https://discord.gg/T7QnvQ5W7z). Find open issues on [GitHub](https://github.com/ArcaneSS14/arcane-new/issues). Before opening a PR, read [CONTRIBUTING.md](https://github.com/ArcaneSS14/arcane-new/blob/master/CONTRIBUTING.md) and [the PR template](https://github.com/ArcaneSS14/arcane-new/blob/master/.github/PULL_REQUEST_TEMPLATE.md).

## Repository activity

![Pull request activity](https://repobeats.axiom.co/api/embed/ed58486270846aa62ad2b577f1e6624a64d464b5.svg "Repobeats")

<div align="center">

## License

</div>

All code in this codebase is released under the [AGPL-3.0](LICENSE-AGPLv3.TXT)-or-later license. Each file includes REUSE Specification headers or separate .license files that specify a dual license option. This dual licensing is provided to simplify the process for projects that are not using AGPL, allowing them to adopt the relevant portions of the code under an alternative license.

Most media assets are licensed under [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) unless stated otherwise. Assets have their license and the copyright in the metadata file. [Example](https://github.com/space-wizards/space-station-14/blob/master/Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

By submitting a pull request or making a commit to the Arcane Station, you agree to the terms of our [Contributor License Agreement](LICENSE-CLA.TXT). This agreement grants us the right to distribute your contributions under any license we choose, while you retain your copyright ownership.

> [!NOTE]
> Some assets are licensed under the non-commercial [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or similar non-commercial licenses and will need to be removed if you wish to use this project commercially.
