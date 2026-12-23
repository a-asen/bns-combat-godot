# Blade & Soul combat research for a Godot game

Unofficial design research and a small combat prototype for an original action-combat game inspired by the original PC MMORPG Blade & Soul. This repository is not affiliated with or endorsed by NCSoft.

## Scope

The research focuses on recurring combat-design patterns in the original PC game, especially mechanics documented around its western launch and in older community references. It is not a current patch manual. Blade & Soul NEO, Blade & Soul Revolution, and Blade & Soul 2 have different systems and should not be mixed into these notes.

All findings are paraphrased. No game assets, dumps, or proprietary content are included.

## Documents

- [Combat overview](docs/combat-overview.md): targeting, contextual abilities, combos, stances, resources, defense, crowd control, and group mechanics.
- [Godot design implications](docs/godot-design-implications.md): a proposed data-driven combat architecture and vertical-slice plan.
- [Sources](docs/sources.md): annotated bibliography, source-quality notes, and research caveats.

## Two prototype versions

- **2D gray-box prototype (GDScript, repository root):** the reference build of the combat rules,
  described in this README.
- **3D vertical slice (C#, `csharp_3d/`):** a third-person, fully 3D port of the same mechanics with
  primitive meshes and procedural animation, plus its own headless C# test suite. See
  [csharp_3d/README.md](csharp_3d/README.md) for controls, mechanics, and the exact build/test/run
  commands.

The two projects are independent Godot projects. The 2D instructions below still apply unchanged.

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

### Directional attacks

Attack direction is data, not magic numbers. `ATTACK_TUNING` in `scripts/combat_model.gd` holds one range and one cone half-angle per action: basic 65 degrees at 96 units, spender 55 at 96, grab 50 at 112, throw 90 at 170, launcher 50 at 100, aerial 180 (direction-free) at 130, riposte 70 at 110, finisher 65 at 110, and the four enemy tells at 40-60 degrees and 118-145 units. The defensive block cone stays a separate rule (`BLOCK_FACING_DOT`, 120 degrees total).

- Attacking never needs an enemy in front of you. Basic attack, Focus burst, grab attempt, launcher, aerial follow-up, riposte, and finisher all start whenever their stance, resource, cooldown, crowd-control, and context-window rules allow it; the swing runs its start-up, active, and recovery and simply whiffs when the active frame finds nothing in the cone and range.
- A hit only lands when the target is inside both the range and the cone when the active window resolves, so side and back hits miss even though the swing itself is always allowed.
- The player's attack direction is committed at the start of the swing; turning the mouse afterwards does not re-aim a strike already in motion.
- The dummy locks its attack direction when its telegraph appears. The cone, the facing line, and the strike all use that locked direction, so sidestepping or walking behind the dummy avoids the hit and the dummy never tracks you through the swing.

### Timed active block

- Block is a timed defence: `BLOCK_MAX_DURATION` is 2.0 seconds of continuous guard. The shield arc drains as a visible meter and the HUD shows `Block 1.4s` while it is up.
- Every way of losing the guard goes through one helper (`_drop_guard`) and one tuning set, so the meter can never be refreshed for free:

| Guard drop | Cooldown | RMB release required |
| --- | --- | --- |
| Voluntary release (`block_release`) | 2.0 | no, the release already happened |
| Cancelled into an attack, stance switch, knockdown, or grab (`block_cancel`) | 2.2 | yes |
| Blocked a hit (`block_hit`) | 2.4 | yes |
| Duration spent (`block_expire`) | 2.6 | yes |

- Each lockout is at least as long as the block itself, so the best cycle of hold -> release -> re-press is about 1.85 s of guard per 3.85 s (48% uptime). Tapping RMB, attacking out of guard, switching stance, or mashing through the cooldown cannot extend that.
- Raising the guard checks all four lockouts and the release flag, so any refresh path fails until both are satisfied.
- Stance switches and grabs never clear the release requirement, and a knocked-down or grabbed player cannot act at all (see the action gate below).

### Motion commitment and animation

Player actions and enemy attacks run a start-up, active, and recovery window from `ACTION_TIMING`:

| Action | Start-up | Active | Recovery | Movement during start-up + active |
| --- | --- | --- | --- | --- |
| Basic attack | 0.10 | 0.10 | 0.20 | rooted |
| Focus burst | 0.14 | 0.12 | 0.26 | rooted |
| Riposte / finisher | 0.08 / 0.12 | 0.10 / 0.12 | 0.18 / 0.24 | rooted |
| Grab / throw | 0.10 / 0.12 | 0.08 / 0.10 | 0.16 / 0.24 | 15% / rooted |
| Launcher / aerial | 0.12 / 0.08 | 0.12 / 0.10 | 0.22 / 0.20 | rooted / 20% |
| Enemy tells | 0.9-1.1 | 0.12-0.14 | 0.9-1.0 | n/a |

- Damage is no longer dealt on the key press: the action commits, and the hit resolves in its active window. A target that is not in the cone and range at that moment produces `attack_miss`, and the cooldown (plus any Focus cost) is already spent, so a committed whiff is a real miss rather than a free press.
- Start-up and the active window reject other input (`committed`), root or slow movement, and the hint line reports the lock. Recovery allows new actions (dodge can cancel it) and moves at 60% speed.
- Dodge and dash keep their own directed movement and are never scaled by the commitment.
- Gray-box animation is procedural: a wind-up line, a sweeping weapon arc sized by the action cone, a lunge ghost, a fading follow-through, a draining block meter with a raise pulse and a "BLOCK SPENT" flash, and shake/flash hit reactions.

### Cooldowns

Every combat action draws from one data-driven cooldown table in `scripts/combat_model.gd` (`COOLDOWN_DURATIONS`), and the HUD lists each action with the seconds it has left. The window is 1120x700: the arena occupies x 32-808 and the cooldown sidebar sits at x 928-1104, beyond the longest swing arc measured from the rightmost player position (784 + 130 = 914), so neither play nor the cooldown text is ever occluded. The sidebar is drawn last and outside the arena. Raw movement, mouse aim, soft lock, and the camera are never gated.

- A successful start spends the cooldown, and a committed swing that whiffs keeps it. Only invalid states are free: wrong stance, not enough Focus, crowd control, an active cooldown, a closed context window, or a missing throw hold do not start the action at all. A failed combo attempt leaves its window open.
- Crowd control wins over offence: while knocked down or grabbed, basic attack, Focus burst, grab, launcher, and stance switch all answer `unavailable`, and only the contextual escape (after its delay) and dodge are available as before.
- Focus is paid when the Focus burst commits (`focus -= 2` in `try_spender`), not when the hit lands, so a whiffed burst keeps its cost and its cooldown. A rejected stance, Focus, crowd-control, or cooldown check still costs nothing.
- Dodge and dash are separate tools: only dodge avoids attacks.
- Grab (F, Flow) is the one offensive action with a target-state prerequisite: a fresh press always commits a grab attempt, but the throw only exists while a hold is live, and a hold that lapses before the throw's active frame whiffs cleanly. Grab holds the dummy for a short window; a second F throws it for damage and a knockdown. Launcher (C, Guard) puts the dummy airborne and opens the aerial window; Q and then C finishes it for bonus damage and a knockdown. An expired window releases or lands the target cleanly, and target control interrupts the dummy's attack cycle.
- The dummy cycles four tells: yellow blockable, cyan counterable, red unblockable, and a purple grab that ignores block and applies a grabbed state, escaped with E after a short delay or recovered automatically.

Test sequence:

1. Move within melee range and use LMB to build Focus. Note that the swing locks you in place for about a third of a second.
2. Hold RMB while facing the yellow attack and watch the block meter drain; hold past 2 seconds to see the guard break, then release RMB and wait out the lockout. Try tapping RMB or attacking out of guard: the meter will not come back early.
3. Press E during the cyan riposte window, then Q and E for the stance-combo finisher.
4. Watch the red tell's cone, then sidestep out of the locked cone with Space or by walking; if hit, press E after the short delay to escape knockdown.
5. When the purple grab tell appears, dodge with Space or step out of its cone; if the grab lands, press E after the short delay to break free.
6. In Flow stance, press F to grab the dummy and F again to throw it.
7. In Guard stance, press C to launch the dummy, then Q and C for the aerial follow-up.
8. Swing with the dummy behind you or out of range: the attack still starts and animates, then reports a whiff and spends its cooldown (and Focus, for the burst). Get knocked down or grabbed and confirm offence is refused until you escape.
9. Switch to Flow and press RMB with 2 Focus to use the spender.

Validated with Godot 4.8 stable. The combat model has 330 headless checks covering free swings with no target that commit and whiff, direction and cone rules for every action, committed directions, active-window resolution and boundary expiry, start-up/active/recovery lockdown and movement scaling, crowd-control action gating, timed block with expiry, guard-cancel and release/repress lockouts, the Focus cost of a whiffed burst, every cooldown, resources, stances, defense, dodge, dash, grab and throw, launcher and aerial combos, enemy direction locking, grabs and escapes, crowd-control recovery, and reset.

## Short version

Blade & Soul's combat is best understood as a contextual action-combat system rather than a fixed skill rotation. Positioning and facing matter; the available actions change with player and target state; combos branch through conditions; many classes switch between stances with different kits; and defense is an active read-and-react layer rather than passive damage reduction.

For a new game, the most useful lesson is to make every ability and enemy attack answer a clear situational question, then express those rules as data instead of hard-coding them into animations.
