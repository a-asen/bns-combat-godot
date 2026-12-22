# Blade & Soul combat research for a Godot game

Unofficial design research for an original action-combat game inspired by the original PC MMORPG Blade & Soul. This repository contains notes only; it is not affiliated with or endorsed by NCSoft.

## Scope

The research focuses on recurring combat-design patterns in the original PC game, especially mechanics documented around its western launch and in older community references. It is not a current patch manual. Blade & Soul NEO, Blade & Soul Revolution, and Blade & Soul 2 have different systems and should not be mixed into these notes.

All findings are paraphrased. No game assets, dumps, or proprietary content are included.

## Documents

- [Combat overview](docs/combat-overview.md): targeting, contextual abilities, combos, stances, resources, defense, crowd control, and group mechanics.
- [Godot design implications](docs/godot-design-implications.md): a proposed data-driven combat architecture and vertical-slice plan.
- [Sources](docs/sources.md): annotated bibliography, source-quality notes, and research caveats.

## Short version

Blade & Soul's combat is best understood as a contextual action-combat system rather than a fixed skill rotation. Positioning and facing matter; the available actions change with player and target state; combos branch through conditions; many classes switch between stances with different kits; and defense is an active read-and-react layer rather than passive damage reduction.

For a new game, the most useful lesson is to make every ability and enemy attack answer a clear situational question, then express those rules as data instead of hard-coding them into animations.
