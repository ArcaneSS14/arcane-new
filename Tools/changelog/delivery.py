"""Confirmed-delivery receipts and exact published journal snapshots."""
import hashlib
import io
import json
from pathlib import Path
import zipfile


class RejectedDelivery(RuntimeError):
    """Discord explicitly rejected a request; retrying cannot duplicate it."""


def entry_identity(entry):
    return entry.get("url") or "id:" + str(entry["id"])


def payload_key(payload):
    return hashlib.sha256(json.dumps(payload, sort_keys=True, ensure_ascii=False).encode()).hexdigest()


def artifact_order(artifact):
    return artifact["created_at"], artifact.get("id", 0)


class DeliveryState:
    def __init__(self, filename):
        self.filename = Path(filename)
        self.confirmed = set()
        self.pending = set()
        self.messages = {}
        self.fallbacks = {}
        self.planned = {}
        self.prepared = False
        self.complete = False

    def absorb(self, data):
        self.confirmed.update(data.get("confirmed", []))
        # Each prepared receipt inherits previous state, including explicit operator resolutions.
        # Unioning pending sets would resurrect a request already cleared for a safe retry.
        self.pending = set(data.get("pending", [])) - self.confirmed
        self.messages.update(data.get("messages", {}))
        self.fallbacks.update(data.get("fallbacks", {}))
        self.planned.update(data.get("planned", {}))

    def save(self):
        self.filename.parent.mkdir(parents=True, exist_ok=True)
        temporary = self.filename.with_suffix(".tmp")
        temporary.write_text(json.dumps({"prepared": self.prepared, "complete": self.complete, "confirmed": sorted(self.confirmed), "pending": sorted(self.pending), "messages": self.messages, "fallbacks": self.fallbacks, "planned": self.planned}, ensure_ascii=False, indent=2), encoding="utf-8")
        temporary.replace(self.filename)

    def deliver_entry(self, entry, render, send):
        """Freeze the first published representation, including all parts, for retries."""
        identity = entry_identity(entry)
        if identity not in self.planned:
            self.planned[identity] = list(render(entry))
            self.prepared = True
            self.save()
        plan = self.planned[identity]
        for index, payload in enumerate(plan, 1):
            self.deliver(payload, send, f"{identity} ({index}/{len(plan)})")

    def validate_snapshot(self, entries):
        if not self.planned.keys() <= {entry_identity(entry) for entry in entries}:
            raise RuntimeError("The journal omits a previously started delivery plan; publish a complete snapshot")

    def finish(self):
        if self.pending or any(payload_key(payload) not in self.confirmed
                               for plan in self.planned.values() for payload in plan):
            raise RuntimeError("Restored changelog delivery plans are incomplete")
        self.complete = True
        self.save()

    def deliver(self, payload, send, heading=None):
        key = payload_key(payload)
        if key in self.confirmed:
            return
        if self.pending:
            raise RuntimeError("A previous Discord request has an uncertain outcome; inspect delivery.json before acknowledging or retrying it")
        if key in self.fallbacks:
            # Resume the chosen representation, even if Discord would now accept the gallery.
            for message in self.fallbacks[key]:
                self.deliver(message, send, heading)
            self.confirmed.add(key)
            self.save()
            return
        self.prepared = True
        self.pending.add(key)
        components = payload["components"][0]["components"]
        footer = components[-1].get("content", "")
        self.messages[key] = {"heading": heading or components[0].get("content", "Медиа к изменению"),
                              "footer": footer if footer.startswith("-# ") else ""}
        self.save()
        try:
            fallback = send(payload)
        except (RejectedDelivery, ValueError):
            self.pending.remove(key)
            self.save()
            raise
        if isinstance(fallback, list) and fallback:
            # The original gallery was rejected. Each fallback has its own receipt.
            self.pending.remove(key)
            self.fallbacks[key] = fallback
            self.save()
            for message in fallback:
                self.deliver(message, send, heading)
        elif isinstance(fallback, dict):
            self.messages[key].update(fallback)
        self.confirmed.add(key)
        self.pending.discard(key)
        self.save()


