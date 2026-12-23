# BNS combat 3D (C#)

A third-person 3D vertical slice of the combat prototype in this repository, written in C# for
Godot 4.8 .NET/mono. It is a separate Godot project (`csharp_3d/`) with its own `project.godot`;
the 2D GDScript prototype in the repository root is untouched.

Everything is procedural: primitive meshes (`CapsuleMesh`, `BoxMesh`, `CylinderMesh`, generated
ground fans), plain `Control` drawing for the HUD, and code-driven animation. No art assets, no
NuGet test framework.

## Layout

| Path | Purpose |
| --- | --- |
| `project.godot` | Godot 4.8 project, 1280x720, main scene `scenes/Main.tscn` |
| `BnsCombat3D.csproj` / `.sln` | `Godot.NET.Sdk/4.8.0`, `net10.0` |
| `scripts/CombatModel.cs` | Rules only: tuning tables, cooldowns, commitment, block, CC, enemy commitment |
| `scripts/CombatArena.cs` | Pure XZ helpers: flatten, camera-relative movement, clamps, yaw, ground ray |
| `scripts/Main.cs` | `Node3D` scene: world build, input, dummy AI, procedural animation, camera |
| `scripts/Hud.cs` | `Control` HUD: health, Focus, stance, guard meter, cooldown list, hints |
| `scripts/Visuals.cs` | Procedural mesh/material helpers |
| `scenes/Main.tscn` | Playable scene |
| `scenes/TestRunner.tscn` | Headless test scene |
| `tests/*.cs` | Deterministic model, XZ geometry and live-scene tests |

## Controls

| Input | Action |
| --- | --- |
| WASD | move, relative to the camera |
| Mouse | orbit the third-person camera; the player faces the camera direction |
| Tab (hold) | soft lock: face the dummy and let the camera follow it |
| LMB | basic attack (builds Focus) |
| RMB | hold to block in Guard; press to spend 2 Focus in Flow |
| Q | switch Guard/Flow stance |
| Space | dodge (brief invulnerability) |
| Shift | dash (movement burst, no invulnerability) |
| F | grab in Flow, then F again inside the hold window to throw |
| C | launcher in Guard; in Flow, the aerial follow-up on an airborne target |
| E | contextual riposte, finisher, knockdown escape, grab escape |
| R | reset |
| Esc | quit |

## Mechanics

The C# model is a direct port of the 2D prototype's rules; the scene only supplies positions and
presentation.

- **Directional attacks.** `CombatModel.AttackTunings` holds one range and one cone half-angle per
  action. Basic 2.0 m / 65 deg, Focus burst 2.0 / 55, grab 2.2 / 50, throw 3.4 / 90, launcher 2.0 / 50,
  aerial 2.6 / 180 (direction-free), riposte 2.2 / 70, finisher 2.2 / 65, and the four enemy tells at
  40-60 deg and 2.4-2.9 m. Ranges are the 2D pixel values scaled to metres (0.02 per pixel); the cones
  and timings are unchanged. All values are placeholders, kept in one table.
- **Committed direction, active window.** The player's direction is committed when the action starts
  and the enemy's is locked when its telegraph starts. Hits resolve at the active frame against that
  direction: front hits land, side/back/out-of-range swings whiff. Vertical offset is ignored, so range
  and cones are pure XZ rules (documented simplification).
- **Free swings.** Basic, Focus burst, grab attempt, launcher, aerial, riposte and finisher start with
  no target at all; a committed whiff still pays the cooldown, and a whiffed burst has already paid its
  2 Focus at commit. Invalid stance, Focus, crowd-control, cooldown, or context-window checks start
  nothing and cost nothing.
- **Start-up / active / recovery.** `CombatModel.ActionTimings` gives each action its timing and a
  movement scale. Start-up and the active window root the player (grab 15%, aerial 20%) and reject
  other input; recovery allows new actions (dodge cancels it) at 60% movement. Dodge and dash keep
  their own directed movement.
- **Timed active block.** Guard lasts at most 2.0 s, shown by a draining meter on the shield, the HUD
  bar and `Block 1.4s` text. A frontal 120-degree cone blocks (dot >= 0.5); sides and back bypass it.
  Every guard drop goes through one helper (`DropGuard`) and one lockout table:

  | Guard drop | Cooldown | RMB release required |
  | --- | --- | --- |
  | Voluntary release (`block_release`) | 2.0 s | no, the release just happened |
  | Cancelled into an attack or stance switch, or dropped by a knockdown/grab landing (`block_cancel`) | 2.2 s | yes |
  | Blocked a hit (`block_hit`) | 2.4 s | yes |
  | Duration spent (`block_expire`) | 2.6 s | yes |

  Blocked hits, expiry and crowd control all require a real RMB release, so tapping, attacking out of
  guard, stance dancing, or getting knocked down or grabbed cannot refresh the meter (best case is about
  48% guard uptime).
- **Cooldowns.** One table for 17 actions (`CombatModel.CooldownDurations`) with labels; the HUD lists
  each one with remaining seconds. Focus burst pays 2 Focus at commit.
