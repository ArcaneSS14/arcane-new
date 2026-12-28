#!/usr/bin/env python3
"""Two fixed public releases with their launcher-resolved clients. No server, URL or untrusted ref input."""
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import socket
import subprocess as sp
import sys
import time
from urllib.request import urlopen
import zipfile
import xml.etree.ElementTree as ET

# Sources: Arcane publish #88/#89, each server's build.json, official
# robust-builds.cdn.spacestation14.com/manifest.json (linux-x64).
# As of 2026-12-28, the launcher redirects insecure 299.1.1 and 299.3.1
# to 299.1.4 and 299.3.2 respectively. Pin both advertised and client versions.
# The old release is no longer listed in the latest Arcane index. Its exact
# server digest is pinned from the complete ZIP at the original version URL.
BUILDS = {
    "good88": (
        "35c1a6864f7e58e74216cc5f4de80551fe092ba5", "299.1.1", "299.1.4",
        "40c46f6e4e66168d6604fe44774afc13e5d813e9b1c1417998ab8e5dad67ca04",
        "d509f3ece4ef2816d189e453428d7da00bd30823c524d23bd53902439fa56f3a",
        "616fd31405b0a645c59e1afe2c33700f9119628164bb0e1f24eee706cf9bc197",
    ),
    "affected89": (
        "5cdc30837c40b7760e710f1689d8a9603c879bc0", "299.3.1", "299.3.2",
        "770fcbeb20e77ef868857671509b9f4d3a0c48070227131415889d90fb3396d8",
        "a00029ba5ac1e6a121da2d3d9101cdf6b7cab84432fa08dcc2ee986bdd7f7b45",
        "a0b96b5bbe2038148bd26c527d2d1970368d8964ff8529a8265c57b74926281e",
    ),
}


def need(ok, what):
    if not ok:
        raise RuntimeError(what)


