#!/usr/bin/env bash
set -euo pipefail
# Keep this temporary compatibility override scoped to the verified engine revision.
if [ "$(git -C RobustToolbox rev-parse HEAD)" != "ac81628b9be0f6656d3abb6f744ebf391bfff059" ]; then
    echo "Review or remove the temporary NetSerializer compatibility override for the new engine revision." >&2
    exit 1
fi
if ! git -C RobustToolbox diff --quiet HEAD -- Directory.Packages.props; then
    echo "The engine dependency file must remain unmodified." >&2
    exit 1
fi
if [ "${ArcaneOfficial299Serializer:-}" != true ]; then
    echo "Enable ArcaneOfficial299Serializer for this server build." >&2
    exit 1
fi
DOTNET_NOLOGO=1 dotnet msbuild RobustToolbox/Robust.Shared/Robust.Shared.csproj -nologo -getItem:PackageVersion |
    python3 -c 'import json, sys
versions = [item.get("Version") for item in json.load(sys.stdin)["Items"]["PackageVersion"] if item["Identity"] == "SpaceWizards.NetSerializer"]
if versions != ["1.1.1"]:
    sys.exit(f"Incompatible evaluated NetSerializer package: {versions!r}")'
