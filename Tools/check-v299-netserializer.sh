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

# Restore the serialized field order used by official 299.3.1/299.3.2 clients.
# This is a temporary server-build compatibility patch; never change the engine ref.
markup_file="Robust.Shared/Utility/MarkupNode.cs"
markup_patch="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)/patches/v299-official-markup-node.patch"
markup_original="7026e9127b6daf4e1550eff241193c5f089a036a"
markup_compatible="ff318a44b81771eacef78160bd3bc3a4e3968d24"

case "$(git -C RobustToolbox hash-object "$markup_file")" in
    "$markup_original")
        git -C RobustToolbox apply --check "$markup_patch"
        git -C RobustToolbox apply "$markup_patch"
        ;;
    "$markup_compatible")
        # A repeat invocation in the same checkout needs no second application.
        ;;
    *)
        echo "Unexpected MarkupNode source; review the temporary wire compatibility patch." >&2
        exit 1
        ;;
esac
if [ "$(git -C RobustToolbox hash-object "$markup_file")" != "$markup_compatible" ]; then
    echo "The official MarkupNode wire compatibility patch did not produce the expected source." >&2
    exit 1
fi
