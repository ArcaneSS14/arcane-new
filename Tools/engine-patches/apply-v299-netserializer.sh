#!/usr/bin/env bash
set -eu
# Temporary wire-compatibility patch for official launcher clients on 299.3.x.
# Remove after updating to an engine/client pair with a matching NetSerializer.
if [ "$(git -C RobustToolbox rev-parse HEAD)" != "ac81628b9be0f6656d3abb6f744ebf391bfff059" ]; then
    echo "Review or remove the temporary NetSerializer compatibility patch for the new engine revision." >&2
    exit 1
fi
git -C RobustToolbox apply ../Tools/engine-patches/v299-netserializer.patch
