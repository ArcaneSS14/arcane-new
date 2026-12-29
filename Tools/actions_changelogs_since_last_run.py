#!/usr/bin/env python3

"""
Sends updates to a Discord webhook for new changelog entries since the last GitHub Actions publish run.

Automatically figures out the last run and changelog contents with the GitHub API.
"""

import os
import sys
import urllib.parse
from pathlib import Path
from typing import Any, Iterable

import requests
import yaml

# Arcane-Start
import json
import time
import re
import subprocess
from changelog.discord import render_entry, link_fallback
from changelog.delivery import DeliveryState, RejectedDelivery, artifact_order, artifacts, attempt_steps, read_artifact, restore_receipts
# Arcane-End

DEBUG = os.environ.get("SS14_CHANGELOG_DEBUG", "").lower() in {"1", "true", "yes"}
DEBUG_CHANGELOG_FILE_OLD = Path("Resources/Changelog/Old.yml")
GITHUB_API_URL = os.environ.get("GITHUB_API_URL", "https://api.github.com")

# https://discord.com/developers/docs/resources/webhook
DISCORD_WEBHOOK_URL = os.environ.get("DISCORD_WEBHOOK_URL")

CHANGELOG_FILE = os.environ.get("CHANGELOG_FILE") or "Resources/Changelog/ArcaneChangelog.yml" # Arcane-Edit: Trauma journal > Arcane journal

ChangelogEntry = dict[str, Any]


