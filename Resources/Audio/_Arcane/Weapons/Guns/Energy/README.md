# Nova Sector energy weapon audio

Source: [NovaSector/NovaSector, revision 987e22df42e43c9793622708ed1ccb9967cff1fa](https://github.com/NovaSector/NovaSector/tree/987e22df42e43c9793622708ed1ccb9967cff1fa). All five assets are [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) under the source repository's [asset license](https://github.com/NovaSector/NovaSector/blob/987e22df42e43c9793622708ed1ccb9967cff1fa/README.md#license); no file-specific exception is indicated for these sounds.

| File | Source asset | Source credit |
| --- | --- | --- |
| `saibasan-incinerate.ogg` | `modular_nova/modules/modular_weapons/sounds/laser_firing/incinerate.ogg` | Introduced by Paxilmaniac in [Nova #561](https://github.com/NovaSector/NovaSector/pull/561) ([77d73a74](https://github.com/NovaSector/NovaSector/commit/77d73a74e4a193cbb84b909b5df52d0c9c7c7504)) |
| `saibasan-laser.ogg` | `modular_nova/modules/modular_weapons/sounds/laser_firing/laser.ogg` | Same as above |
| `saibasan-melt.ogg` | `modular_nova/modules/modular_weapons/sounds/laser_firing/melt.ogg` | Same as above |
| `saibasan-vaporize.ogg` | `modular_nova/modules/modular_weapons/sounds/laser_firing/vaporize.ogg` | Same as above |
| `nova-laser.ogg` | `sound/items/weapons/laser.ogg` | DrTuxedo (DrDiasyl), [/tg/ #74900](https://github.com/tgstation/tgstation/pull/74900), mirrored in [Skyrat #20737](https://github.com/Skyrat-SS13/Skyrat-tg/pull/20737) ([97002bdc](https://github.com/NovaSector/NovaSector/commit/97002bdc3ad1e5bfbc467eb66c050e6b1bcf3a3e)) |

`saibasan-laser.ogg` is byte-identical to the source. The other four stereo recordings were downmixed to mono for positional SS14 playback (the three 96 kHz Saibasan clips were also resampled to 48 kHz). The three resampled clips also have 3 dB of headroom to avoid conversion overshoot; no pitch, timing, or effect was changed. These derivatives retain CC BY-SA 3.0.

## Saibasan transformation sounds

`nova-switch-on.ogg` and `nova-switch-off.ogg` are the original `sound/items/modsuit/ballin.ogg` and `sound/items/modsuit/ballout.ogg` from the same donor revision. Introduced by Fikou in [/tg/ #64688](https://github.com/tgstation/tgstation/pull/64688), mirrored by [Skyrat #11328](https://github.com/Skyrat-SS13/Skyrat-tg/pull/11328) ([3a8459a5](https://github.com/NovaSector/NovaSector/commit/3a8459a5f8cf83f05bd9ff90a2eb96708f33fa85)), CC BY-SA 3.0 under the source asset license. Adapted to mono for positional audio, no timing or pitch changes. The Blade transformation reuses the already present `/Audio/Items/unsheath.ogg` and `/Audio/Items/sheath.ogg`, verified to match the donor waveform.

## DRAGnet firing audio (BlueMoon Station)

`dragnet.ogg` is adapted from [`sound/weapons/Laser.ogg`](https://github.com/BlueMoon-Labs/BlueMoon-Station/blob/32b8853d08ff2c9262bf35b43afaa319d1eac79d/sound/weapons/Laser.ogg) in BlueMoon Station, revision `32b8853d08ff2c9262bf35b43afaa319d1eac79d`. Licensed [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) under the source repository's [asset license](https://github.com/BlueMoon-Labs/BlueMoon-Station/blob/32b8853d08ff2c9262bf35b43afaa319d1eac79d/README.md), unless otherwise stated. The source OGG has no artist metadata; no individual creator attribution was located. Applied a constant -1.4 dB gain to prevent decoded clipping (result peak -0.36 dBFS); 44.1 kHz mono and the original duration are preserved, with no dynamic-range compression, EQ, pitch, tempo or trimming changes.

## Handheld linked taser (TG / Nova Sector)

`taser-linked.ogg` is the byte-identical [`sound/items/weapons/taser.ogg` from NovaSector](https://github.com/NovaSector/NovaSector/blob/987e22df42e43c9793622708ed1ccb9967cff1fa/sound/items/weapons/taser.ogg), also identical in [tgstation](https://github.com/tgstation/tgstation/blob/c431acb38805ff8a7380d1a5fb15d97a5abd5077/sound/items/weapons/taser.ogg). The recording was improved by Cuboos in [tgstation commit 8175bd91](https://github.com/tgstation/tgstation/commit/8175bd91e05d0324c1c3876bf0a18c033e020d52); the original file at that revision matches the decoded current waveform. [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) under the donor's [asset license](https://github.com/tgstation/tgstation/blob/c431acb38805ff8a7380d1a5fb15d97a5abd5077/README.md#license); no file-specific exception was found. The source is already mono OGG at 44.1 kHz, so no conversion or gain change is applied.

The active electrode reuses Arcane's existing `/Audio/Weapons/Guns/Hits/taser_hit.ogg` (the same approximately two-second shock recording as [TG/Nova's taserhit.ogg](https://github.com/tgstation/tgstation/blob/c431acb38805ff8a7380d1a5fb15d97a5abd5077/sound/items/weapons/taserhit.ogg), in a previously converted mono 48 kHz version). In TG and Nova the electrode plays that file once on impact; Arcane loops it from attachment until release to preserve audible feedback throughout the active link, without overlapping per-pulse copies.

## Laser musket audio

- `laser-musket-crank.ogg`: [NovaSector, revision a845c55ef06c8a81cb541959427dc0ee59f48963, sound/items/weapons/laser_crank.ogg](https://github.com/NovaSector/NovaSector/blob/a845c55ef06c8a81cb541959427dc0ee59f48963/sound/items/weapons/laser_crank.ogg). [Monkestation revision 1c1b05d1ac4ab4d2d0764d0288005c0913967ac6](https://github.com/Monkestation/Monkestation2.0/blob/1c1b05d1ac4ab4d2d0764d0288005c0913967ac6/sound/items/weapons/laser_crank.ogg) has identical decoded PCM. Introduced in [TG PR #76231](https://github.com/tgstation/tgstation/pull/76231) by Cheshify; individual recording creator not separately identified. CC BY-SA 3.0 under the [NovaSector asset license](https://github.com/NovaSector/NovaSector/blob/a845c55ef06c8a81cb541959427dc0ee59f48963/README.md#license). Converted to mono at 44.1 kHz by arithmetic averaging of the channels, retaining source OGG granule duration; no normalization, gain adjustment, effects, or intentional timing edits.
- `laser-musket-syndicate.ogg`: byte-identical mono source [Monkestation revision 1c1b05d1ac4ab4d2d0764d0288005c0913967ac6, sound/items/weapons/laser2.ogg](https://github.com/Monkestation/Monkestation2.0/blob/1c1b05d1ac4ab4d2d0764d0288005c0913967ac6/sound/items/weapons/laser2.ogg). CC BY-SA 3.0 under [Monkestation's asset license](https://github.com/Monkestation/Monkestation2.0/blob/1c1b05d1ac4ab4d2d0764d0288005c0913967ac6/README.md#license); individual recording creator not separately identified. The Syndicate musket was introduced by KittyNoodle in [Monkestation PR #189](https://github.com/Monkestation/Monkestation2.0/pull/189). The existing Trauma `laser2.ogg` is a different recording.

The ordinary laser musket uses the already attributed shared `/Audio/Weapons/Guns/Gunshots/laser.ogg`.
