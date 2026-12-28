
Follow nearby repository style, but never substitute style matching for API verification.

For how C#, ECS, and YAML read in this repository, see `csharp-writing-conventions.md`, `ecs-writing-conventions.md`, and `yaml-prototype-conventions.md`.

## Symbol verification

Before calling, overriding, subscribing to, or constructing a non-local symbol, find its declaration and VERIFY:

- exact name and signature;
- declaring type and namespace;
- access modifier;
- static or instance context;
- project and assembly;
- caller project and assembly;
- project-reference path;
- lifecycle and thread requirements.

Do not code against a prompt example, old fork, search snippet, or similarly named member without confirming the current declaration.

## C# accessibility

| Modifier | Different type, same assembly | Different assembly |
|---|---|---|
| `private` | No | No |
| `internal` | Yes | No, unless explicit `InternalsVisibleTo` applies |
| `protected` | Only through a valid derived-type context | Only through a valid derived-type context |
| `protected internal` | Yes | Derived-type rules apply |
| `private protected` | Derived type in the same assembly only | No |
| `public` | Yes | Yes, with a valid project reference |

Additional invariants:

- a project reference does not override accessibility;
- a namespace does not define accessibility;
- an extension method has only the access of its declaring code;
- `partial` parts must compile into the same type and assembly;
- a module DLL cannot add a partial part to a core type;
- a `sealed` type cannot be subclassed;
- runtime-loaded assemblies do not grant compile-time type access.

If an implementation violates any invariant, it is invalid even if the code looks plausible.

## API design

Prefer a small explicit public hook over reflection, duplicated lifecycle code, or exposing mutable internals.

For entity actions:

- `On...` is a thin event entry point;
- `Can...` checks without mutation;
- `Try...` performs complete validation and returns success or failure;
- a dedicated execution step applies mutation.

`Try...` must not assume every caller already invoked `Can...`.

Keep components focused on serialized state. Put behavior in systems. Prefer existing system helpers, typed prototype IDs, and established entity APIs over raw manager access and magic strings.

Do not add an event merely to avoid calling an owning system. Use events for real decoupling or an established event flow.

### Reuse before new ECS types

Before adding a new `EntitySystem`, component, event, or `Update(float)` loop, reuse existing data and hooks first:
- **Visuals**: prefer YAML `Sprite` layers, `Appearance` + `GenericVisualizer`, `ClothingComponent` (`clothingVisuals`/`equippedPrefix`), and `InventoryComponent` displacements; add a client visual system only for dynamic colors/shaders, overlays, or non-tabular transitions.
- **Filters & gating**: use `EntityWhitelist`, `TagComponent`, `EntityCondition`, `PacifiedComponent`, `ActionBlockerSystem`, and existing `*AttemptEvent` / `IInventoryRelayEvent` hooks instead of parallel condition frameworks or polling.
- **Timers, effects & content**: use `TimedDespawnComponent`, `Content.Shared.StatusEffectNew` (not obsolete `Content.Shared.StatusEffect`), `SharedDoAfterSystem`, `EmitSoundOn*`, `TriggerOn*`/`*OnTrigger`, `ItemToggle`/`ComponentToggler`, `Destructible`, `Construction` graphs, and `Damageable`/`Armor`/`DamageModifierSet`.
- **Extend vs new system**: extend an existing owner (field/flag or minimal marked hook) when it already owns the state and lifecycle; add a new `Content.Arcane.*` system only for distinct domain state/lifecycle that existing data and hooks cannot express. Never couple a shared base system (e.g. `FoldableSystem`, `SharedGunSystem`) directly to a specific feature component—raise a general attempt/query event handled by the feature's owner, and reuse existing map spawners instead of editing every station map when adding a co-spawn.

## Method shape

Public system APIs take `EntityUid` and `Entity<T?>` parameters first, then gameplay arguments, and resolve before doing work:

```csharp
public void SetCount(Entity<StackComponent?> stack, int count)
{
    if (!Resolve(stack, ref stack.Comp))
        return;
}
```

Event handlers take the component or uid, then the event, with the event last: `OnMapInit(Entity<FooComponent> ent, MapInitEvent args)`.

## Forbidden workarounds

MUST NOT use reflection, `dynamic`, Harmony, unsafe field access, copied private logic, or duplicated startup/shutdown flows to pretend an inaccessible API is available, unless the user explicitly requests that technique and accepts its risks.

When no supported API exists, STOP and propose the smallest legitimate extension point.