def main():
    # Arcane-Start
    if "--release-source" in sys.argv:
        with github_session() as session:
            repo = os.environ["GITHUB_REPOSITORY"]
            current = get_current_run(session, repo, os.environ["GITHUB_RUN_ID"])
            run_id, artifact_id = release_source(session, repo, current, os.environ["CHANGELOG_SOURCE"])
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            print(f"run={run_id}\nsnapshot={artifact_id}", file=output)
        return
    if "--publish-notification" in sys.argv:
        if DISCORD_WEBHOOK_URL and not previous_update_notice():
            send_publish_notification()
        return

    # Arcane-End
    if DEBUG:
        # to debug this script locally, you can use
        # a separate local file as the old changelog
        last_changelog_stream = DEBUG_CHANGELOG_FILE_OLD.read_text(encoding="utf-8-sig")
    else:
        # when running this normally in a GitHub actions workflow,
        # it will get the old changelog from the GitHub API
        # Arcane-Edit-Start: persist confirmed messages across failed runs and workflow retries.
        state = DeliveryState(os.environ["CHANGELOG_DELIVERY_STATE"])
        state.save()
        if not DISCORD_WEBHOOK_URL:
            raise RuntimeError("CHANGELOG_DISCORD_WEBHOOK is not configured; changelog was not sent")
        last_changelog_stream = get_last_changelog(state)
        confirmed = set(os.environ.get("CHANGELOG_CONFIRMED_MESSAGES", "").split())
        retry = set(os.environ.get("CHANGELOG_RETRY_MESSAGES", "").split())
        if confirmed & retry or not (confirmed | retry) <= state.pending:
            raise ValueError("Recovery hashes must belong to pending messages and cannot overlap")
        state.confirmed.update(confirmed)
        state.pending.difference_update(confirmed | retry)
        state.prepared = True
        state.save()
        if state.pending:
            raise RuntimeError("A previous Discord delivery is uncertain; inspect delivery.json and use the recovery inputs")
        # Arcane-Edit-End

    last_changelog = yaml.safe_load(last_changelog_stream)
    with open(os.environ.get("CHANGELOG_SNAPSHOT", CHANGELOG_FILE), "r", encoding="utf-8-sig") as f:
        cur_changelog = yaml.safe_load(f)

    diff = diff_changelog(last_changelog, cur_changelog)
    # Arcane-Edit-Start: one Components V2 card per PR; debug uses the identical payloads.
    if DEBUG:
        payloads = [payload for entry in diff for payload in render_entry(entry)]
        output = Path(os.environ.get("CHANGELOG_DEBUG_OUTPUT", "Resources/Changelog/DiscordDebug.json"))
        output.write_text(json.dumps(payloads, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"Wrote {len(payloads)} Discord messages to {output}")
        return

    state.validate_snapshot(cur_changelog["Entries"])
    with requests.Session() as session:
        for entry in diff:
            state.deliver_entry(entry, render_entry, lambda message: send_card(session, message))
    state.finish()
    # Arcane-Edit-End


def get_current_run(
    sess: requests.Session, github_repository: str, github_run: str
) -> Any:
    resp = sess.get(
        f"{GITHUB_API_URL}/repos/{github_repository}/actions/runs/{github_run}", timeout=30 # Arcane-Edit: bounded request
    )
    resp.raise_for_status()
    return resp.json()


def get_past_runs(sess: requests.Session, current_run: Any, include_failed: bool = False) -> Iterable[Any]: # Arcane-Edit: failed runs may contain delivery receipts
    """
    Get all successful workflow runs before our current one.
    """
    # Trauma - replaced serverside filter with clientside because apparently copilot cant figure out basic SQL
    params = {
        "per_page": 100,
    }
    url = f"{current_run['workflow_url']}/runs"
    now = current_run.get("run_started_at", current_run["created_at"]) # Arcane-Edit: use the current attempt's start time

    while url:
        resp = sess.get(url, params=params, timeout=30) # Arcane-Edit: bounded request
        resp.raise_for_status()

        for run in resp.json()["workflow_runs"]:
            # First past successful run that isn't our current run.
            # Arcane-Edit-Start: select the same publication branch, including failed deliveries when requested.
            if (run["id"] == current_run["id"] or run["status"] != "completed"
                or (not include_failed and run.get("conclusion") != "success")
                or not same_origin(current_run, run) or run.get("updated_at", run["created_at"]) > now):
            # Arcane-Edit-End
                continue

            yield run

        next_url = resp.links.get("next", {}).get("url")
        if not next_url:
            break

        url = next_url
        params = None


def get_last_changelog(state=None) -> str: # Arcane-Edit: restore delivery receipts alongside the published snapshot
    github_repository = os.environ["GITHUB_REPOSITORY"]
    github_run = os.environ["GITHUB_RUN_ID"]

    session = github_session()  # Arcane-Edit: inline session setup > shared read-only GitHub session

    # Arcane-Edit-Start: the packaged journal is authoritative, including recovered PRs.
    current = get_current_run(session, github_repository, github_run)
    runs = list(get_past_runs(session, current, include_failed=True))
    completed_at = lambda run: run.get("updated_at", run["created_at"])
    most_recent = None
    latest_artifact = None
    baseline_order = None
    verified_attempt = None
    expired_order = None
    legacy_run = None
    # Successful workflow is not proof of delivery: publish_changelog can be disabled.
    checked_runs = []
    base_run = os.environ.get("CHANGELOG_BASE_RUN_ID")
    for run in ([] if base_run else sorted(runs, key=completed_at, reverse=True)):
        if baseline_order and completed_at(run) < baseline_order[0]:
            break
        if not baseline_order and legacy_run and completed_at(run) < legacy_run["created_at"]:
            break
        checked_runs.append(run)
        saved = {a["name"]: a for a in artifacts(session, GITHUB_API_URL, github_repository, run["id"])}
        receipts = sorted((a for name, a in saved.items() if name.startswith("changelog-delivery-")),
                          key=artifact_order, reverse=True)
        for receipt in receipts:
            if baseline_order and artifact_order(receipt) <= baseline_order:
                break
            attempt = receipt["name"].removeprefix("changelog-delivery-")
            snapshot = saved.get(f"published-changelog-{attempt}")
            if not snapshot:
                continue
            if receipt.get("expired") or snapshot.get("expired"):
                if expired_order is None or artifact_order(receipt) > expired_order:
                    expired_order = artifact_order(receipt)
                continue
            if json.loads(read_artifact(session, receipt, "delivery.json")).get("complete"):
                most_recent, latest_artifact = run, snapshot
                baseline_order = artifact_order(receipt)
                break
        if not saved and legacy_run is None and most_recent is None:
            prior = get_last_changelog_by_sha(session, run["head_sha"], github_repository)
            if not yaml.safe_load(prior).get("Entries") and has_published_version(session, github_repository, run):
                # Reruns can update a legacy run's timestamp after an Arcane delivery.
                legacy_run = run
    if expired_order and (baseline_order is None or expired_order > baseline_order):
        raise RuntimeError("The changelog recovery artifact has expired; a verified baseline is required")
    if base_run:
        if not base_run.isdecimal():
            raise ValueError("CHANGELOG_BASE_RUN_ID must be a run ID")
        most_recent = get_current_run(session, github_repository, base_run)
        if not same_origin(current, most_recent) or most_recent["status"] != "completed":
            raise ValueError("The recovery baseline must be a completed publication of this branch")
        base_attempt = next((i for i in range(most_recent.get("run_attempt", 1), 0, -1)
                             if has_published_version(session, github_repository, {**most_recent, "run_attempt": i})), None)
        if base_attempt is None:
            raise RuntimeError("The recovery baseline did not publish a version")
        verified_attempt = most_recent["id"], base_attempt
        saved = artifacts(session, GITHUB_API_URL, github_repository, most_recent["id"])
        latest_artifact = next((a for a in saved if a["name"] == f"published-changelog-{base_attempt}"), None)
        receipt = next((a for a in saved if a["name"] == f"changelog-delivery-{base_attempt}"), None)
        if receipt and receipt.get("created_at"):
            # Even an expired baseline receipt retains its original attempt order.
            baseline_order = artifact_order(receipt)
        else:
            steps = attempt_steps(session, GITHUB_API_URL, github_repository, *verified_attempt)
            completed = [step["completed_at"] for step in steps if step.get("completed_at")]
            if not completed:
                raise RuntimeError("Cannot establish the verified baseline attempt's completion time")
            baseline_order = max(completed), 0
        # Treat later attempts of this same run as possible delivery receipts too.
        checked_runs = runs if any(run["id"] == most_recent["id"] for run in runs) else [*runs, most_recent]
    if state is not None:
        # The run timestamp is only an upper bound for candidate selection, never the baseline order.
        failed = [run for run in checked_runs if baseline_order is None or completed_at(run) >= baseline_order[0]]
        if current.get("run_attempt", 1) > 1:
            failed.append(current)
        def predates_journal(run):
            response = session.get(
                f"{GITHUB_API_URL}/repos/{github_repository}/contents/{CHANGELOG_FILE}",
                params={"ref": run["head_sha"]}, timeout=30)
            if response.status_code == 404:
                return True
            response.raise_for_status()
            return False
        restore_receipts(session, GITHUB_API_URL, github_repository, failed, state, predates_journal,
                         after=baseline_order, verified_attempt=verified_attempt)
    if most_recent is None:
        if legacy_run is None:
            raise RuntimeError("No verified publication baseline; inspect the deployment history before sending historical CL")
        return migration_baseline(session, github_repository, legacy_run)
    if latest_artifact:
        return read_artifact(session, latest_artifact, "ArcaneChangelog.yml")
    last_sha = most_recent["head_sha"]
    print(f"Last successful publish job was {most_recent['id']}: {last_sha}")
    last_changelog_stream = get_last_changelog_by_sha(
        session, last_sha, github_repository
    )
    if yaml.safe_load(last_changelog_stream).get("Entries"):
        raise RuntimeError("The last published journal snapshot is missing; restore its artifact before sending")
    if not base_run and not has_published_version(session, github_repository, most_recent):
        raise RuntimeError("The recovery baseline did not publish a version")
    return migration_baseline(session, github_repository, most_recent)
    # Arcane-Edit-End


# Arcane-Start
def github_session():
    github_token = os.environ["GITHUB_TOKEN"]
    session = requests.Session()
    session.headers["Authorization"] = f"Bearer {github_token}"
    session.headers["Accept"] = "application/vnd.github+json"
    session.headers["X-GitHub-Api-Version"] = "2022-11-28"
    return session


def same_origin(current, run):
    repo_id = (current.get("repository") or {}).get("id")
    return (repo_id is not None and (run.get("head_repository") or {}).get("id") == repo_id
            and run.get("event") == "workflow_dispatch"
            and run.get("workflow_url") == current["workflow_url"]
            and run.get("head_branch") == current["head_branch"])


def release_source(session, repository, current, selector):
    """Select the immutable packaged CL from a proven publication, never a rebuilt worktree."""
    match = re.fullmatch(r"([1-9][0-9]*)/([1-9][0-9]*)", selector)
    if not match:
        raise ValueError("Use source run ID/attempt, for example 12345/1")
    run_id, attempt = map(int, match.groups())
    run = get_current_run(session, repository, str(run_id))
    if (not same_origin(current, run) or run.get("status") != "completed"
            or run.get("head_sha") != os.environ["GITHUB_SHA"] or attempt > run["run_attempt"]
            or not has_published_version(session, repository, {**run, "run_attempt": attempt})):
        raise ValueError("The source must be a successful Publish version of this branch and exact revision")
    candidates = [a for a in artifacts(session, GITHUB_API_URL, repository, run_id)
                  if a["name"] == f"published-changelog-{attempt}" and not a.get("expired")]
    if len(candidates) != 1 or not isinstance(candidates[0].get("id"), int):
        raise RuntimeError("The source has no unique unexpired packaged journal")
    return run_id, candidates[0]["id"]


def has_published_version(session, repository, run):
    return any(step.get("name") == "Publish version" and step.get("conclusion") == "success"
               for step in attempt_steps(session, GITHUB_API_URL, repository, run["id"], run.get("run_attempt", 1)))


def previous_update_notice():
    attempt = int(os.environ.get("GITHUB_RUN_ATTEMPT", "1"))
    if attempt == 1:
        return False
    with github_session() as session:
        for i in range(1, attempt):
            for step in attempt_steps(session, GITHUB_API_URL, os.environ["GITHUB_REPOSITORY"], os.environ["GITHUB_RUN_ID"], i):
                if step["name"] == "Notify Discord about server update" and step.get("conclusion") not in (None, "skipped"):
                    if step["conclusion"] == "success":
                        return True
                    raise RuntimeError("The previous server-update ping is uncertain; check Discord before sending another")
    return False


def is_ancestor(sha, head):
    result = subprocess.run(["git", "merge-base", "--is-ancestor", sha, head],
                            capture_output=True, check=False)
    if result.returncode not in (0, 1):
        raise RuntimeError("Cannot verify published changelog ancestry; full Git history is required")
    return result.returncode == 0


def migration_baseline(session, repository, run):
    """The one-time migration excludes history already in the last proven deployment."""
    published = run["head_sha"]
    if not is_ancestor(published, os.environ["GITHUB_SHA"]):
        raise RuntimeError("Previous published revision is not an ancestor of this build")
    pulls = {}
    page = 1
    while True:
        response = session.get(f"{GITHUB_API_URL}/repos/{repository}/pulls",
            params={"state": "closed", "sort": "created",
                    "direction": "asc", "per_page": 100, "page": page}, timeout=30)
        response.raise_for_status()
        batch = response.json()
        pulls.update((pr["number"], pr["merge_commit_sha"]) for pr in batch if pr.get("merged_at"))
        if len(batch) < 100:
            break
        page += 1
    with open(os.environ.get("CHANGELOG_SNAPSHOT", CHANGELOG_FILE), encoding="utf-8-sig") as file:
        entries = yaml.safe_load(file)["Entries"]
    old = []
    for entry in entries:
        number = entry.get("prNumber")
        sha = pulls.get(number)
        if not sha:
            raise RuntimeError(f"Cannot determine the merge commit of changelog PR #{number}; check migration baseline")
        if is_ancestor(sha, published):
            old.append(entry)
    return yaml.safe_dump({"Entries": old}, allow_unicode=True)
# Arcane-End


def get_last_changelog_by_sha(
    sess: requests.Session, sha: str, github_repository: str
) -> str:
    """
    Use GitHub API to get the previous version of the changelog YAML (Actions builds are fetched with a shallow clone)
    """
    params = {
        "ref": sha,
    }
    headers = {"Accept": "application/vnd.github.raw"}

    resp = sess.get(
        f"{GITHUB_API_URL}/repos/{github_repository}/contents/{CHANGELOG_FILE}",
        headers=headers,
        params=params,
        timeout=30, # Arcane
    )
    # Arcane-Start: a successful build before introducing ArcaneChangelog.yml has no Arcane entries.
    if resp.status_code == 404:
        return "Entries: []"
    # Arcane-End
    resp.raise_for_status()
    return resp.text


def diff_changelog(
    old: dict[str, Any], cur: dict[str, Any]
) -> Iterable[ChangelogEntry]:
    """
    Find all new entries not present in the previous publish.
    """
    # Arcane-Edit-Start: recovered build entries can have different IDs from later committed entries.
    def key(entry):
        return entry.get("url") or entry["id"]
    current_by_id = {entry["id"]: entry for entry in cur["Entries"]}
    old_entry_ids = set()
    for previous in old["Entries"]:
        current = current_by_id.get(previous["id"])
        # Adding attribution to an unchanged legacy entry is not a rollback. An ID
        # alone is insufficient: recovered build snapshots can reuse it for another PR.
        if (not previous.get("url") and current and current.get("url")
                and all(previous.get(field) == current.get(field) for field in ("author", "time", "changes"))):
            old_entry_ids.add(key(current))
        else:
            old_entry_ids.add(key(previous))
    current_entry_ids = {key(entry) for entry in cur["Entries"]}
    if not old_entry_ids <= current_entry_ids:
        raise RuntimeError("The journal omits previously published PRs; refusing to reset the Discord baseline to an older or incomplete history")
    return (entry for entry in cur["Entries"] if key(entry) not in old_entry_ids)
    # Arcane-Edit-End


# Arcane-Start
def send_publish_notification() -> None:
    repository = os.environ.get("GITHUB_REPOSITORY")
    sha = os.environ.get("GITHUB_SHA")
    commit_url = f"https://github.com/{repository}/commit/{sha}" if repository and sha else None

    description = "Новая версия успешно опубликована на сервере."
    if sha:
        version = f"`{sha[:7]}`"
        if commit_url:
            version = f"[{version}]({commit_url})"
        description += f"\n\n**Версия:** {version}"

    embed = {
        "title": "✅ Сервер обновлён",
        "description": description,
        "color": int(os.environ.get("PUBLISH_EMBED_COLOR", "57F287"), 16),
        "footer": {"text": "Arcane | Deploy"},
    }
    if commit_url:
        embed["url"] = commit_url

    body = {"embeds": [embed], "allowed_mentions": {"parse": []}}
    role_id = os.environ.get("CHANGELOG_PUBLISH_ROLE_ID")
    if role_id:
        body["content"] = f"<@&{role_id}>"
        body["allowed_mentions"]["roles"] = [role_id]

    with requests.Session() as session:
        send_payload(session, body, allow_gallery_fallback=False)


# Arcane-End

# Arcane-Start
def send_card(session, payload):
    """Retry explicit rate limits only; an uncertain POST must not be replayed."""
    return send_payload(session, payload, allow_gallery_fallback=True)


def send_payload(session, payload, allow_gallery_fallback):
    payload = dict(payload)
    for key, env in (("username", "CHANGELOG_WEBHOOK_USERNAME"), ("avatar_url", "CHANGELOG_WEBHOOK_AVATAR_URL")):
        value = os.environ.get(env)
        if value:
            payload[key] = value
    try:
        parsed = urllib.parse.urlsplit(DISCORD_WEBHOOK_URL or "")
        port = parsed.port
    except ValueError:
        raise ValueError("DISCORD_WEBHOOK_URL must be a Discord HTTPS webhook") from None
    if parsed.username or parsed.password or port not in (None, 443) or parsed.scheme != "https" or parsed.hostname not in ("discord.com", "discordapp.com") or not re.fullmatch(r"/api(?:/v\d+)?/webhooks/\d+/[^/]+", parsed.path):
        raise ValueError("DISCORD_WEBHOOK_URL must be a Discord HTTPS webhook")
    query = dict(urllib.parse.parse_qsl(parsed.query))
    query.update(wait="true")
    if allow_gallery_fallback:
        query["with_components"] = "true"
    target = urllib.parse.urlunsplit(parsed._replace(query=urllib.parse.urlencode(query)))
    for attempt in range(6):
        try:
            response = session.post(target, json=payload, timeout=30, allow_redirects=False)
        except requests.RequestException:
            raise RuntimeError("Discord delivery could not be confirmed; inspect the channel before retrying") from None
        if response.status_code == 429 and attempt < 5:
            try:
                delay = float(response.json()["retry_after"])
            except (ValueError, TypeError, KeyError):
                raise RejectedDelivery("Discord returned an invalid rate-limit response") from None
            if not 0 <= delay <= 60:
                raise RejectedDelivery("Discord rate-limit delay exceeds the retry budget")
            time.sleep(max(delay, 0.05))
            continue
        if response.status_code == 400 and allow_gallery_fallback:
            fallback = link_fallback(payload)
            if fallback:
                print("Discord rejected a gallery; preserving its media as links")
                return fallback
        if 400 <= response.status_code < 500:
            raise RejectedDelivery(f"Discord rejected the changelog (HTTP {response.status_code})")
        if not 200 <= response.status_code < 300:
            raise RuntimeError(f"Discord rejected the changelog (HTTP {response.status_code})")
        try:
            message_id = response.json()["id"]
            if not isinstance(message_id, str) or not message_id.isdecimal():
                raise ValueError("Invalid Discord message ID")
        except (ValueError, KeyError, TypeError):
            raise RuntimeError("Discord returned no confirmed message ID; inspect the channel before retrying") from None
        return {"message_id": message_id}
# Arcane-End

if __name__ == "__main__":
    # Trauma - removed try catch so it can actually be debugged idiots
    main()
