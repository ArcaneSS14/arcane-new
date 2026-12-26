"""Index literal YAML sources for entity names, descriptions and editor suffixes."""

import re
from functools import cache
from pathlib import Path

import yaml
from yaml.nodes import MappingNode, ScalarNode, SequenceNode


LOADER = getattr(yaml, "CSafeLoader", yaml.SafeLoader)
FIELDS = {"name": "", "description": ".desc", "suffix": ".suffix"}
TRACKED = {*FIELDS, "parent", "localizationId", "abstract"}
# Same order as the PartialDirectory registrations in the Trauma and Arcane entry points.
PARTIALS = {("_Trauma", "Partials"): 1, ("_Arcane", "Partials"): 2}


def scalar(node):
    if isinstance(node, ScalarNode) and node.tag != "tag:yaml.org,2002:null":
        return node.value
    return None


def mapping(node):
    if isinstance(node, MappingNode):
        return {scalar(key): value for key, value in node.value}
    return {}


def variant_values(node):
    if isinstance(node, MappingNode) and node.tag == "!type:CreateVariants":
        options = mapping(node)
        values = options.get("sequences", options.get("values"))
        if isinstance(values, SequenceNode):
            return values.value
        raise ValueError("CreateVariants requires a values or sequences list")
    return None


def prototype_rows(root):
    for path in sorted(root.rglob("*.yml")):
        relative = path.relative_to(root)
        # YamlDotNet accepts tabs immediately after a sequence marker.
        # libyaml does not, so normalize that separator for static indexing.
        text = re.sub(r"(?m)^( *-)[ \t]*\t[ \t]*", r"\1 ", path.read_text(encoding="utf-8-sig"))
        for document in yaml.compose_all(text, Loader=LOADER):
            if not isinstance(document, SequenceNode):
                continue
            for node in document.value:
                row = mapping(node)
                kind = row.get("type")
                if scalar(kind) != "entity":
                    continue
                priority = PARTIALS.get(relative.parts[:2])
                tag = kind.tag.split(":", 1)
                if tag[0] in {"!Partial", "!PartialOnly"} and priority is None:
                    if len(tag) > 1:
                        priority = int(tag[1])
                    elif tag[0] == "!Partial":
                        raise ValueError(f"{path}: entity partial has no priority")
                variant_ids = variant_values(row.get("id"))
                ids = variant_ids if variant_ids is not None else [row.get("id")]
                fields = {key: value for key, value in row.items() if key in TRACKED}
                for i, id_node in enumerate(ids):
                    entity_id = scalar(id_node)
                    if not entity_id:
                        raise ValueError(f"{path}: entity without a scalar ID")
                    try:
                        values = {
                            key: variants[i] if
                            (variants := variant_values(value)) is not None else value
                            for key, value in fields.items()
                        }
                    except IndexError as error:
                        raise ValueError(f"{path}: mismatched variants for {entity_id}") from error
                    yield priority, relative.as_posix(), entity_id, values


def parents(node):
    if isinstance(node, SequenceNode):
        return [value for child in node.value if (value := scalar(child))]
    return [value] if (value := scalar(node)) else []


def entity_locale_sources(root: Path):
    entities, partials = {}, []
    for priority, path, entity_id, fields in prototype_rows(root):
        if priority is not None:
            partials.append((priority, path, entity_id, fields))
        else:
            if entity_id in entities:
                raise ValueError(f"{path}: duplicate entity {entity_id}")
            entities[entity_id] = fields
    for _, _, entity_id, fields in sorted(partials, key=lambda row: row[:2]):
        if entity_id not in entities:
            continue
        target = entities[entity_id]
        for key, node in fields.items():
            previous = target.get(key)
            if node.tag == "!Remove":
                if not scalar(node) or scalar(previous) == scalar(node):
                    target.pop(key, None)
            elif (key == "parent" and isinstance(previous, SequenceNode)
                  and isinstance(node, SequenceNode) and node.tag != "!Clear"):
                target[key] = SequenceNode(node.tag, previous.value + node.value)
            elif scalar(node) is not None or isinstance(node, SequenceNode):
                target[key] = node
            elif node.tag == "!Clear":
                target.pop(key, None)

    visiting = set()

    @cache
    def effective(entity_id):
        if entity_id in visiting:
            raise ValueError(f"entity inheritance cycle at {entity_id}")
        visiting.add(entity_id)
        entity = entities[entity_id]
        values = {key: value for key in (*FIELDS, "localizationId")
                  if (value := scalar(entity.get(key))) is not None}
        for parent_id in parents(entity.get("parent")):
            if parent_id in entities:
                for key, value in effective(parent_id).items():
                    values.setdefault(key, value)
        visiting.remove(entity_id)
        return values

    return {
        entity_id: effective(entity_id) | {"abstract": (scalar(entity.get("abstract")) or "").lower() == "true"}
        for entity_id, entity in entities.items()
    }


def yaml_entity_fields(sources):
    return {
        values.get("localizationId", f"ent-{entity_id}") + attr
        for entity_id, values in sources.items()
        for field, attr in FIELDS.items()
        if values.get(field, "").strip()
    }


def missing_entity_field(sources, english_fields, russian_fields, field):
    """Report concrete entities whose field would fall back to English."""
    missing = {}
    for entity_id, values in sources.items():
        key = values.get("localizationId", f"ent-{entity_id}") + FIELDS[field]
        if (values.get(field, "").strip() or key in english_fields) and key not in russian_fields:
            missing[entity_id] = key
    return missing
