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
    godot --headless --fixed-fps 60 --path . --quit-after 600

Controls:

- WASD: move.
- Mouse: aim; hold Tab to soft-lock the dummy.
- LMB: basic attack and Focus builder.
- RMB: hold to block in Guard stance; press to spend 2 Focus in Flow stance.
- Q: switch stance.
- Space: dodge, with a short invulnerability window.
- Shift: dash, a short movement burst that is not invulnerable.
- F: grab a nearby facing target in Flow stance, then press F again inside the hold window to throw it.
- C: launcher in Guard stance; in Flow stance it finishes a target that is still airborne.
- E: contextual riposte, finisher, knockdown escape, or grab escape.
- R: reset; Esc: quit.

Blocking is directional: the shield shows the covered 120-degree frontal cone. Side and back attacks bypass it.

### Cooldowns

Every combat action draws from one data-driven cooldown table in `scripts/combat_model.gd` (`COOLDOWN_DURATIONS`), and the HUD lists each action with the seconds it has left in a panel beside the arena, so it never covers play or a tell. Raw movement, mouse aim, soft lock, and the camera are never gated.

- A successful action starts its cooldown. Failed range, facing, stance, or resource checks are free, and a failed combo attempt leaves its window open.
- A block that stops a hit drops the guard, starts the longer blocked-hit cooldown, and requires an RMB release before blocking again, so holding RMB cannot create a permanent block. Only that release clears the requirement; stance switches and grabs do not. Releasing an active block starts a short release cooldown.
- Dodge and dash are separate tools: only dodge avoids attacks.
- Grab (F, Flow) holds the dummy for a short window; a second F throws it for damage and a knockdown. Launcher (C, Guard) puts the dummy airborne and opens the aerial window; Q and then C finishes it for bonus damage and a knockdown. An expired window releases or lands the target cleanly, and target control interrupts the dummy's attack cycle.
- The dummy cycles four tells: yellow blockable, cyan counterable, red unblockable, and a purple grab that ignores block and applies a grabbed state, escaped with E after a short delay or recovered automatically.

Test sequence:

1. Move within melee range and use LMB to build Focus.
2. Hold RMB while facing the yellow attack, then release RMB and watch the block cooldowns in the HUD.
3. Press E during the cyan riposte window, then Q and E for the stance-combo finisher.
4. Use Space or move away from the red attack; if hit, press E after the short delay to escape knockdown.
5. When the purple grab tell appears, dodge with Space or step out of range; if the grab lands, press E after the short delay to break free.
6. In Flow stance, press F to grab the dummy and F again to throw it.
7. In Guard stance, press C to launch the dummy, then Q and C for the aerial follow-up.
8. Switch to Flow and press RMB with 2 Focus to use the spender.

Validated with Godot 4.8 stable. The combat model has 156 headless checks covering every cooldown, resources, stances, defense, block lockout, dodge, dash, grab and throw, launcher and aerial combos, grabs and escapes, combos, crowd-control recovery, and reset.

## Short version

Blade & Soul's combat is best understood as a contextual action-combat system rather than a fixed skill rotation. Positioning and facing matter; the available actions change with player and target state; combos branch through conditions; many classes switch between stances with different kits; and defense is an active read-and-react layer rather than passive damage reduction.

For a new game, the most useful lesson is to make every ability and enemy attack answer a clear situational question, then express those rules as data instead of hard-coding them into animations.
