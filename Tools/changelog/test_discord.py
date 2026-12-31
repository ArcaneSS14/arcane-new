"""Offline boundary checks; never send messages to a live webhook."""
import importlib
from pathlib import Path
import sys
import unittest
import tempfile
import json
import io
import os
import zipfile
from unittest.mock import Mock, MagicMock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
publisher = importlib.import_module("actions_changelogs_since_last_run")
from changelog.discord import render_entry, text_length, link_fallback, escape_text
from changelog.delivery import DeliveryState, RejectedDelivery
from changelog import delivery
from changelog.snapshot import verify_snapshot, wait_for_manifest


def response(status=200, data=None, links=None):
    result = Mock(status_code=status, links=links or {})
    result.json.return_value = data if data is not None else {"id": "123"}
    return result


def entry(**changes):
    return {"id": 1, "author": "Автор", "url": "https://github.com/ArcaneSS14/arcane-new/pull/42",
            "time": "2026-11-04T10:00:00+00:00", "changes": [{"type": "Fix", "message": "Исправлена ошибка."}], **changes}


class DiscordChangelogTest(unittest.TestCase):
    def test_russian_card_preserves_author_pr_and_experimental_label(self):
        card, = render_entry(entry(labels=["Intent: Experimental"]))
        text = "\n".join(c.get("content", "") for c in card["components"][0]["components"])
        for expected in ("Автор", "PR #42", "Исправлено", "Исправлена ошибка.", "Экспериментальные"):
            self.assertIn(expected, text)
        components = card["components"][0]["components"]
        self.assertEqual(components[0]["content"], "Автор: **Автор** · <t:1793786400:d> · [PR #42](https://github.com/ArcaneSS14/arcane-new/pull/42)")
        self.assertEqual([component["type"] for component in components], [10, 14, 10])
        self.assertNotIn("Изменения Arcane", text)
        self.assertNotIn("Журнал изменений", text)
        self.assertEqual(card["allowed_mentions"], {"parse": []})
        self.assertNotIn("content", card)
        self.assertNotIn("embeds", card)

    def test_category_sections_keep_author_order_and_group_only_neighbors(self):
        changes = [
            {"type": "Add", "message": "Сначала новинка"},
            {"type": "Add", "message": "Вторая новинка"},
            {"type": "Tweak", "message": "Изменение"},
            {"type": "Add", "message": "Ещё новинка"},
            {"type": "Unknown", "message": "Деталь"},
            {"type": None, "message": "Другая деталь"},
            {"type": "Fix", "message": "Мелкая правка"},
            {"type": "Remove", "message": "Удаление"},
        ]
        card, = render_entry(entry(changes=changes))
        box = card["components"][0]
        self.assertEqual(box["components"][2]["content"],
                         "### 🆕 Добавлено\n• Сначала новинка\n• Вторая новинка\n\n"
                         "### 🔧 Изменено\n• Изменение\n\n"
                         "### 🆕 Добавлено\n• Ещё новинка\n\n"
                         "### 📝 Прочее\n• Деталь\n• Другая деталь\n\n"
                         "### 🐛 Исправлено\n• Мелкая правка\n\n"
                         "### 🗑️ Удалено\n• Удаление")
        self.assertEqual(box["accent_color"], 0x9882CE)
        for changes, color in (([changes[0], changes[1]], 0x6ED18D),
                               ([changes[4], changes[5]], 0x9882CE), ([], 0x9882CE)):
            with self.subTest(changes=changes):
                self.assertEqual(next(render_entry(entry(changes=changes)))["components"][0]["accent_color"], color)

    def test_multiline_mixed_changes_keep_exact_text_across_continuations(self):
        first = "Главное изменение"
        details = "Список исправлений:\n  * Первый подпункт\n    - " + "Ж😀" * 2500 + "\n  * Последний подпункт @ник"
        changes = [
            {"type": "Add", "message": first},
            {"type": "Fix", "message": details},
            {"type": "Add", "message": "Следующая новинка"},
            {"type": "Tweak", "message": "Настройка"},
        ]
        cards = list(render_entry(entry(changes=changes)))
        bodies = []
        self.assertGreater(len(cards), 1)
        for i, card in enumerate(cards, 1):
            components = card["components"][0]["components"]
            bodies.append(components[2 if i == 1 else 0]["content"])
            self.assertLessEqual(text_length(bodies[-1]), 3000)
            self.assertLessEqual(sum(text_length(c.get("content", "")) for c in components), 4000)
            self.assertEqual([c["type"] for c in components], [10, 14, 10, 10] if i == 1 else [10, 10])
            self.assertEqual(components[-1]["content"], f"-# {i}/{len(cards)}")
            self.assertEqual("PR #42" in components[0]["content"], i == 1)
            self.assertEqual("Автор:" in components[0]["content"], i == 1)
        self.assertEqual("".join(bodies),
                         "### 🆕 Добавлено\n• " + first + "\n\n### 🐛 Исправлено\n• Список исправлений:\n"
                         + "\u00a0" * 2 + r"\* Первый подпункт" + "\n" + "\u00a0" * 4 + "- " + "Ж😀" * 2500
                         + "\n" + "\u00a0" * 2 + r"\* Последний подпункт " + escape_text("@ник")
                         + "\n\n### 🆕 Добавлено\n• Следующая новинка\n\n### 🔧 Изменено\n• Настройка")

    def test_long_unicode_changes_are_preserved_and_gallery_is_paginated(self):
        message = "Ж😀" * 6000
        media = [f"https://example.org/{i}.png" for i in range(23)]
        cards = list(render_entry(entry(changes=[{"type": "Add", "message": message}], media=media)))
        rendered = ""
        seen_media = []
        for index, card in enumerate(cards):
            components = card["components"][0]["components"]
            text = "".join(c.get("content", "") for c in components)
            self.assertLessEqual(text_length(text), 4000)
            body = components[2 if index == 0 else 0]
            if body["type"] == 10 and not body["content"].startswith("-#"):
                rendered += body["content"]
            for component in components:
                if component["type"] == 12:
                    self.assertLessEqual(len(component["items"]), 10)
                    seen_media.extend(item["media"]["url"] for item in component["items"])
        self.assertEqual(rendered, "### 🆕 Добавлено\n• " + message)
        self.assertEqual(seen_media, media)

    def test_media_fallback_keeps_all_links_and_text(self):
        links = ["https://example.org/" + "x" * 1850 + str(i) for i in range(10)]
        card, = render_entry(entry(media=links))
        fallbacks = link_fallback(card)
        text = "\n".join(c.get("content", "") for p in fallbacks for c in p["components"][0]["components"])
        self.assertIn("Исправлена ошибка.", text)
        self.assertEqual(text.count("PR #42"), 1)
        self.assertEqual(text.count("Автор:"), 1)
        for link in links:
            self.assertIn(link, text)
        for p in fallbacks:
            self.assertLessEqual(sum(text_length(c.get("content", "")) for c in p["components"][0]["components"]), 4000)

    def test_media_fallback_never_splits_an_individual_url(self):
        links = ["https://example.org/" + "a" * 1180, "https://example.org/" + "b" * 1880]
        fallbacks = link_fallback(next(render_entry(entry(media=links))))
        texts = ["\n".join(c.get("content", "") for c in p["components"][0]["components"]) for p in fallbacks]
        for url in links:
            self.assertTrue(any(f"<{url}>" in text for text in texts))
        self.assertTrue(all(text_length(text) <= 4000 for text in texts))

    def test_media_only_continuation_keeps_one_counter_without_empty_fallback_message(self):
        original = entry(media=[f"https://example.org/{i}.png" for i in range(23)])
        cards = list(render_entry(original))
        self.assertEqual(len(cards), 3)
        components = cards[1]["components"][0]["components"]
        self.assertEqual([c["type"] for c in components], [12, 10])
        self.assertEqual(components[-1]["content"], "-# 2/3")
        fallback, = link_fallback(cards[1])
        texts = [c["content"] for c in fallback["components"][0]["components"]]
        self.assertEqual(texts[-1], "-# 2/3")
        self.assertIn(original["media"][10], texts[0])
        self.assertNotIn("PR #42", texts[0])
        with tempfile.TemporaryDirectory() as directory:
            state = DeliveryState(Path(directory) / "delivery.json")
            send = Mock(return_value=None)
            state.deliver_entry(original, render_entry, send)
            state.finish()
            self.assertEqual(send.call_count, 3)
            self.assertTrue(any(message["heading"].endswith("(2/3)") for message in state.messages.values()))

    def test_identical_continuations_from_distinct_prs_have_distinct_receipts(self):
        first = entry(changes=[{"type": "Fix", "message": "Ж😀" * 2500}])
        second = {**first, "id": 2, "url": "https://github.com/ArcaneSS14/arcane-new/pull/43"}
        plans = [list(render_entry(value)) for value in (first, second)]
        self.assertEqual(plans[0][1]["components"][0]["components"], plans[1][1]["components"][0]["components"])
        self.assertNotEqual(plans[0][1]["components"][0]["id"], plans[1][1]["components"][0]["id"])
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            state = DeliveryState(filename)
            send = Mock(return_value=None)
            for value in (first, second):
                state.deliver_entry(value, render_entry, send)
            state.finish()
            self.assertEqual(send.call_count, sum(map(len, plans)))
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text()))
            for value in (first, second):
                restored.deliver_entry(value, render_entry, send)
            self.assertEqual(send.call_count, sum(map(len, plans)))

    def test_legacy_frozen_plans_with_shared_media_keep_distinct_fallback_receipts(self):
        link = "https://example.org/shared.png"
        entries = [entry(id=number, url=f"https://github.com/ArcaneSS14/arcane-new/pull/{number}")
                   for number in (42, 43)]
        plans = {}
        expected = []
        for original in entries:
            url = original["url"]
            header = {"type": 10, "content": f"## Изменения Arcane · [PR #{original['id']}]({url})\n-# Автор: **Автор** · <t:1793786400:d>"}
            components = [
                header,
                {"type": 14, "divider": True, "spacing": 1},
                {"type": 10, "content": "### 🐛 Исправлено\n• Исправлена ошибка."},
                {"type": 12, "items": [{"media": {"url": link}, "description": "Медиа к изменению"}]},
                {"type": 10, "content": "-# Arcane Station · Журнал изменений"},
            ]
            box = {"type": 17, "accent_color": 0xD1BA6E, "components": components}
            original_payload = {"flags": 1 << 15, "allowed_mentions": {"parse": []}, "components": [box]}
            plans[url] = [original_payload]
            expected.extend([
                original_payload,
                {**original_payload, "components": [{**box, "components": [c for c in components if c["type"] != 12]}]},
                {**original_payload, "components": [{**box, "components": [header, {"type": 10, "content": f"### Медиа к изменению\n<{link}>"}]}]},
            ])
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            old_state = DeliveryState(filename)
            old_state.planned = plans
            old_state.prepared = True
            old_state.save()
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text()))
            send = Mock(side_effect=lambda payload: link_fallback(payload) or None)
            for original in entries:
                restored.deliver_entry(original, render_entry, send)
            restored.finish()
            self.assertEqual(send.call_count, len(expected))
            self.assertEqual([call.args[0] for call in send.call_args_list], expected)
            self.assertTrue(all(delivery.payload_key(payload) in restored.confirmed for payload in expected))
            retry = DeliveryState(filename)
            retry.absorb(json.loads(filename.read_text()))
            for original in entries:
                retry.deliver_entry(original, render_entry, send)
            self.assertEqual(send.call_count, len(expected))

    def test_identical_body_fallbacks_from_different_pages_have_distinct_receipts(self):
        original = entry(changes=[{"type": "Fix", "message": "a" * 14000}],
                         media=[f"https://example.org/{i}.png" for i in range(40)])
        cards = list(render_entry(original))
        first = link_fallback(cards[1])[0]["components"][0]
        second = link_fallback(cards[2])[0]["components"][0]
        self.assertEqual(first["components"][0]["content"], second["components"][0]["content"])
        self.assertNotEqual(first["components"][0]["id"], second["components"][0]["id"])

    def test_long_escaped_author_list_is_preserved_across_pages(self):
        author = "😀Имя_*@Автор[1], " * 1500 + "ПоследнийАвтор"
        cards = list(render_entry(entry(author=author)))
        body = "".join(card["components"][0]["components"][2 if index == 0 else 0]["content"]
                       for index, card in enumerate(cards))
        self.assertIn(escape_text(author), body)
        for card in cards:
            self.assertLessEqual(sum(text_length(c.get("content", "")) for c in card["components"][0]["components"]), 4000)

    def test_failed_and_foreign_branch_runs_are_not_publication_baselines(self):
        current = {"id": 9, "created_at": "2026-11-04", "head_branch": "master", "workflow_url": "https://api.github.com/workflows/1", "repository": {"id": 7}}
        def run(id, conclusion="success", branch="master"):
            return {"id": id, "status": "completed", "conclusion": conclusion, "head_branch": branch, "created_at": f"2026-11-0{id}",
                    "workflow_url": current["workflow_url"], "event": "workflow_dispatch", "head_repository": {"id": 7}}
        session = Mock()
        session.get.side_effect = [response(data={"workflow_runs": [run(3, "failure"), run(2, branch="testing"),
                                  {**run(4), "event": "pull_request"}, {**run(5), "head_repository": {"id": 8}}]}, links={"next": {"url": "https://api.github.com/page2"}}),
            response(data={"workflow_runs": [run(1)]})]
        self.assertEqual([run["id"] for run in publisher.get_past_runs(session, current)], [1])

    @patch.dict(os.environ, {"GITHUB_SHA": "release"})
    def test_recovery_requires_the_verified_run_attempt_and_immutable_snapshot(self):
        current = {"repository": {"id": 7}, "head_branch": "master", "workflow_url": "wf"}
        run = {"id": 8, "run_attempt": 2, "head_sha": "release", "status": "completed", "event": "workflow_dispatch",
               "head_branch": "master", "workflow_url": "wf", "head_repository": {"id": 7}}
        artifact = {"name": "published-changelog-1", "id": 81}
        for change, saved, published, expected in (
                ({}, [artifact], True, (8, 81)), ({"head_sha": "other"}, [artifact], True, None),
                ({"head_branch": "other"}, [artifact], True, None), ({"workflow_url": "other"}, [artifact], True, None),
                ({"event": "pull_request"}, [artifact], True, None), ({"head_repository": {"id": 9}}, [artifact], True, None),
                ({}, [artifact], False, None), ({}, [{**artifact, "expired": True}], True, None),
                ({}, [{**artifact, "name": "published-changelog-2"}], True, None)):
            with self.subTest(change=change, saved=saved, published=published), \
                 patch.object(publisher, "get_current_run", return_value={**run, **change}), \
                 patch.object(publisher, "has_published_version", return_value=published) as proof, \
                 patch.object(publisher, "artifacts", return_value=saved):
                if expected:
                    self.assertEqual(publisher.release_source(Mock(), "arcane/new", current, "8/1"), expected)
                    self.assertEqual(proof.call_args.args[2]["run_attempt"], 1)
                else:
                    with self.assertRaises((ValueError, RuntimeError)):
                        publisher.release_source(Mock(), "arcane/new", current, "8/1")

    @patch.dict(os.environ, {"GITHUB_RUN_ATTEMPT": "2", "GITHUB_REPOSITORY": "arcane/new", "GITHUB_RUN_ID": "8"})
    def test_server_update_ping_is_not_blindly_replayed_on_a_changelog_retry(self):
        with patch.object(publisher, "github_session", return_value=MagicMock()):
            for outcome, expected in (("skipped", False), ("success", True), ("failure", None)):
                with self.subTest(outcome=outcome), patch.object(publisher, "attempt_steps", return_value=[
                        {"name": "Notify Discord about server update", "conclusion": outcome}]):
                    if expected is None:
                        with self.assertRaisesRegex(RuntimeError, "uncertain"):
                            publisher.previous_update_notice()
                    else:
                        self.assertEqual(publisher.previous_update_notice(), expected)

    def test_journal_absent_before_migration_has_no_entries(self):
        session = Mock()
        session.get.return_value = response(404)
        self.assertEqual(publisher.get_last_changelog_by_sha(session, "old-sha", "ArcaneSS14/arcane-new"), "Entries: []")

    @patch.object(publisher, "DISCORD_WEBHOOK_URL", "https://discord.com/api/webhooks/123/test-token?thread_id=456")
    def test_rejected_gallery_falls_back_and_preserves_thread(self):
        card, = render_entry(entry(media=["https://example.org/a.png"]))
        session = Mock()
        session.post.side_effect = [response(400), response(), response()]
        with tempfile.TemporaryDirectory() as directory:
            DeliveryState(Path(directory) / "delivery.json").deliver(card, lambda p: publisher.send_card(session, p))
        self.assertEqual(session.post.call_count, 3)
        target = session.post.call_args.args[0]
        self.assertIn("thread_id=456", target)
        self.assertIn("wait=true", target)
        self.assertIn("with_components=true", target)

    @patch.object(publisher, "DISCORD_WEBHOOK_URL", "https://discord.com/api/webhooks/123/test-token")
    def test_timeout_is_not_retried_and_does_not_expose_webhook(self):
        session = Mock()
        session.post.side_effect = publisher.requests.Timeout("test-token")
        with self.assertRaises(RuntimeError) as result:
            publisher.send_card(session, next(render_entry(entry())))
        self.assertEqual(session.post.call_count, 1)
        self.assertNotIn("test-token", str(result.exception))

    @patch.object(publisher, "DISCORD_WEBHOOK_URL", "https://discord.com/api/webhooks/123/test-token")
    @patch.object(publisher.time, "sleep")
    def test_explicit_rate_limit_is_retried(self, sleep):
        session = Mock()
        session.post.side_effect = [response(429, {"retry_after": 0.1}), response()]
        publisher.send_card(session, next(render_entry(entry())))
        self.assertEqual(session.post.call_count, 2)
        sleep.assert_called_once_with(0.1)

    def test_confirmed_delivery_is_skipped_after_restoring_receipts(self):
        payload = next(render_entry(entry()))
        send = Mock(return_value=None)
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            first = DeliveryState(filename)
            first.deliver(payload, send)
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text()))
            restored.deliver(payload, send)
            self.assertEqual(send.call_count, 1)

    def test_uncertain_delivery_is_not_blindly_replayed(self):
        payload = next(render_entry(entry()))
        send = Mock(side_effect=RuntimeError("connection lost after POST"))
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            state = DeliveryState(filename)
            with self.assertRaises(RuntimeError):
                state.deliver(payload, send)
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text()))
            with self.assertRaisesRegex(RuntimeError, "uncertain"):
                restored.deliver(payload, send)
            self.assertEqual(send.call_count, 1)

    def test_partial_fallback_resumes_without_repeating_confirmed_messages(self):
        payload = next(render_entry(entry(media=["https://example.org/a.png"])))
        fallbacks = link_fallback(payload)
        send = Mock(side_effect=[fallbacks, None, RejectedDelivery("HTTP 429")])
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            state = DeliveryState(filename)
            with self.assertRaises(RejectedDelivery):
                state.deliver(payload, send)
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text()))
            replay = Mock(return_value={"message_id": "456"})
            restored.deliver(payload, replay)
            self.assertEqual(replay.call_count, 1)
            self.assertEqual(replay.call_args.args[0], fallbacks[1])

    def test_published_diff_uses_pr_identity_instead_of_reassigned_ids(self):
        old = {"Entries": [entry(id=1)]}
        current = {"Entries": [entry(id=50), entry(id=51, url="https://github.com/ArcaneSS14/arcane-new/pull/43")]}
        self.assertEqual([e["id"] for e in publisher.diff_changelog(old, current)], [51])

    def test_adding_url_to_an_unchanged_legacy_entry_does_not_resend_it(self):
        old = {"Entries": [entry(url=None)]}
        new = {"Entries": [entry(), entry(id=2, url="https://github.com/ArcaneSS14/arcane-new/pull/43")]}
        self.assertEqual([e["id"] for e in publisher.diff_changelog(old, new)], [2])
        changed = entry(changes=[{"type": "Add", "message": "A different PR"}])
        with self.assertRaisesRegex(RuntimeError, "previously published PRs"):
            publisher.diff_changelog(old, {"Entries": [changed]})

    @patch.object(publisher, "DISCORD_WEBHOOK_URL", "https://discord.com/api/webhooks/123/test-token")
    def test_success_without_a_valid_message_id_remains_uncertain(self):
        for data in ({}, {"id": "invalid"}, {"id": 123}, {"id": ""}):
            with self.subTest(data=data), tempfile.TemporaryDirectory() as directory:
                session = Mock()
                session.post.return_value = response(data=data)
                state = DeliveryState(Path(directory) / "state.json")
                with self.assertRaisesRegex(RuntimeError, "no confirmed message ID"):
                    state.deliver(next(render_entry(entry())), lambda p: publisher.send_card(session, p))
                self.assertFalse(state.confirmed)
                self.assertEqual(len(state.pending), 1)

    def test_rerun_of_an_older_build_cannot_reset_the_delivered_history(self):
        previous = {"Entries": [entry(), entry(id=2, url="https://github.com/ArcaneSS14/arcane-new/pull/43")]}
        with self.assertRaisesRegex(RuntimeError, "previously published PRs"):
            publisher.diff_changelog(previous, {"Entries": [entry()]})

    def test_old_run_rerun_uses_current_attempt_time_for_baseline(self):
        current = {"id": 1, "created_at": "2026-10-01", "run_started_at": "2026-11-04", "head_branch": "master", "workflow_url": "https://api.github.com/workflows/1", "repository": {"id": 7}}
        previous = {"id": 2, "created_at": "2026-11-02", "updated_at": "2026-11-03", "status": "completed", "conclusion": "success", "head_branch": "master",
                    "event": "workflow_dispatch", "head_repository": {"id": 7}, "workflow_url": current["workflow_url"]}
        session = Mock()
        session.get.return_value = response(data={"workflow_runs": [previous]})
        self.assertEqual([run["id"] for run in publisher.get_past_runs(session, current)], [2])

    def test_snapshot_uses_the_actual_packaged_journal(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            archive = root / "SS14.Client.zip"
            source = root / "journal.yml"
            destination = root / "receipt" / "ArcaneChangelog.yml"
            source.write_bytes(b"Name: Arcane\nEntries: []")
            with zipfile.ZipFile(archive, "w") as client:
                client.writestr("Changelog/ArcaneChangelog.yml", source.read_bytes())
            verify_snapshot(archive, source, destination)
            self.assertEqual(destination.read_bytes(), source.read_bytes())
            source.write_bytes(b"Name: Arcane\nEntries: [{id: 1}]")
            with self.assertRaisesRegex(RuntimeError, "differs"):
                verify_snapshot(archive, source, destination)
            with zipfile.ZipFile(archive, "w") as client:
                client.writestr("Changelog/Other.yml", source.read_bytes())
            with self.assertRaisesRegex(RuntimeError, "must contain one"):
                verify_snapshot(archive, source, destination)

    def test_manifest_waits_for_exact_version_and_public_urls(self):
        session = Mock()
        build = {"client": {"url": "https://cdn.example/client.zip"},
                 "server": {"linux-x64": {"url": "https://cdn.example/server.zip"}}}
        session.get.side_effect = [
            response(data={"builds": {"old": build}}),
            response(data={"builds": {"expected": {**build, "client": {"url": "https://other.example/client.zip"}}}}),
            response(data={"builds": {"expected": build}})
        ]
        sleep = Mock()
        wait_for_manifest(session, "https://cdn.example/", "arcane", "expected", sleep)
        self.assertEqual(session.get.call_count, 3)
        self.assertEqual(sleep.call_count, 2)
        self.assertFalse(session.get.call_args.kwargs["allow_redirects"])

    def test_artifact_reads_only_the_expected_snapshot(self):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, "w") as archive:
            archive.writestr("ArcaneChangelog.yml", "Entries: []")
            archive.writestr("../unexpected.txt", "never extracted")
        downloaded = MagicMock(status_code=200)
        downloaded.__enter__.return_value = downloaded
        downloaded.iter_content.return_value = [stream.getvalue()]
        session = Mock()
        session.get.return_value = downloaded
        self.assertEqual(delivery.read_artifact(session, {"archive_download_url": "https://api.github.com/archive"}, "ArcaneChangelog.yml"), "Entries: []")

    @patch.dict(os.environ, {"GITHUB_REPOSITORY": "ArcaneSS14/arcane-new", "GITHUB_RUN_ID": "2", "GITHUB_TOKEN": "test"}, clear=True)
    def test_baseline_comes_from_the_packaged_artifact_not_git_yaml(self):
        current = {"id": 2, "created_at": "2026-11-04", "head_branch": "master"}
        previous = {"id": 1, "created_at": "2026-11-03", "conclusion": "success"}
        with patch.object(publisher, "get_current_run", return_value=current), \
             patch.object(publisher, "get_past_runs", return_value=iter([previous])), \
             patch.object(publisher, "artifacts", return_value=[{"name": "published-changelog-1", "created_at": "2026-11-03"}, {"name": "changelog-delivery-1", "created_at": "2026-11-03"}]), \
             patch.object(publisher, "read_artifact", side_effect=['{"complete": true}', "Entries: []"]), \
             patch.object(publisher, "get_last_changelog_by_sha") as git_yaml:
            self.assertEqual(publisher.get_last_changelog(), "Entries: []")
            git_yaml.assert_not_called()

    @patch.dict(os.environ, {"GITHUB_REPOSITORY": "ArcaneSS14/arcane-new", "GITHUB_RUN_ID": "3", "GITHUB_TOKEN": "test"}, clear=True)
    def test_skipped_publish_is_not_the_baseline(self):
        current = {"id": 3, "created_at": "2026-11-05", "head_branch": "master"}
        skipped = {"id": 2, "created_at": "2026-11-04", "conclusion": "success", "head_sha": "skipped"}
        delivered = {"id": 1, "created_at": "2026-11-03", "conclusion": "failure"}
        with patch.object(publisher, "get_current_run", return_value=current), \
             patch.object(publisher, "get_past_runs", return_value=iter([skipped, delivered])), \
             patch.object(publisher, "artifacts", side_effect=[[], [{"name": "published-changelog-1", "created_at": "2026-11-03"}, {"name": "changelog-delivery-1", "created_at": "2026-11-03"}]]), \
             patch.object(publisher, "read_artifact", side_effect=['{"complete": true}', "Entries: []"]), \
             patch.object(publisher, "get_last_changelog_by_sha", return_value="Entries: [{id: 1}]"):
            self.assertEqual(publisher.get_last_changelog(), "Entries: []")

    @patch.dict(os.environ, {"GITHUB_REPOSITORY": "ArcaneSS14/arcane-new", "GITHUB_RUN_ID": "3", "GITHUB_TOKEN": "test", "CHANGELOG_BASE_RUN_ID": "1"}, clear=True)
    def test_manual_baseline_skips_unreadable_baseline_receipt_but_checks_newer_runs(self):
        current = {"id": 4, "created_at": "2026-12-27", "head_branch": "master", "workflow_url": "wf", "status": "in_progress", "repository": {"id": 7}}
        newer = {"id": 2, "created_at": "2026-12-26T09:00:00Z", "updated_at": "2026-12-26T10:00:00Z", "status": "completed"}
        later = {**newer, "id": 3, "updated_at": "2026-12-26T11:00:00Z"}
        baseline = {"id": 1, "created_at": "2026-12-25T01:00:00Z", "updated_at": "2026-12-26T20:00:00Z",
                    "head_branch": "master", "workflow_url": "wf", "status": "completed",
                    "event": "workflow_dispatch", "head_repository": {"id": 7}, "run_attempt": 2}
        first_receipt = {"id": 11, "name": "changelog-delivery-1", "created_at": "2026-12-25T02:00:00Z", "expired": True}
        snapshot = {"id": 10, "name": "published-changelog-1", "created_at": "2026-12-25T01:30:00Z"}
        second = {"id": 21, "name": "changelog-delivery-1", "created_at": "2026-12-26T09:30:00Z"}
        third = {"id": 31, "name": "changelog-delivery-1", "created_at": "2026-12-26T10:30:00Z"}
        same_run_retry = {"id": 12, "name": "changelog-delivery-2", "created_at": "2026-12-26T19:30:00Z"}
        for saved_baseline, retry_receipt, later_complete, missing_attempt_time in (
                (True, False, False, False), (False, False, False, False),
                (True, True, False, False), (True, False, True, False), (True, True, True, False),
                (False, False, False, True)):
            with self.subTest(saved_baseline=saved_baseline, retry_receipt=retry_receipt, later_complete=later_complete,
                              missing_attempt_time=missing_attempt_time):
                state = DeliveryState("unused.json")
                saved = {1: [snapshot] + ([first_receipt] if saved_baseline else []) + ([same_run_retry] if retry_receipt else []),
                         2: [second], 3: [third] if later_complete else []}
                def list_artifacts(session, api, repo, id):
                    return saved[id]
                def read(session, artifact, name):
                    if name == "ArcaneChangelog.yml":
                        self.assertEqual(artifact["id"], 10)
                        return "Entries: []"
                    self.assertNotEqual(artifact["id"], 11, "The verified expired baseline receipt must not be opened")
                    if artifact["id"] == 21:
                        return json.dumps({"prepared": True, "complete": later_complete, "confirmed": ["X"], "pending": [] if later_complete else ["Y"]})
                    if artifact["id"] == 31:
                        return json.dumps({"prepared": True, "complete": True, "confirmed": ["Z"]})
                    return json.dumps({"prepared": True, "confirmed": ["X", "Y"], "pending": ["Z"]})
                def steps(session, api, repo, run_id, attempt):
                    if run_id == 1 and attempt == 1:
                        return [{"name": "Publish version", "conclusion": "success"},
                                {"name": "Publish changelog (Discord)", "conclusion": "success",
                                 "completed_at": None if missing_attempt_time else "2026-12-25T01:59:00Z"}]
                    # Rerunning the publication fails (e.g. 409); its latest timestamp must not move A/1.
                    return [{"name": "Publish version", "conclusion": "failure"},
                            {"name": "Publish changelog (Discord)", "conclusion": "skipped"}]
                with patch.object(publisher, "get_current_run", side_effect=[current, baseline]), \
                     patch.object(publisher, "get_past_runs", return_value=[newer, baseline, *([later] if later_complete else [])]), \
                     patch.object(publisher, "artifacts", side_effect=list_artifacts), \
                     patch.object(delivery, "artifacts", side_effect=list_artifacts), \
                     patch.object(publisher, "read_artifact", side_effect=read), \
                     patch.object(delivery, "read_artifact", side_effect=read), \
                     patch.object(publisher, "attempt_steps", side_effect=steps), \
                     patch.object(delivery, "attempt_steps", side_effect=steps):
                    if later_complete or missing_attempt_time:
                        with self.assertRaisesRegex(RuntimeError, "newer complete" if later_complete else "completion time"):
                            publisher.get_last_changelog(state)
                    else:
                        self.assertEqual(publisher.get_last_changelog(state), "Entries: []")
                        self.assertEqual(state.confirmed, {"X", "Y"} if retry_receipt else {"X"})
                        self.assertEqual(state.pending, {"Z"} if retry_receipt else {"Y"})

    @patch.dict(os.environ, {"GITHUB_REPOSITORY": "ArcaneSS14/arcane-new", "GITHUB_RUN_ID": "2", "GITHUB_TOKEN": "test", "CHANGELOG_BASE_RUN_ID": "1"}, clear=True)
    def test_manual_baseline_requires_successful_publish_version(self):
        current = {"id": 2, "created_at": "2026-12-27", "head_branch": "master", "workflow_url": "wf", "status": "in_progress", "repository": {"id": 7}}
        baseline = {"id": 1, "created_at": "2026-12-26", "head_branch": "master", "workflow_url": "wf", "status": "completed",
                    "event": "workflow_dispatch", "head_repository": {"id": 7}}
        with patch.object(publisher, "get_current_run", side_effect=[current, baseline]), \
             patch.object(publisher, "get_past_runs", return_value=[baseline]), \
             patch.object(publisher, "has_published_version", return_value=False), \
             patch.object(publisher, "read_artifact") as artifact:
            with self.assertRaisesRegex(RuntimeError, "did not publish"):
                publisher.get_last_changelog()
            artifact.assert_not_called()

    @patch.dict(os.environ, {"GITHUB_REPOSITORY": "ArcaneSS14/arcane-new", "GITHUB_RUN_ID": "4", "GITHUB_TOKEN": "test"}, clear=True)
    def test_recovery_uses_completed_attempt_not_rerun_timestamp(self):
        def run(id, created, updated, attempt=1):
            return {"id": id, "created_at": created, "updated_at": updated, "status": "completed",
                    "head_sha": str(id), "run_attempt": attempt, "head_branch": "master"}
        old = run(1, "2026-11-01", "2026-11-06", 2)
        delivered = run(2, "2026-11-03", "2026-11-04")
        legacy = run(3, "2026-10-01", "2026-11-07", 2)
        current = run(4, "2026-11-08", "2026-11-08")
        def artifact(kind, date, run_id):
            return {"name": f"{kind}-1", "created_at": date, "run": run_id}
        saved = {
            1: [artifact("changelog-delivery", "2026-11-02", 1), artifact("published-changelog", "2026-11-02", 1)],
            2: [artifact("changelog-delivery", "2026-11-03", 2), artifact("published-changelog", "2026-11-03", 2)],
            3: [],
        }
        def read(session, artifact, name):
            if name == "ArcaneChangelog.yml":
                self.assertEqual(artifact["run"], 2)
                return "Entries: [{id: 42}]"
            return json.dumps({"prepared": True, "complete": artifact["run"] == 2,
                               "pending": ["X"] if artifact["run"] == 1 else [], "confirmed": []})
        session = Mock()
        session.headers = {}
        def get(url, **kwargs):
            if "/contents/" in url:
                return response(404)
            return response(data={"jobs": [{"steps": [{"name": "Publish changelog (Discord)", "conclusion": "skipped"}]}]})
        session.get.side_effect = get
        def list_artifacts(session, api, repo, id):
            return saved[id]
        for old_complete, runs in ((False, [old, delivered]), (True, [old, delivered]), (False, [old, delivered, legacy])):
            with self.subTest(old_complete=old_complete, legacy=legacy in runs), \
                 patch.object(publisher.requests, "Session", return_value=session), \
                 patch.object(publisher, "get_current_run", return_value=current), \
                 patch.object(publisher, "get_past_runs", return_value=runs), \
                 patch.object(publisher, "artifacts", side_effect=list_artifacts), \
                 patch.object(delivery, "artifacts", side_effect=list_artifacts), \
                 patch.object(publisher, "read_artifact", side_effect=lambda s, a, n:
                              '{"complete": true}' if old_complete and a["run"] == 1 and n == "delivery.json" else read(s, a, n)), \
                 patch.object(delivery, "read_artifact", side_effect=read), \
                 patch.object(publisher, "get_last_changelog_by_sha", side_effect=lambda s, sha, repo:
                              "Entries: []" if sha == "3" else "Entries: [{id: 42}]"), \
                 patch.object(publisher, "has_published_version", return_value=True), \
                 patch.object(publisher, "migration_baseline", side_effect=AssertionError("Legacy must not override delivery")):
                state = DeliveryState("unused.json")
                self.assertEqual(publisher.get_last_changelog(state), "Entries: [{id: 42}]")
                self.assertFalse(state.pending)

    def test_older_snapshot_cannot_discard_started_delivery_plan(self):
        original = entry()
        with tempfile.TemporaryDirectory() as directory:
            journal = Path(directory) / "snapshot.yml"
            journal.write_text("Entries: []")
            state = DeliveryState(Path(directory) / "delivery.json")
            cards = list(render_entry(original))
            state.planned = {original["url"]: cards}
            state.prepared = True
            send = Mock()
            with patch.dict(os.environ, {"CHANGELOG_SNAPSHOT": str(journal),
                                       "CHANGELOG_DELIVERY_STATE": str(state.filename)}, clear=True), \
                 patch.object(publisher, "DISCORD_WEBHOOK_URL", "test"), \
                 patch.object(publisher, "DeliveryState", return_value=state), \
                 patch.object(publisher, "get_last_changelog", return_value="Entries: []"), \
                 patch.object(publisher, "send_card", send):
                with self.assertRaisesRegex(RuntimeError, "omits.*delivery plan"):
                    publisher.main()
                self.assertFalse(state.complete)
                send.assert_not_called()
            # Even a plan absent from diff (e.g. operator-selected baseline) must not be discarded.
            with self.assertRaisesRegex(RuntimeError, "plans are incomplete"):
                state.finish()
            state.confirmed.add(delivery.payload_key(cards[0]))
            state.finish()
            self.assertTrue(state.complete)

    def test_rate_limit_outside_retry_budget_is_rejected_not_uncertain(self):
        payload = next(render_entry(entry()))
        for data in ({"retry_after": 65}, {}):
            with self.subTest(data=data), tempfile.TemporaryDirectory() as directory:
                state = DeliveryState(Path(directory) / "delivery.json")
                session = Mock()
                session.post.return_value = response(429, data)
                with patch.object(publisher, "DISCORD_WEBHOOK_URL", "https://discord.com/api/webhooks/1/test"):
                    with self.assertRaises(RejectedDelivery):
                        state.deliver(payload, lambda card: publisher.send_card(session, card))
                self.assertEqual(state.pending, set())
                session.post.assert_called_once()

    def test_no_new_entries_does_not_send_messages(self):
        self.assertEqual(list(publisher.diff_changelog({"Entries": [entry()]}, {"Entries": [entry()]})), [])

    @patch.dict(os.environ, {"GITHUB_SHA": "current"}, clear=True)
    def test_migration_excludes_only_changes_already_in_verified_published_revision(self):
        session = Mock()
        prs = [
            {"number": 42, "merged_at": "2026-11-04", "merge_commit_sha": "old", "base": {"ref": "master"}},
            {"number": 43, "merged_at": "2026-11-05", "merge_commit_sha": "new", "base": {"ref": "feature"}, "stack": {"base": {"ref": "master"}}},
            {"number": 44, "merged_at": "2026-11-04", "merge_commit_sha": "old-stacked", "base": {"ref": "feature"}, "stack": {"base": {"ref": "master"}}}]
        def list_pulls(url, params, timeout):
            base = params.get("base")
            return response(data=[pr for pr in prs if base is None or pr["base"]["ref"] == base])
        session.get.side_effect = list_pulls
        with tempfile.TemporaryDirectory() as directory:
            journal = Path(directory) / "ArcaneChangelog.yml"
            import yaml
            old = entry(prNumber=42)
            new = entry(prNumber=43, url="https://github.com/ArcaneSS14/arcane-new/pull/43")
            old_stacked = entry(prNumber=44, url="https://github.com/ArcaneSS14/arcane-new/pull/44")
            journal.write_text(yaml.safe_dump({"Entries": [old, new, old_stacked]}))
            with patch.object(publisher, "CHANGELOG_FILE", str(journal)), \
                 patch.object(publisher, "is_ancestor", side_effect=[True, True, False, True]):
                result = publisher.migration_baseline(session, "ArcaneSS14/arcane-new", {"head_sha": "published", "head_branch": "master"})
            self.assertEqual(yaml.safe_load(result)["Entries"], [old, old_stacked])

    def test_older_receipt_cannot_hide_a_missing_later_attempt(self):
        run = {"id": 5, "run_attempt": 2, "status": "completed"}
        saved = [{"name": "changelog-delivery-1", "created_at": "2026-11-01"}]
        session = Mock()
        session.get.return_value = response(data={"jobs": [{"steps": [{"name": "Publish changelog (Discord)", "conclusion": "failure"}]}]})
        with tempfile.TemporaryDirectory() as directory, \
             patch.object(delivery, "artifacts", return_value=saved), \
             patch.object(delivery, "read_artifact", return_value='{"prepared": true, "confirmed": ["old"], "pending": []}'):
            state = DeliveryState(Path(directory) / "delivery.json")
            with self.assertRaisesRegex(RuntimeError, "no receipt"):
                delivery.restore_receipts(session, "https://api.github.com", "ArcaneSS14/arcane-new", [run], state)

    def test_baseline_cutoff_preserves_later_uncertainty(self):
        run = {"id": 5, "run_attempt": 2, "status": "completed"}
        saved = [{"name": f"changelog-delivery-{i}", "created_at": f"2026-11-0{i*2}"} for i in (1, 2)]
        with patch.object(delivery, "artifacts", return_value=saved), \
             patch.object(delivery, "read_artifact", return_value='{"prepared": true, "pending": ["later"]}'):
            state = DeliveryState("unused.json")
            delivery.restore_receipts(Mock(), "https://api.github.com", "ArcaneSS14/arcane-new", [run], state,
                                      after=("2026-11-03", 0))
            self.assertEqual(state.pending, {"later"})

    def test_preflight_failure_preserves_the_previous_attempts_confirmations(self):
        run = {"id": 5, "run_attempt": 2, "status": "completed"}
        saved = [{"name": f"changelog-delivery-{i}", "created_at": f"2026-11-0{i}"} for i in (1, 2)]
        with tempfile.TemporaryDirectory() as directory, \
             patch.object(delivery, "artifacts", return_value=saved), \
             patch.object(delivery, "read_artifact", side_effect=['{"prepared": false}', '{"prepared": true, "confirmed": ["old"]}']):
            state = DeliveryState(Path(directory) / "delivery.json")
            session = Mock()
            delivery.restore_receipts(session, "https://api.github.com", "ArcaneSS14/arcane-new", [run], state)
            self.assertIn("old", state.confirmed)
            session.get.assert_not_called()

    def test_new_preflight_receipt_does_not_hide_an_older_attempt_without_receipts(self):
        run = {"id": 5, "run_attempt": 2, "status": "completed"}
        saved = [{"name": "changelog-delivery-2", "created_at": "2026-11-02"}]
        session = Mock()
        session.get.return_value = response(data={"jobs": [{"steps": [{"name": "Publish changelog (Discord)", "conclusion": "failure"}]}]})
        with tempfile.TemporaryDirectory() as directory, \
             patch.object(delivery, "artifacts", return_value=saved), \
             patch.object(delivery, "read_artifact", return_value='{"prepared": false}'):
            with self.assertRaisesRegex(RuntimeError, "attempt 1"):
                delivery.restore_receipts(session, "https://api.github.com", "ArcaneSS14/arcane-new", [run], DeliveryState(Path(directory) / "state.json"))

    def test_restored_operator_resolution_does_not_resurrect_an_old_uncertain_send(self):
        runs = [{"id": i, "run_attempt": 1, "status": "completed", "updated_at": f"2026-11-0{i}"} for i in (1, 2)]
        with tempfile.TemporaryDirectory() as directory, \
             patch.object(delivery, "artifacts", side_effect=lambda s, a, r, run: [{"name": "changelog-delivery-1", "created_at": f"2026-11-0{run}", "run": run}]), \
             patch.object(delivery, "read_artifact", side_effect=lambda s, a, f: json.dumps({
                 "prepared": True, "confirmed": ["delivered"], "pending": ["uncertain"] if a["run"] == 1 else []})):
            state = DeliveryState(Path(directory) / "state.json")
            delivery.restore_receipts(Mock(), "https://api.github.com", "ArcaneSS14/arcane-new", runs, state)
            self.assertEqual(state.confirmed, {"delivered"})
            self.assertFalse(state.pending)

    def test_rerun_of_older_workflow_cannot_replace_newer_uncertain_receipt(self):
        runs = [{"id": 2, "run_attempt": 1, "status": "completed", "updated_at": "2026-11-04T12:00:00Z"},
                {"id": 1, "run_attempt": 2, "status": "in_progress", "updated_at": "2026-11-04T13:00:00Z"}]
        with tempfile.TemporaryDirectory() as directory, \
             patch.object(delivery, "artifacts", side_effect=lambda s, a, r, run: [{"name": "changelog-delivery-1", "created_at": f"2026-11-0{run}T09:00:00Z", "run": run}]), \
             patch.object(delivery, "read_artifact", side_effect=lambda s, a, f: json.dumps({
                 "prepared": True, "confirmed": ["X"] if a["run"] == 2 else [], "pending": ["Y"] if a["run"] == 2 else ["X"]})):
            state = DeliveryState(Path(directory) / "state.json")
            delivery.restore_receipts(Mock(), "https://api.github.com", "ArcaneSS14/arcane-new", runs, state)
            self.assertEqual(state.pending, {"Y"})
            send = Mock()
            with self.assertRaisesRegex(RuntimeError, "uncertain"):
                state.deliver(next(render_entry(entry())), send)
            send.assert_not_called()

    def test_changed_pr_body_between_failed_builds_keeps_the_original_delivery_plan(self):
        original = entry(changes=[{"type": "Add", "message": "A" * 5000}])
        original_cards = list(render_entry(original))
        with tempfile.TemporaryDirectory() as directory:
            filename = Path(directory) / "delivery.json"
            state = DeliveryState(filename)
            first = Mock(side_effect=[{"message_id": "123"}, RejectedDelivery("HTTP 429")])
            with self.assertRaises(RejectedDelivery):
                state.deliver_entry(original, render_entry, first)
            restored = DeliveryState(filename)
            restored.absorb(json.loads(filename.read_text(encoding="utf-8")))
            changed = entry(changes=[{"type": "Add", "message": "Edited description"}])
            replay = Mock(return_value={"message_id": "124"})
            restored.deliver_entry(changed, render_entry, replay)
            replay.assert_called_once_with(original_cards[1])

    def test_first_arcane_publish_ignores_failed_runs_before_the_journal_existed(self):
        run = {"id": 1, "head_sha": "before-arcane", "status": "completed", "run_attempt": 1}
        session = Mock()
        with tempfile.TemporaryDirectory() as directory, patch.object(delivery, "artifacts", return_value=[]):
            state = DeliveryState(Path(directory) / "state.json")
            legacy = Mock(return_value=True)
            delivery.restore_receipts(session, "https://api.github.com", "ArcaneSS14/arcane-new", [run], state, legacy)
            legacy.assert_called_once_with(run)
            session.get.assert_not_called()

    def test_empty_journal_in_a_new_run_does_not_excuse_a_missing_receipt(self):
        run = {"id": 1, "head_sha": "with-arcane", "status": "completed", "run_attempt": 1}
        session = Mock()
        session.get.return_value = response(data={"jobs": [{"steps": [{"name": "Publish changelog (Discord)", "conclusion": "failure"}]}]})
        with tempfile.TemporaryDirectory() as directory, patch.object(delivery, "artifacts", return_value=[]):
            with self.assertRaisesRegex(RuntimeError, "no receipt"):
                delivery.restore_receipts(session, "https://api.github.com", "ArcaneSS14/arcane-new", [run], DeliveryState(Path(directory) / "state.json"), lambda run: False)


if __name__ == "__main__":
    unittest.main()
