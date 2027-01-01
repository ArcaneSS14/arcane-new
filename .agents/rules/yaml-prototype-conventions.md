
How prototypes read in this repository. For schema mechanics and validation commands see `.agents/skills/yaml-and-schema/SKILL.md` and `.agents/skills/prototypes/SKILL.md`.

## Key order

Declare the scalar header in this order:

```
type > abstract > parent > id > name > suffix > description > placement > categories > components
```

Everything else follows the shape the type declares. Write a single `parent` as a plain scalar without brackets (`parent: BaseItem`) and use an inline list only for multiple parents (`parent: [PartHuman, BaseHead]`), reuse existing `SoundCollection` or shared prototype lists instead of duplicating identical entries, and note that YAML dictionary fields on child prototypes replace (rather than merge) inherited parent maps (e.g. `InitialBody.organs` or visualizer maps).

## Lists

New components are not indented relative to `components:`:

```yaml
# Correct
components:
- type: Sprite
  state: icon
```

```yaml
# Wrong
components:
  - type: Sprite
    state: icon
```

The same rule applies to every list and mapping value in the file. `tags:` values line up with `tags:`, not past it.

Use a scalar for a single `parent` (`parent: BaseItem`), inline lists only for multiple `parent` entries, and regular lists for everything else.

```yaml
parent: [PartHuman, BaseHead]
components:
- type: Tag
  tags:
  - Head
```

Group `- type:` entries with no blank line between them. Separate distinct prototypes with one blank line.

## Components list ordering

Generalized and engine components first, specific content components last:

```yaml
components:
- type: Sprite # engine
- type: Physics
- type: Anchorable # generalized content
- type: Emitter # feature-specific
```

This makes a prototype readable top-down: what every instance has, then what makes this one different.

## Entity prototypes

```yaml
- type: entity
  abstract: true # omit when not abstract
  parent: BaseItem
  id: ItemThing
  name: thing
  components:
  - type: Item
```

`abstract: true` declares intent for an inheriting parent. Do not set textures on an abstract prototype; children inherit.

## Text fields

`name:` and `description:` take no quotes unless the value contains punctuation that requires them. Player-visible text comes from localization, not from literal YAML strings, except where the surrounding family already does it. Do not reuse an unrelated entity's name/description for a semantically distinct entity or leak hidden contents into player-facing text.

## Quoting

Quote only when required: leading special characters, a value that would parse as another type, or an embedded quote. This is the case the upstream conventions call out explicitly, for `description: 'A label on the packaging reads, ''Wouldn't a slow death make a change?'''`.

## Naming

- IDs and component type names are `PascalCase`.
- Everything else, including prototype type names, is `camelCase`.
- `prefix.Something` is never an ID. Dot-separated IDs collide with parent lookup and break compatibility.
- Place filled variants in `Catalog/Fills/` with an explicit `suffix` (use `hideSpawnMenu` on internal/helper variants), and mirror upstream Wizden directory structure for prototypes and `.ftl` files rather than dumping unrelated entries into one file.
- Use `suffix` to distinguish prototypes in the spawn menu without renaming the entity:

```yaml
- type: entity
  id: MobBase
  suffix: living
```

`id` stays stable; the player sees the suffix appended.

## File hygiene

End YAML and `.ftl` files with a single trailing newline (EOF).

## Modifying existing prototypes

Change the smallest block and edit the original prototype in place per [prototype edit placement](fork-trajectory-priority.md#prefer-an-owner-resource-path-over-a-base-resource-edit). Keep existing key order rather than reordering the file, and keep existing quoting even when you would have chosen differently. Reorder only when adding a block that has an established position. When removing or renaming a map-spawnable prototype ID, add the corresponding `null` or target-ID entry in `Resources/migration.yml` so saved maps still load (and never leave `null` entries for kept or restored prototypes). Never rewrite game YAML with `yaml.dump` or a generic reserializer (it strips comments, Arcane markers, formatting, and custom SS14 tags such as `!type:`).

Use a targeted validator for the changed prototype and directly referenced resources when the repository provides one. The general YAML linter is a repository-wide check; do not run it for a local prototype edit by default. Run it for an explicit request, required gate, or concrete risk that narrower checks cannot cover, respecting task exclusions and `.agents/rules/verification.md`:

```powershell
dotnet run --project Content.YAMLLinter/Content.YAMLLinter.csproj --no-build
```
