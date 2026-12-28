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



# The corrected experiment is local to the hosted runner. It never publishes an
# archive or speaks to a production instance. Preserve the original test too.
FIXED_ENGINE = "ac81628b9be0f6656d3abb6f744ebf391bfff059"
SERIALIZER = "SpaceWizards.NetSerializer"


def file_digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def dependency_version(directory, entrypoint, expected):
    manifest = json.loads((directory / (entrypoint + ".deps.json")).read_text())
    identity = f"{SERIALIZER}/{expected}"
    targets = manifest["targets"][manifest["runtimeTarget"]["name"]]
    resolved = [name for name in manifest["libraries"]
                if name.startswith(SERIALIZER + "/")]
    need(resolved == [identity] and identity in targets,
         f"{entrypoint}: expected {identity}; actual {resolved}")
    return {"package": identity, "dllSha256": file_digest(directory / (SERIALIZER + ".dll"))}


def reserve_fixed(key, original, fixed):
    need(key == "affected89", "Corrected experiment is only for affected89")
    fixed.mkdir()
    (fixed / "report").mkdir()
    shutil.copytree(original / "engine", fixed / "engine")
    os.link(original / "content.zip", fixed / "content.zip")
    shutil.copyfile(original / "server/build.json", fixed / "published-build.json")


def prepare_fixed(key, original, fixed, source):
    need(key == "affected89", "Corrected experiment is only for affected89")
    rev, version, client_version, _, content_hash, _ = BUILDS[key]
    out = fixed / "report"
    def git(directory, *args):
        return sp.check_output(["git", "-C", str(directory), *args], text=True).strip()

    need(git(source, "rev-parse", "HEAD") == rev, "Wrong laboratory source revision")
    engine = source / "RobustToolbox"
    need(git(engine, "rev-parse", "HEAD") == FIXED_ENGINE, "Wrong laboratory engine revision")
    props = engine / "Directory.Packages.props"
    old = b'<PackageVersion Include="SpaceWizards.NetSerializer" Version="1.2.0" />'
    new = b'<PackageVersion Include="SpaceWizards.NetSerializer" Version="1.1.1" />'
    before = props.read_bytes()
    need(before.count(old) == 1, "Unexpected central-package preimage")
    need(not git(engine, "status", "--porcelain", "--untracked-files=no"), "Engine checkout is not clean")
    props.write_bytes(before.replace(old, new))
    need(git(engine, "diff", "--name-only") == "Directory.Packages.props",
         "Unexpected corrected engine changes")
    git(engine, "diff", "--check")
    report = {
        "variant": "corrected89-laboratory-server-not-published",
        "sourceRevision": rev, "engineRevision": FIXED_ENGINE,
        "packageDiff": git(engine, "diff", "--", "Directory.Packages.props"),
        "clientEngineVersion": client_version,
        "contentSha256": file_digest(fixed / "content.zip"),
    }
    need(report["contentSha256"] == content_hash, "Published client content changed")
    with zipfile.ZipFile(fixed / "content.zip") as z:
        need(not any(PurePosixPath(name).name.casefold() == (SERIALIZER + ".dll").casefold()
                     for name in z.namelist()), "Client content unexpectedly bundles NetSerializer")
    report["sdk"] = sp.check_output(["dotnet", "--version"], cwd=source, text=True).strip()
    report["runtimes"] = sp.check_output(["dotnet", "--list-runtimes"], cwd=source, text=True).splitlines()
    report["originalServerSerializer"] = dependency_version(original / "server", "Robust.Server", "1.2.0")
    report["clientSerializer"] = dependency_version(fixed / "engine", "Robust.Client", "1.1.1")
    save(out / "variant.json", report)
    sp.run(["dotnet", "run", "-c", "Release", "--project", "Content.Packaging",
            "--", "server", "--platform", "linux-x64"], cwd=source, check=True)
    package = source / "release" / "SS14.Server_linux-x64.zip"
    report["correctedServerZipSha256"] = file_digest(package)
    with zipfile.ZipFile(package) as z:
        z.extractall(fixed / "server")
    report["correctedServerSerializer"] = dependency_version(fixed / "server", "Robust.Server", "1.1.1")
    save(out / "variant.json", report)
    need(report["correctedServerSerializer"] == report["clientSerializer"],
         "Corrected server and official client serializer DLLs are not identical")
    # This is laboratory metadata for the exact published client content, not
    # a claim that the rebuilt server archive was itself published.
    metadata = fixed / "published-build.json"
    build = json.loads(metadata.read_text())
    need((build["fork_id"], build["version"], build["engine_version"], build["hash"].lower()) ==
         ("arctrauma", rev, version, content_hash), "Original build metadata changed")
    shutil.copyfile(metadata, fixed / "server/build.json")
    report["copiedBuildMetadataSha256"] = file_digest(metadata)
    save(out / "variant.json", report)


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
PLAYER_HEADER = "Player Name Status Playing Time Ping IP EndPoint".split()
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
        self.mark_header = False
        self.mark_separator = False
        self.mark_table_end = False
        self.mark_rows = 0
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
                self.mark_header = self.mark_separator = self.mark_table_end = False
                self.mark_rows = 0
            if self.mark_open and line == self.marker + "-end":
                self.mark_done, self.mark_open = True, False
            if self.mark_open:
                if line.split() == PLAYER_HEADER:
                    self.mark_header = True
                elif self.mark_header and line.strip() == "-" * 79:
                    self.mark_separator = True
                elif self.mark_separator and not self.mark_table_end:
                    if not line.strip():
                        self.mark_table_end = True
                    else:
                        # Count every row, even an unexpected session status or suspicious connection.
                        self.mark_rows += 1
                        if match := PLAYER.search(line):
                            self.mark_player = match.group(1)
            if match := PLAYER.search(line):
                self.player = match.group(1)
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
    return (st.mark_done and st.mark_table_end and st.mark_rows == 1
            and st.mark_player and bool(ct.advanced) and max(ct.advanced) > baseline)


