# Blade & Soul combat research for a Godot game

Unofficial design research and a small combat prototype for an original action-combat game inspired by the original PC MMORPG Blade & Soul. This repository is not affiliated with or endorsed by NCSoft.

## Scope

The research focuses on recurring combat-design patterns in the original PC game, especially mechanics documented around its western launch and in older community references. It is not a current patch manual. Blade & Soul NEO, Blade & Soul Revolution, and Blade & Soul 2 have different systems and should not be mixed into these notes.

All findings are paraphrased. No game assets, dumps, or proprietary content are included.

## Documents

- [Combat overview](docs/combat-overview.md): targeting, contextual abilities, combos, stances, resources, defense, crowd control, and group mechanics.
- [Godot design implications](docs/godot-design-implications.md): a proposed data-driven combat architecture and vertical-slice plan.
- [Sources](docs/sources.md): annotated bibliography, source-quality notes, and research caveats.

## Gray-box combat test

A small Godot 4 playable test is included. It uses placeholder drawing and original mechanics; no game assets are required.

Run from the repository root with Godot 4 on PATH:

    godot --path .

Run the headless checks:

    godot --headless --path . --script res://tests/test_combat_model.gd
    godot --headless --path . --quit-after 10

Controls:

- WASD: move.
- Mouse: aim; hold Tab to soft-lock the dummy.
- LMB: basic attack and Focus builder.
- RMB: hold to block in Guard stance; press to spend 2 Focus in Flow stance.
- Q: switch stance.
- Space: dodge.
- E: contextual riposte, finisher, or knockdown escape.
- R: reset; Esc: quit.

Blocking is directional: the shield shows the covered 120-degree frontal cone. Side and back attacks bypass it.

Test sequence:

1. Move within melee range and use LMB to build Focus.
2. Hold RMB while facing the yellow attack.
3. Press E during the cyan riposte window, then Q and E for the stance-combo finisher.
4. Use Space or move away from the red attack; if hit, press E after the short delay to escape knockdown.
5. Switch to Flow and press RMB with 2 Focus to use the spender.

Validated with Godot 4.8 stable. The combat model has 35 headless checks covering resources, stances, defense, dodge, combos, knockdown recovery, and reset.

## Short version

Blade & Soul's combat is best understood as a contextual action-combat system rather than a fixed skill rotation. Positioning and facing matter; the available actions change with player and target state; combos branch through conditions; many classes switch between stances with different kits; and defense is an active read-and-react layer rather than passive damage reduction.

For a new game, the most useful lesson is to make every ability and enemy attack answer a clear situational question, then express those rules as data instead of hard-coding them into animations.
