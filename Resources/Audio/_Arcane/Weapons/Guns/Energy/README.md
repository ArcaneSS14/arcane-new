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