def run(key, d, dotnet, *, variant="published"):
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
    result = {"case": key, "variant": variant, "status": "incomplete", "phase": "server-startup", "clientEngineVersion": client_version, "sessions": []}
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
        # The public count is only a startup readiness check. Arcane can hide admins
        # and reports a cached admission snapshot, not authoritative live sessions.
        try:
            return local_status("status").get("players")
        except (OSError, ValueError):
            return None

    def request_snapshot(token):
        st.marker, st.mark_open, st.mark_done, st.mark_player = token, False, False, None
        st.mark_header = st.mark_separator = st.mark_table_end = False
        st.mark_rows = 0
        send("echo " + token + "-begin")
        send("listplayers")
        send("echo " + token + "-end")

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
                    return True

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
                    request_snapshot(token)

                    def fresh():
                        return live() and fresh_evidence(st, ct, baseline)

                    wait(fresh, 15, "no-progress", "Missing post-dwell InGame snapshot or new client ticks")
                    session.update(inGameName=st.mark_player, lastAppliedTick=max(ct.advanced),
                                   distinctAdvancingTicks=len(ct.advanced))
                    result["phase"] = f"kick-{number}"
                    ct.kick_reason = "Kicked by console: " + token
                    send("kick " + st.mark_player + " " + token)
                    wait(lambda: ct.kicked, 25, "disconnect-unconfirmed",
                         "No matching intentional client disconnect reason")
                    request_snapshot(token + "-disconnected")

                    def disconnected():
                        if not st.mark_done:
                            return False
                        if st.mark_table_end and st.mark_rows == 0:
                            return True
                        request_snapshot(f"{token}-disconnected-{time.monotonic_ns()}")
                        return False

                    wait(disconnected, 25, "disconnect-unconfirmed",
                         "No fresh authoritative empty server session table after disconnect")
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
        elif action == "run-fixed89":
            need(key == "affected89", "Corrected experiment is only for affected89")
            run(key, root, *extra, variant="corrected89-laboratory-server-not-published")
        elif action == "reserve-fixed":
            reserve_fixed(key, root, Path(extra[0]).resolve())
        elif action == "prepare-fixed":
            prepare_fixed(key, root, Path(extra[0]).resolve(), Path(extra[1]).resolve())
        else:
            raise SystemExit("Expected prepare, run, run-fixed89, reserve-fixed or prepare-fixed")
    except Exception as exc:
        report_root = Path(extra[0]).resolve() if action in ("reserve-fixed", "prepare-fixed") and extra else root
        (report_root / "report").mkdir(parents=True, exist_ok=True)
        detail = exc.detail if isinstance(exc, DiagnosticError) else {"kind": "infrastructure-or-setup", "message": str(exc)}
        save(report_root / "report" / (action + "-failure.json"), {"case": key, "phase": action, "failure": detail})
        raise
