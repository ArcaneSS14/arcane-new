"""Russian Discord cards for the Arcane journal (Discord Components V2).

Behavior adapted from ArcaneSS14/arcane: per-PR cards and media galleries.
The renderer is offline: media URLs are resolved by Discord, never by the runner.
"""

import re
from datetime import datetime
from urllib.parse import urlsplit, quote


TYPES = {
    "Add": ("🆕 Добавлено", 0x6ED18D),
    "Fix": ("🐛 Исправлено", 0xD1BA6E),
    "Tweak": ("🔧 Изменено", 0x6E96D1),
    "Remove": ("🗑️ Удалено", 0xD16E6E),
}
ACCENT = 0x9882CE
TEXT_BUDGET = 3000  # Leave room for the first page's metadata and the part counter.


def text_length(value):
    return len(value.encode("utf-16-le")) // 2


def split_text(value, budget):
    """Preserve every character, including a single overlong change line."""
    if budget < 2:
        raise ValueError("The text budget must fit a Unicode code point")
    buffer = []
    size = 0
    for char in value:
        units = 2 if ord(char) > 0xFFFF else 1
        if size + units > budget:
            text = "".join(buffer)
            newline = text.rfind("\n")
            end = newline + 1 if newline > len(text) // 2 else len(text)
            yield text[:end]
            tail = text[end:]
            buffer = list(tail)
            size = text_length(tail)
        buffer.append(char)
        size += units
    if buffer:
        yield "".join(buffer)


def safe_url(value):
    if not isinstance(value, str) or any(ord(char) < 32 for char in value):
        return None
    try:
        parsed = urlsplit(value.strip())
        if parsed.scheme not in ("http", "https") or not parsed.hostname or parsed.username or parsed.password:
            return None
        parsed.port  # Reject malformed ports as well.
        return quote(value.strip(), safe=":/?#[]@!$&'*+,;=%~_-.")
    except ValueError:
        return None


def escape_text(value):
    return re.sub(r"([\\`*_~|<>\[\]])", r"\\\1", str(value)).replace("@", "@\u200b")


def escape_change(value):
    # Discord can collapse ordinary leading spaces or interpret indented Markdown.
    # Preserve the journal's nesting visually, while escaping all content as before.
    return re.sub(r"(?m)^[ \t]+", lambda match: "\u00a0" * len(match[0].expandtabs(4)), escape_text(value))


def media_urls(entry):
    values = entry.get("media") or []
    if not isinstance(values, list):
        return []
    return list(dict.fromkeys(url for value in values if (url := safe_url(value)) and len(url) <= 2000))


def render_entry(entry):
    url = safe_url(entry.get("url"))
    pr = re.fullmatch(r"https://github\.com/[\w.-]+/[\w.-]+/pull/(\d+)/?", url or "")
    # The receipt hashes the payload; identical continuations of different PRs
    # must remain distinct without displaying the PR number again.
    card_id = 2 * int(pr[1]) if pr else 2 * int(entry["id"]) + 1
    author = escape_text(entry.get("author") or "Неизвестный автор")
    long_author = text_length(author) > 240
    details = "Авторы: в тексте ниже" if long_author else f"Автор: **{author}**"
    try:
        date = datetime.fromisoformat(str(entry.get("time")))
        if date.tzinfo is not None:
            details += f" · <t:{int(date.timestamp())}:d>"
    except (ValueError, TypeError, OverflowError):
        pass
    if pr:
        details += f" · [PR #{pr[1]}]({url})"

    grouped = []
    for change in entry.get("changes") or []:
        kind = change.get("type")
        key = kind if kind in TYPES else "Other"
        # Group only consecutive types to retain the author's order of changes.
        if not grouped or grouped[-1][0] != key:
            grouped.append((key, []))
        grouped[-1][1].append("• " + escape_change(change.get("message", "")))
    sections = []
    for kind, messages in grouped:
        label = TYPES.get(kind, ("📝 Прочее", ACCENT))[0]
        sections.append(f"### {label}\n" + "\n".join(messages))
    if "Intent: Experimental" in (entry.get("labels") or []):
        sections.insert(0, "🧪 **Экспериментальные изменения**")
    if long_author:
        sections.insert(0, "### Авторы\n" + author)
    body = "\n\n".join(sections) or "Нет описания изменений."
    pages = list(split_text(body, TEXT_BUDGET))
    links = media_urls(entry)
    galleries = [links[i:i + 10] for i in range(0, len(links), 10)]
    count = max(len(pages), len(galleries))
    color = TYPES[grouped[0][0]][1] if len(grouped) == 1 and grouped[0][0] in TYPES else ACCENT
    for index in range(count):
        components = []
        if index == 0:
            components = [
                {"type": 10, "content": details},
                {"type": 14, "divider": True, "spacing": 1},
            ]
        if index < len(pages):
            components.append({"type": 10, "content": pages[index]})
        if index < len(galleries):
            components.append({"type": 12, "items": [
                {"media": {"url": item}, "description": "Медиа к изменению"}
                for item in galleries[index]
            ]})
        if count > 1:
            components.append({"type": 10, "content": f"-# {index + 1}/{count}"})
        # Keep identical body-only fallbacks from different pages distinct, too.
        part_id = index + 1
        components[0]["id"] = part_id if part_id < card_id else part_id + 1
        yield {
            "flags": 1 << 15,
            "allowed_mentions": {"parse": []},
            "components": [{"type": 17, "id": card_id, "accent_color": color, "components": components}],
        }


def link_fallback(payload):
    """A rejected gallery becomes links; retain the text without truncating it."""
    card = payload["components"][0]
    components = card["components"]
    links = [item["media"]["url"] for component in components if component["type"] == 12 for item in component["items"]]
    if not links:
        return []
    content = [c for c in components if c["type"] != 12]
    counter = content.pop() if content and re.fullmatch(r"-# \d+/\d+", content[-1].get("content", "")) else None
    result = [{**payload, "components": [{**card, "components": content}]}] if content else []
    pages = []
    text = "### Медиа к изменению"
    for url in links:
        line = f"<{url}>"
        # Every accepted media URL fits individually; never split an autolink.
        if text_length(text) + 1 + text_length(line) > TEXT_BUDGET:
            pages.append(text)
            text = line
        else:
            text += "\n" + line
    pages.append(text)
    for index, text in enumerate(pages):
        content = [{"type": 10, "content": text}]
        if "id" not in card:
            # Preserve receipt identities for frozen plans from before component IDs.
            content.insert(0, components[0])
        elif "id" in components[0]:
            content[0]["id"] = components[0]["id"]
        if index == len(pages) - 1 and counter:
            content.append(counter)
        result.append({**payload, "components": [{**card, "components": content}]})
    return result