def save(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n")


def download(url, target, digest, max_time=1200):
    sp.run(["curl", "--fail", "--silent", "--show-error", "--location",
            "--proto", "=https", "--proto-redir", "=https", "--connect-timeout", "20",
            "--max-time", str(max_time), "--retry", "1", "--retry-max-time", "90", "--output", str(target), url], check=True)
    with target.open("rb") as f:
        need(hashlib.file_digest(f, "sha256").hexdigest() == digest, f"Bad SHA-256: {target.name}")


def prepare(key, d):
    rev, version, client_version, server_hash, content_hash, engine_hash = BUILDS[key]
    base = f"https://cdn.arcane-station.ru/fork/arctrauma/version/{rev}/file"
    sources = {
        "server": (f"{base}/SS14.Server_linux-x64.zip", server_hash),
        "content": (f"{base}/SS14.Client.zip", content_hash),
        "engine": (f"https://robust-builds.cdn.spacestation14.com/builds/{client_version}/Robust.Client_linux-x64.zip", engine_hash),
    }
    out = d / "report"
    out.mkdir(parents=True, exist_ok=True)
    save(out / "inputs.json", {"case": key, "revision": rev, "engineVersion": version, "clientEngineVersion": client_version, "archives": sources})
    for name, (url, digest) in sources.items():
        dest = d / (name + ".zip")
        download(url, dest, digest, max_time=3600 if name == "content" else 1200)
        if name != "content":
            with zipfile.ZipFile(dest) as z:
                z.extractall(d / name)  # Only the immutable archives with pinned digests above.
    build = json.loads((d / "server/build.json").read_text())
    need((build["fork_id"], build["version"], build["engine_version"], build["hash"].lower()) ==
         ("arctrauma", rev, version, content_hash), "Server build.json and pinned client do not match")
    with zipfile.ZipFile(d / "content.zip") as z:
        need("manifest.yml" in z.namelist() and "Assemblies/Content.Client.dll" in z.namelist(),
             "Not the published SS14 client content archive")
    # Launcher normally supplies shared dependencies excluded from the official client ZIP.
    # Restore exactly what that client's already-verified .deps.json declares, from NuGet;
    # reject unknown non-package omissions and check the package identity/content hash.
    client = d / "engine"
    deps = json.loads((client / "Robust.Client.deps.json").read_text())
    targets = deps["targets"][deps["runtimeTarget"]["name"]]
    need(f"Robust.Client/{client_version}" in targets, "Official engine version mismatch")
    missing = {identity: [m for kind in ("runtime", "native") for m in group.get(kind, {})
                          if PurePosixPath(m).name != "_._" and not (client / PurePosixPath(m).name).exists()]
               for identity, group in targets.items()}
    missing = {k: v for k, v in missing.items() if v}
    # NuGet contentHash is NOT the raw SHA-512 of a repository-signed .nupkg.
    # Use NuGet's canonical hash from its restored assets, not a second hand-rolled verifier.
    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    props = ET.SubElement(project, "PropertyGroup")
    ET.SubElement(props, "TargetFramework").text = "net10.0"
    refs = ET.SubElement(project, "ItemGroup")
    for identity in missing:
        lib = deps["libraries"][identity]
        need(lib["type"] == "package" and lib["sha512"], f"Missing unpinned launcher dependency {identity}")
        name, ver = identity.split("/")
        ET.SubElement(refs, "PackageReference", Include=name, Version=f"[{ver}]")
    rest = d / "launcher-deps"
    rest.mkdir()
    proj = rest / "native.csproj"
    ET.ElementTree(project).write(proj)
    packages = rest / "packages"
    sp.run(["dotnet", "restore", str(proj), "--packages", str(packages),
            "--source", "https://api.nuget.org/v3/index.json", "--verbosity", "quiet"], cwd=rest, check=True)
    assets = json.loads((rest / "obj/project.assets.json").read_text())["libraries"]
    libs = {k.casefold(): v for k, v in assets.items()}
    restored = []
    for identity, members in missing.items():
        lib = libs[identity.casefold()]
        expected = deps["libraries"][identity]["sha512"].removeprefix("sha512-")
        need(lib["sha512"].removeprefix("sha512-") == expected, f"Unexpected NuGet content hash: {identity}")
        for member in members:
            shutil.copyfile(packages / lib["path"] / member, client / PurePosixPath(member).name)
        restored.append({"package": identity, "members": members, "nugetContentHash": expected})
    save(out / "prepared.json", {"build": build, "restoredLauncherDependencies": restored})


def local_status(path):
    with urlopen("http://127.0.0.1:1212/" + path, timeout=1) as r:
        return json.load(r)


def stop(p):
    if p.poll() is None:
        p.terminate()
        try:
            p.wait(timeout=8)
        except sp.TimeoutExpired:
            p.kill()
            p.wait()


FULL = re.compile(r"Received Full GameState: to=(\d+)")
APPLY = re.compile(r"Applying State:\s+cTick=(\d+), fSeq=(\d+), tSeq=(\d+)")
PLAYER = re.compile(r"\b((?:localhost@|guest@)?ArcaneProbe)\s+InGame\b")
PACKET = re.compile(r"(?:Failed to deserialize|Wrong deserialization of)(?: ([\w.]+))? packet(?=[:.])", re.I)
STATE_ERROR = re.compile(
    r"Caught exception while (?:applying entity state|initializing or starting entity)"
    r"|ClientGameStateManager\.ApplyEntityStates caught exception"
    r"|Caught exception in a OnStateError handler|Encountered deleted entity while merging implicit data"
    r"|was missing MetaData, its state had|Attempted to reset to a state with incomplete data",
    re.I,
)
FATAL = re.compile(r"\[FATL\]|Unhandled exception|Unable to setup networking manager", re.I)
DISCONNECT = re.compile(r": Disconnected \((.*)\)$")


class DiagnosticError(RuntimeError):
    def __init__(self, kind, message, side=None, packet_type=None):
        super().__init__(message)
        self.detail = {"kind": kind, "message": message, "side": side, "packetType": packet_type}


class Trace:
    """Monotonic read offset; scan every complete line, including the final unterminated line."""

    def __init__(self, path, side):
        self.path, self.side = path, side
        self.offset = 0
        self.carry = b""
        self.failure = None
        self.first_full = None
        self.full_ticks = set()
        self.advanced = set()
        self.player = None
        self.marker = None
        self.mark_open = False
        self.mark_done = False
        self.mark_player = None
        self.kick_reason = None
        self.kicked = False

    def fail(self, kind, line, packet_type=None):
        if (not self.failure or kind == "packet-deserialize" and
                (self.failure.detail["kind"] != kind or packet_type and not self.failure.detail["packetType"])):
            self.failure = DiagnosticError(kind, line, self.side, packet_type)

    def scan(self, final=False):
        with self.path.open("rb") as f:
            f.seek(self.offset)
            data = self.carry + f.read()
            self.offset = f.tell()
        parts = data.split(b"\n")
        self.carry = parts.pop()
        if final and self.carry:
            parts.append(self.carry)
            self.carry = b""
        for raw in parts:
            self.line(raw.decode("utf-8", "replace").rstrip("\r"))

    def line(self, line):
        if match := PACKET.search(line):
            self.fail("packet-deserialize", line, match.group(1))
        elif STATE_ERROR.search(line):
            self.fail("state-apply", line)
        elif FATAL.search(line):
            self.fail("runtime", line)

        if self.side == "server":
            # Echo delimiters prove that the row came from the requested post-dwell snapshot.
            if self.marker and line == self.marker + "-begin":
                self.mark_open = True
                self.mark_player = None
            if self.mark_open and line == self.marker + "-end":
                self.mark_done, self.mark_open = True, False
            if match := PLAYER.search(line):
                self.player = match.group(1)
                if self.mark_open:
                    self.mark_player = self.player
            return

        # A normal initial full-state request is allowed; a resync after acceptance
        # invalidates this run rather than treating stale/failed states as progress.
        if self.first_full is not None and "Requesting full server state" in line:
            self.fail("state-resync", line)
        if match := FULL.search(line):
            self.full_ticks.add(int(match.group(1)))
        if match := APPLY.search(line):
            cur, begin, end = map(int, match.groups())
            if begin == 0 and end in self.full_ticks:
                if self.first_full is not None and self.first_full != end:
                    self.fail("state-resync", line)
                self.first_full = end
            elif self.first_full is not None and begin > 0 and end > self.first_full and cur >= self.first_full:
                self.advanced.add(cur)
        if match := DISCONNECT.search(line):
            reason = match.group(1)
            # Serilog RenderMessage quotes string scalar values; plain logging
            # is also possible. Only the exact reason in either form is accepted.
            if self.kick_reason is not None and reason in (self.kick_reason, f'"{self.kick_reason}"'):
                self.kicked = True
            else:
                self.fail("unexpected-disconnect", line)


def check_traces(traces):
    failures = [trace.failure for trace in traces if trace.failure]
    if failures:
        # A typed receiver error must not be hidden by a peer's process exit.
        raise next((f for f in failures if f.detail["kind"] == "packet-deserialize" and f.detail["packetType"]),
                   next((f for f in failures if f.detail["kind"] == "packet-deserialize"), failures[0]))


def fresh_evidence(st, ct, baseline):
    return st.mark_done and st.mark_player and bool(ct.advanced) and max(ct.advanced) > baseline


def run(key, d, dotnet):
    need({x[1] for x in socket.if_nameindex()} == {"lo"}, "Refusing to run outside a loopback-only netns")
    need(os.getuid() != 0, "Refusing to run the game as root")
    out = d / "report"
    rev, version, client_version, *_ = BUILDS[key]
    data = d / "state"
    data.mkdir()
    cfg = d / "diag.toml"
    # No production profile, Discord credentials, account credentials or authentication service.
    cfg.write_text('''[net]\nbindto="127.0.0.1"\nport=1212\nupnp=false\n[status]\nbind="127.0.0.1:1212"\n[hub]\nadvertise=false\n[database]\nengine="sqlite"\n[auth]\nmode=1\nallowlocal=true\n[game]\nmap="Empty"\nmap_rotation=false\ndefaultpreset="Sandbox"\nlobbyenabled=false\n''')
    commands = ["+cvar net.logging false", "+cvar net.logging true", "+loglevel state Debug",
                "+dump_netserializer_type_map"]
    command = [dotnet, "exec", "--fx-version", "10.0.16"]
    result = {"case": key, "status": "incomplete", "phase": "server-startup", "clientEngineVersion": client_version, "sessions": []}
    traces = []

    def pump():
        for trace in traces:
            trace.scan()
        check_traces(traces)
        if server.poll() is not None:
            raise DiagnosticError("server-exit", f"Server exited: {server.returncode}", "server")

    def send(s):
        server.stdin.write(s + "\n")
        server.stdin.flush()

    def wait(predicate, secs, kind, err):
        end = time.monotonic() + secs
        while time.monotonic() < end:
            pump()
            # The stock piped-console reader times out after an idle readline. Keep it alive.
            send("listplayers")
            if predicate():
                return
            time.sleep(.65)
        raise DiagnosticError(kind() if callable(kind) else kind, err)

    def count():
        try:
            return local_status("status").get("players")
        except (OSError, ValueError):
            return None

    def finish(trace, process):
        stop(process)
        trace.scan(final=True)
        for other in traces:
            other.scan()
        check_traces(traces)

    try:
        spath = out / "server.log"
        with spath.open("w") as log:
            server = sp.Popen([*command, "Robust.Server.dll", "--config-file", str(cfg), "--data-dir", str(data),
                               *commands], cwd=d / "server", stdin=sp.PIPE, stdout=log, stderr=sp.STDOUT, text=True)
        st = Trace(spath, "server")
        traces.append(st)
        try:
            wait(lambda: count() == 0, 150, "server-startup", "No local server HTTP status after startup")
            info = local_status("info")["build"]
            result["advertised"] = {k: info.get(k) for k in ("engine_version", "engine_type", "fork_id", "version", "hash", "acz")}
            need(info.get("version") == rev and info.get("engine_version") == version and info.get("fork_id") == "arctrauma",
                 "Server advertises a different build; see result.json")
            for number in (1, 2):
                session = {"attempt": number}
                result["sessions"].append(session)
                result["phase"] = f"connect-{number}"
                cpath = out / f"client-{number}.log"
                with cpath.open("w") as clog:
                    client = sp.Popen([*command, "Robust.Client.dll", "--headless", "--username", "ArcaneProbe",
                                       "--connect", "--connect-address", "udp://127.0.0.1:1212",
                                       "--cvar", "res.rsipreloadingenabled=false",
                                       "--cvar", "res.texturepreloadingenabled=false",
                                       "--mount-zip", str(d / "content.zip"), *commands], cwd=d / "engine",
                                      stdin=sp.DEVNULL, stdout=clog, stderr=sp.STDOUT)
                ct = Trace(cpath, f"client-{number}")
                traces.append(ct)
                st.player = None

                def live():
                    if client.poll() is not None:
                        kind = "unexpected-disconnect" if ct.first_full is not None else "client-startup"
                        raise DiagnosticError(kind, f"Client exited {client.returncode}", ct.side)
                    return count() == 1

                try:
                    wait(lambda: live() and st.player and ct.first_full is not None and len(ct.advanced) >= 3, 150,
                         lambda: "no-full-state" if ct.first_full is None else "no-progress",
                         "No server InGame + applied full state + advancing client ticks")
                    session["receivedFullTick"] = ct.first_full
                    result["phase"] = f"dwell-{number}"
                    end = time.monotonic() + 5
                    while time.monotonic() < end:
                        pump()
                        if not live():
                            raise DiagnosticError("unexpected-disconnect", "Live player lost during dwell", ct.side)
                        send("listplayers")
                        time.sleep(.65)

                    # A row and progress early in the dwell are not a pass. Ask for
                    # a new snapshot and ticks issued after the entire dwell.
                    pump()
                    baseline = max(ct.advanced)
                    token = f"arcane-loopback-{number}-{time.monotonic_ns()}"
                    st.marker, st.mark_open, st.mark_done, st.mark_player = token, False, False, None
                    send("echo " + token + "-begin")
                    send("listplayers")
                    send("echo " + token + "-end")

                    def fresh():
                        return live() and fresh_evidence(st, ct, baseline)

                    wait(fresh, 15, "no-progress", "Missing post-dwell InGame snapshot or new client ticks")
                    session.update(inGameName=st.mark_player, lastAppliedTick=max(ct.advanced),
                                   distinctAdvancingTicks=len(ct.advanced))
                    result["phase"] = f"kick-{number}"
                    ct.kick_reason = "Kicked by console: " + token
                    send("kick " + st.mark_player + " " + token)
                    wait(lambda: ct.kicked and count() == 0, 25, "disconnect-unconfirmed",
                         "No matching intentional client disconnect reason and zero server players")
                    session["intentionalDisconnect"] = ct.kick_reason
                finally:
                    finish(ct, client)
                    session["clientExitAfterTeardown"] = client.returncode
            result["phase"] = "teardown"
        finally:
            finish(st, server)
            result["serverExitAfterTeardown"] = server.returncode
        result.update(status="passed-both-connections", phase="complete")
    except DiagnosticError as exc:
        result["failure"] = exc.detail
        result["error"] = str(exc)
        raise
    except Exception as exc:
        result["failure"] = {"kind": "infrastructure-or-setup", "message": str(exc)}
        result["error"] = str(exc)
        raise
    finally:
        save(out / "result.json", result)


if __name__ == "__main__":
    action, key, work, *extra = sys.argv[1:]
    need(key in BUILDS, "Expected good88 or affected89")
    root = Path(work).resolve()
    try:
        if action == "prepare":
            prepare(key, root)
        elif action == "run":
            run(key, root, *extra)
        else:
            raise SystemExit("Expected prepare or run")
    except Exception as exc:
        (root / "report").mkdir(parents=True, exist_ok=True)
        detail = exc.detail if isinstance(exc, DiagnosticError) else {"kind": "infrastructure-or-setup", "message": str(exc)}
        save(root / "report" / (action + "-failure.json"), {"case": key, "phase": action, "failure": detail})
        raise