def artifacts(session, api, repository, run_id):
    result = []
    page = 1
    while True:
        response = session.get(f"{api}/repos/{repository}/actions/runs/{run_id}/artifacts", params={"per_page": 100, "page": page}, timeout=30)
        response.raise_for_status()
        members = response.json()["artifacts"]
        result.extend(members)
        if len(members) < 100:
            return result
        page += 1


def read_artifact(session, artifact, filename):
    if artifact.get("expired"):
        raise RuntimeError("The changelog recovery artifact has expired; a verified baseline is required")
    # Never extract paths from the archive to disk. Limit compressed and uncompressed input.
    with session.get(artifact["archive_download_url"], timeout=30, stream=True) as response:
        response.raise_for_status()
        content = bytearray()
        for chunk in response.iter_content(65536):
            content.extend(chunk)
            if len(content) > 16 * 1024 * 1024:
                raise RuntimeError("Changelog artifact exceeds the download limit")
    with zipfile.ZipFile(io.BytesIO(content)) as archive:
        member = archive.getinfo(filename)
        if member.file_size > 32 * 1024 * 1024:
            raise RuntimeError("Changelog artifact exceeds the uncompressed limit")
        return archive.read(member).decode("utf-8-sig")


def attempt_steps(session, api, repository, run_id, attempt):
    response = session.get(
        f"{api}/repos/{repository}/actions/runs/{run_id}/attempts/{attempt}/jobs",
        params={"per_page": 100}, timeout=30)
    response.raise_for_status()
    return (step for job in response.json()["jobs"] for step in job.get("steps", []))


def restore_receipts(session, api, repository, runs, state, predates_journal=None, after=None, verified_attempt=None):
    receipts = []
    for run in runs:
        run_artifacts = artifacts(session, api, repository, run["id"])
        saved = [a for a in run_artifacts if a["name"].startswith("changelog-delivery-")]
        if (not saved and not any(a["name"].startswith("published-changelog-") for a in run_artifacts)
                and predates_journal is not None and predates_journal(run)):
            # Legacy runs could send the upstream journal, never the not-yet-existing Arcane CL.
            continue
        for receipt in saved:
            if verified_attempt and (run["id"], receipt["name"]) == (verified_attempt[0], f"changelog-delivery-{verified_attempt[1]}"):
                continue
            if after is None or artifact_order(receipt) > after:
                receipts.append(receipt)
        latest_attempt = run.get("run_attempt", 1) - (run.get("status") != "completed")
        for attempt in range(1, latest_attempt + 1):
            if (run["id"], attempt) == verified_attempt:
                continue
            if any(a["name"] == f"changelog-delivery-{attempt}" for a in saved):
                continue
            attempted = any(step["name"] == "Publish changelog (Discord)" and step.get("conclusion") not in (None, "skipped")
                            and (after is None or not step.get("completed_at") or step["completed_at"] >= after[0])
                            for step in attempt_steps(session, api, repository, run["id"], attempt))
            if attempted:
                raise RuntimeError(f"Run {run['id']} attempt {attempt} attempted Discord delivery but has no receipt; inspect the channel before recovery")
    # Rerunning an old workflow changes run.updated_at, not its old artifact's creation
    # time. Only the latest prepared receipt is authoritative and contains inherited state.
    restored = False
    for artifact in sorted(receipts, key=artifact_order, reverse=True):
        data = json.loads(read_artifact(session, artifact, "delivery.json"))
        if verified_attempt and data.get("complete"):
            raise RuntimeError("A newer complete changelog receipt exists; use the automatic or latest verified baseline")
        if not restored and data.get("prepared", True):
            state.absorb(data)
            restored = True
            if verified_attempt is None:
                break