- **Stances and combos.** Cyan tells open a 0.45 s riposte window; a riposte cancels the committed
  enemy strike the moment it starts (so even a late press cannot be hit) and opens a 2.5 s combo
  window. The finisher deals 2 in Guard and 3 in Flow. Stance switching costs 0.4 s and drops the
  guard.
- **Grab / throw and launcher / aerial.** Flow grab starts a 1.4 s hold; a second F throws for 2 damage
  plus a knockdown control window, and a hold that lapses before the throw's active frame whiffs
  cleanly. Guard launcher puts the dummy airborne for 1.4 s; Q then C deals 3 damage plus a knockdown.
  Target control pauses the dummy and resumes it cleanly afterwards.
- **Enemy tells.** Yellow blockable, cyan counterable, red unblockable (1 damage + knockdown), purple
  grab (no damage, distinct grabbed state). Knockdown and grab both have a delayed E escape (0.35 s /
  0.4 s) with their own cooldowns and automatic recovery (2.0 s / 1.8 s). Crowd control locks offence
  and drops the guard.
- **Presentation.** A hierarchical primitive rig per fighter (root -> rig -> hip -> torso, head, arms,
  legs, weapon pivot), a ground fan for the enemy telegraph (sized by the locked action's cone/range)
  and for the player's committed swing, a shield slab plus block cone that scales with the meter, and a
  HUD with health, Focus, stance, guard meter, cooldown list, context hints and messages.

## Animation and effects

Everything is procedural and presentation-only: the model still owns the rules, and `PlayerPos` /
`DummyPos` stay authoritative. All offsets live below the fighter roots and are rebuilt every frame
from damped blends, so nothing accumulates and nothing can drift.

### Rig

`scripts/FighterRig.cs` builds the same hierarchy for both fighters: `Root -> Rig -> BodyPivot
(hip) -> torso, head, arms, legs, WeaponPivot -> weapon`, plus a ground shadow disc. `ResetPose()`
restores the neutral pose, which every presentation update calls before applying a pose, so a
finished effect cannot leak into the next pose.

### Enemy tells (each one is a different silhouette and motion)

| Tell | Wind-up | Strike | Recovery |
| --- | --- | --- | --- |
| Yellow (blockable) | weapon cocked over the shoulder, torso wound back | broad diagonal slash across the body, forward lunge | grounded settle back to rest |
| Cyan (counterable) | crouched coil, weapon pulled to the hip | narrow forward thrust with a lunging step | pull back to guard |
| Red (unblockable) | both arms and weapon raised fully overhead, body stretched up | committed slam, body drops ~0.3 m and squashes | slow rise back to neutral |
| Purple (grab) | crouched reach with both arms | long reach lunge for the hold | pull back |

The active frame of each tell spawns a matching effect: a curved slash arc for yellow, a thin beam for
cyan, an expanding ground shockwave plus camera shake for red, and a small purple burst for the grab.
A successful riposte spins the enemy rig (a visible stagger) and resolves back to neutral.

Every pose is continuous across `start-up -> active -> recovery`: each phase starts exactly where the
previous one ended (hip height, weapon roll, crouch scale and lunge), so there are no single-frame
snaps at the seams. `AnimationTests` samples each seam at a 1 ms step and asserts the residual delta
stays under 0.01 (radians or metres); the player's committed lunge is blended the same way.

### Hit reactions and control states

- **Knock-up.** Launcher/aerial lifts the dummy along a smooth parabola with hang time, a slow spin and
  a shrinking ground shadow; the descent is damped and lands with a dust ring and a squash-stretch pop.
- **Knockdown.** The player interpolates into a grounded pose (fall backwards, arms out) and rises back
  out of it; a thrown/finished dummy uses the same blended grounded pose. Neither snaps.
- **Grab.** The grabbed player is lifted ~0.3 m, tilted and shaken while the hold lasts, with a tether
  beam between the enemy's arm and the player's chest; escaping or auto-recovering pops a purple burst
  and clears the lift.
- **Block.** Blocking shows a scaling shield plus the guard meter, a spark ring on a blocked hit, and
  the existing red "block spent" flash on expiry.

Every effect owns a lifetime and hides itself when it expires (rings are pooled in `scripts/CombatFx.cs`).
Damping uses `1 - exp(-speed * dt)` so behaviour is frame-rate independent, and the airborne sine is
clamped before its fractional power so no NaN can reach a transform.

## Build, test and run

Prerequisites: a .NET **10.x** SDK on `PATH` (check with `dotnet --list-sdks`) and the Godot 4.8
**.NET/mono** editor (the plain build cannot run C#).

No-root Linux setup for x86_64. You need curl, Python 3, a .NET 10.x SDK, and the
Godot 4.8 .NET/mono editor. The standard Godot editor cannot run this project.

```bash
# 1. Install the .NET 10 SDK into your home directory (no sudo)
curl -sSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"

# 2. Download and extract the Godot 4.8 mono editor
mkdir -p "$HOME/godot-mono" "$HOME/.local/bin"
curl -fL "https://github.com/godotengine/godot/releases/download/4.8-stable/Godot_v4.8-stable_mono_linux_x86_64.zip" \
  -o /tmp/godot-mono.zip
python3 -c "import zipfile; zipfile.ZipFile('/tmp/godot-mono.zip').extractall('$HOME/godot-mono')"
chmod +x "$HOME/godot-mono/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64"
ln -sfn "$HOME/godot-mono/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64" \
        "$HOME/.local/bin/godot-mono"
```

Add these lines to `~/.bashrc`, then restart the shell or run `source ~/.bashrc`. Godot finds the SDK
through `PATH`, so this persistence step matters:

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$HOME/.dotnet:$HOME/.local/bin:$PATH"
```

Verify with `dotnet --list-sdks` (a 10.x entry is required) and `godot-mono --version` (expect
`4.8.stable.mono`). `godot-mono` is separate, so your standard `godot` command is not overwritten.
Keep the `GodotSharp/` directory beside the editor binary: the build resolves `Godot.NET.Sdk`,
`GodotSharp`, and the source generators from there. Export templates are only needed when exporting a
build, not for running, testing, or debugging from the editor.

Commands (run from `csharp_3d/`):

```bash
export DOTNET_ROOT="$HOME/.dotnet"          # or /tmp/opencode/dotnet10 on the reference machine
export PATH="$DOTNET_ROOT:$HOME/.local/bin:$PATH"

# 1. import assets and register the C# scripts
godot-mono --headless --path . --import

# 2. build the C# assembly
godot-mono --headless --path . --build-solutions --quit

# 3. deterministic tests (exit code 0 = all checks passed)
godot-mono --headless --path . scenes/TestRunner.tscn

# 4. 10 second play smoke test
godot-mono --headless --fixed-fps 60 --path . --quit-after 600

# 5. play it
godot-mono --path .
```

On the machine this was developed on the paths were
`DOTNET_ROOT=/tmp/opencode/dotnet10`,
`MONO=/tmp/opencode/godot-mono/Godot_v4.8-stable_mono_linux_x86_64/Godot_v4.8-stable_mono_linux.x86_64`,
and the same five commands were run with `$MONO` in place of `godot-mono`.

A plain SDK build also works and writes into `.godot/mono/temp`:

```bash
dotnet build BnsCombat3D.csproj
```

## Tests

`tests/TestRunner.cs` is a headless `Node` scene runner: it prints `N checks, M failures` and exits
non-zero on failure. It covers:

- `ModelTests.cs`: tuning/cooldown table invariants, front/side/back/out-of-range cones for every
  player action and enemy tell, free whiffs with cooldown and Focus costs, active-window timing and
  boundary expiry, commitment lockdown and movement scales, block duration/lockouts/guard-cancel and
  the release-repress exploit, dodge vs dash, riposte/finisher and combo windows, stance cooldowns,
  grab/throw and hold expiry, launcher/aerial and clean landing, crowd-control gating and escapes,
  locked enemy direction with sidesteps, and reset.
- `ArenaTests.cs`: XZ flattening, range on the ground plane, camera-relative movement at several
  yaws, arena clamps, movement scale steps, yaw helpers, ground-ray aim, and vertical-offset tolerance.
- `SceneTests.cs`: instantiates the real `Main` scene, builds the world/HUD/camera/meshes, advances the
  dummy AI, checks the telegraph mesh, lands a committed hit through the scene's own resolution, and
  checks that target control pauses and then resumes the dummy.
- `AnimationTests.cs`: rig structure for both fighters, effect nodes and their reset, per-tell wind-up /
  strike / recovery silhouettes (weapon pitch, hip drop, lunge) differing by attack kind, slash/thrust/
  shockwave effects following their owner, both a normal and a late-window riposte interrupting the
  enemy strike with no damage and a stagger spin that resolves, phase-seam pose continuity at a 1 ms
  step (wind-up entry, start-up/active and active/recovery for all four tells plus the player lunge),
  the knock-up arc
  (rises above 0.6 m and lands back down), the player knockdown pose entering and leaving, the grab
  lift and tether clearing after the escape, all rig transforms finite and bounded over a 10 s run, and
  `ResetFight()` clearing every effect and pose.

Current result: **348 checks, 0 failures**.

## Notes and simplifications

- Combat geometry is XZ only: a target directly overhead still counts as in range/cone. That keeps the
  rules identical to the 2D model and is covered by `ArenaTests`.
- Aiming is camera-relative (captured mouse) with Tab as the soft lock rather than the 2D cursor aim,
  which is the natural third-person analogue.
- Meshes are primitives, fans and arc ribbons built at runtime; there is no `AnimationPlayer`, no
  skeleton and no external asset. Poses are pure functions of the model state and a few damped blends
  (`CommitPhaseRatio()`, `BlockRatio()`, `EnemyPhase`, `TargetAirborne`, `TargetControlKind`).
- The dummy stands still and attacks on a fixed cadence (idle 1.0 s -> tell -> strike -> recovery), the
  same rhythm as the 2D prototype; it never turns during a locked strike.
