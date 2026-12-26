"""Verify the journal contained in the exact client archive before publishing."""
import os
import sys
import time
from pathlib import Path
from zipfile import ZipFile
from urllib.parse import urlsplit

import requests

import yaml


def normalized(content):
    return content.decode('utf-8-sig').replace('\r\n', '\n').replace('\r', '\n').rstrip('\n') + '\n'


def verify_snapshot(archive, source, destination):
    with ZipFile(archive) as client:
        members = [member for member in client.infolist() if member.filename == "Changelog/ArcaneChangelog.yml"]
        if len(members) != 1:
            raise RuntimeError("The client archive must contain one Arcane changelog")
        member = members[0]
        if member.file_size > 32 * 1024 * 1024:
            raise RuntimeError("The client changelog exceeds the verification limit")
        content = client.read(member)
        journals = []
        for candidate in client.infolist():
            parts = candidate.filename.split("/")
            if len(parts) != 2 or parts[0] != "Changelog" or not parts[1].endswith(".yml"):
                continue
            if candidate.file_size > 32 * 1024 * 1024:
                raise RuntimeError("The client changelog exceeds the verification limit")
            journal = yaml.safe_load(client.read(candidate).decode("utf-8-sig"))
            if isinstance(journal, dict) and journal.get("Name") == "Arcane":
                journals.append((candidate.filename, journal))
        if (len(journals) != 1 or journals[0][0] != member.filename
                or journals[0][1].get("AdminOnly", False)):
            raise RuntimeError("The client must expose a single public Arcane changelog")
    if normalized(content) != normalized(Path(source).read_bytes()):
        raise RuntimeError("The packaged Arcane changelog differs from the reconciled journal")
    destination = Path(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(content)


def wait_for_manifest(session, base, fork_id, version, sleep=time.sleep):
    origin = urlsplit(base)
    url = f"{base.rstrip('/')}/fork/{fork_id}/manifest"
    for attempt in range(12):
        try:
            response = session.get(url, headers={"Cache-Control": "no-cache"},
                                   timeout=(10, 30), allow_redirects=False)
            if response.status_code == 200:
                build = response.json().get("builds", {}).get(version, {})
                urls = [build.get("client", {}).get("url"),
                        build.get("server", {}).get("linux-x64", {}).get("url")]
                def valid(link):
                    if not isinstance(link, str):
                        return False
                    parsed = urlsplit(link)
                    return (parsed.scheme, parsed.netloc) == (origin.scheme, origin.netloc) and bool(parsed.path)
                if all(valid(link) for link in urls):
                    return
        except (requests.RequestException, ValueError, TypeError, AttributeError):
            pass
        if attempt < 11:
            sleep(5)
    raise RuntimeError("The published version was not confirmed in the public CDN manifest")


if __name__ == "__main__":
    if "--manifest" in sys.argv:
        with requests.Session() as session:
            wait_for_manifest(session, os.environ["ROBUST_CDN_PUBLIC_URL"],
                              os.environ["PUBLISH_FORK_ID"], os.environ["GITHUB_SHA"])
    else:
        verify_snapshot("release/SS14.Client.zip", "Resources/Changelog/ArcaneChangelog.yml",
                        os.environ["CHANGELOG_SNAPSHOT"])
