function inlineCodeEnds(lines) {
    const ends = new Map();
    const lengths = new Map();
    // Code spans cannot cross blank lines or fenced blocks.
    let offset = lines.reduce((sum, line) => sum + line.length + 1, 0);
    for (let i = lines.length - 1; i >= 0; i--) {
        const line = lines[i];
        offset -= line.length + 1;
        const marker = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(line);
        if (!line.trim() || (marker && (marker[1][0] !== "`" || !marker[2].includes("`")))) {
            lengths.clear();
            continue;
        }
        const runs = [...line.matchAll(/`+/g)];
        for (let j = runs.length - 1; j >= 0; j--) {
            const run = runs[j];
            const index = offset + run.index;
            const length = run[0].length;
            if (lengths.has(length)) ends.set(index, lengths.get(length) + length);
            lengths.set(length, index);
        }
    }
    return ends;
}

function indentation(chars, column = 0) {
    for (const char of chars) column += char === "\t" ? 4 - column % 4 : 1;
    return column;
}

function visibleMarkdown(body, hideCode = false) {
    let fence = null;
    let comment = false;
    let codeEnd = -1;
    let paragraph = false;
    const listIndents = [0];
    let offset = 0;
    const lines = (body || "").split(/\r?\n/);
    const ends = inlineCodeEnds(lines);
    return lines.map(line => {
        const start = offset;
        offset += line.length + 1;
        const marker = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(line);
        if (fence !== null) {
            if (marker && marker[1][0] === fence[0] && marker[1].length >= fence.length && !marker[2].trim()) fence = null;
            return "";
        }
        if (!comment && marker && (marker[1][0] !== "`" || !marker[2].includes("`"))) {
            fence = marker[1];
            codeEnd = -1;
            paragraph = false;
            return "";
        }
        // Four spaces can start code only outside a paragraph, relative to its list item.
        if (!comment && start >= codeEnd) {
            const margin = /^[ \t]*/.exec(line)[0];
            const content = line.slice(margin.length);
            if (!content) {
                paragraph = false;
            } else {
                const indent = indentation(margin);
                const item = /^(?:[-+*]|\d{1,9}[.)])([ \t]+)/.exec(content);
                const boundary = /^#{1,6}(?:[ \t]|$)|^<!--/.test(content);
                if (!paragraph || item || boundary) {
                    while (listIndents.length > 1 && indent < listIndents.at(-1)) listIndents.pop();
                }
                if (!paragraph && indent >= listIndents.at(-1) + 4) return "";
                if (item && indent < listIndents.at(-1) + 4) {
                    const markerEnd = indent + item[0].length - item[1].length;
                    const end = indentation(item[1], markerEnd);
                    listIndents.push(end - markerEnd <= 4 ? end : markerEnd + 1);
                }
                paragraph = !boundary;
            }
        }
        let visible = "";
        let cursor = 0;
        while (cursor < line.length) {
            if (comment) {
                const end = line.indexOf("-->", cursor);
                if (end < 0) break;
                comment = false;
                cursor = end + 3;
                continue;
            }
            if (start + cursor < codeEnd) {
                const end = Math.min(line.length, codeEnd - start);
                visible += hideCode ? " ".repeat(end - cursor) : line.slice(cursor, end);
                cursor = end;
                continue;
            }
            const token = /<!--|`+/g;
            token.lastIndex = cursor;
            const match = token.exec(line);
            if (!match) {
                visible += line.slice(cursor);
                break;
            }
            visible += line.slice(cursor, match.index);
            cursor = match.index;
            if (match[0] === "<!--") {
                comment = true;
                cursor += 4;
                continue;
            }
            let slashes = 0;
            for (let j = cursor - 1; j >= 0 && line[j] === "\\"; j--) slashes++;
            const end = ends.get(start + cursor);
            if (!(slashes % 2) && end !== undefined) {
                codeEnd = end;
                continue;
            }
            visible += match[0];
            cursor += match[0].length;
        }
        return visible;
    }).join("\n");
}

function getMedia(body) {
    const lines = visibleMarkdown(body, true).split("\n");
    const urls = new Set();
    let section = 0;
    for (const line of lines) {
        const heading = /^ {0,3}(#{1,6})\s+(.+?)\s*#*\s*$/.exec(line);
        if (heading) {
            if (heading[1].length <= section) section = 0;
            if (/^(Медиа|Media)$/i.test(heading[2])) section = heading[1].length;
        }
        if (/^\s*(?::cl:|🆑|\*\*Изменения\*\*)/.test(line)) section = 0;
        if (!section) continue;
        // In a linked preview the two destinations are adjacent: [![alt](preview)](full).
        const separated = line.replace(/\)\]\(/g, ") (");
        for (const match of separated.matchAll(/https?:\/\/[^\s<>"'`]+/gi)) {
            let candidate = match[0].replace(/&amp;/g, "&").replace(/[.,;!]+$/, "");
            for (const [open, close] of [["(", ")"], ["[", "]"]]) {
                const excess = candidate.split(close).length - candidate.split(open).length;
                let end = candidate.length;
                while (candidate.length - end < excess && candidate[end - 1] === close) end--;
                candidate = candidate.slice(0, end);
            }
            try {
                const url = new URL(candidate);
                if (url.hostname && !url.username && !url.password) urls.add(url.href);
            } catch { /* Ignore malformed links in user-authored Markdown. */ }
        }
    }
    return [...urls];
}

module.exports = { getMedia, visibleMarkdown, indentation };
