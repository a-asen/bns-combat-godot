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
| `scripts/Hud.cs` | `Control` HUD: health, Focus, stance, guard badge, cooldown list, big E prompt, hints |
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
| RMB | raise (toggle) the guard in Guard stance; press to spend 2 Focus in Flow |
| Q (tap) | switch Guard/Flow stance |
| Q (double tap) | dodge LEFT relative to the camera facing |
| Space | jump (airborne beats the red slam) |
| Shift | dash (movement burst, no invulnerability) |
| F | grab in Flow, then F again inside the hold window to throw |
| C | launcher in Guard; in Flow, the aerial follow-up on an airborne target |
| E (tap) | contextual riposte, finisher, knockdown escape, grab escape |
| E (double tap) | dodge RIGHT relative to the camera facing |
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
- **Persistent toggle guard.** RMB presses the guard up in Guard stance. It has no duration, no meter
  and no cooldown; releasing RMB does nothing, and pressing RMB while it is already up is a no-op. The
  guard stays up through movement, camera, soft lock, hits, blocked hits, knockdown and grabs; it only
  comes down when another combat action is input (LMB, Flow RMB burst, Q stance, dodge, dash, jump, F,
  C, E, reset) — even when that action then fails its own stance/cooldown/resource check. A new guard
  cannot be raised while unable to act. A frontal 120-degree cone blocks (dot >= 0.5); sides and back
  bypass it. Blocked hits keep the shield up and return a `blocked` result that drives the deflection
  animation. Knockdown and grabs keep the guard *state* too; only the shield visual is hidden while
  the player is grounded or held, and it returns on recovery. The four old timed-block cooldown rows
  (`block_release`/`block_cancel`/`block_hit`/`block_expire`) are gone from the model, the HUD and the
  cooldown table.
- **Cooldowns.** One table for 14 actions (`CombatModel.CooldownDurations`) with labels; the HUD lists
  each one with remaining seconds. Focus burst pays 2 Focus at commit.
- **Space jump.** `TryJump` has a 0.55 s airborne window and a 1.4 s cooldown (own row in the table).
  While airborne the player avoids the red unblockable attack entirely — no damage and no knockdown —
  and nothing else: yellow, cyan and purple keep their normal rules. Jumping lowers the toggle guard
  and cancels any deferred tap. The rig rises, hangs, lands with a squash and a dust ring.
- **Stances and combos.** Cyan tells open a 0.45 s riposte window; a riposte cancels the committed
  enemy strike the moment it starts (so even a late press cannot be hit) and opens a 2.5 s combo
  window. The finisher deals 2 in Guard and 3 in Flow. Stance switching costs 0.4 s and lowers the
  guard.
- **Double-tap dodges (single vs double semantics).** `ControlBuffer` resolves the taps with one
  centralized 0.30 s window:
  - **Q**: a single tap is deferred by 0.30 s and then switches stance; a second Q inside the window
    cancels the switch and dodges LEFT instead. Only one of the two ever happens.
  - **E urgent** (riposte window open, or an escape whose delay has passed): fires the context action
    immediately and arms the window. A second E inside that window dodges RIGHT; the deferred single
    action was never queued, so it cannot fire twice. That second E can be rejected as `committed`
    while the riposte is still in start-up/active (every action rejects input while committed), so
    the right dodge only lands once the recovery window allows it — press it again after the swing.
  - **E non-urgent** (nothing available, or only a finisher window): a single tap is deferred and then
    runs the context action; a second E inside the window cancels it and dodges RIGHT.
  - **An urgent second E is always immediate**, even if the first tap was deferred, so a riposte is
    never delayed into missing its window.
  - Any other combat input (LMB, Flow burst, dash, jump, F, C, RMB guard raise is exempt) cancels a
    deferred tap; `R` clears the buffer.
  - Dodges use the existing dodge invulnerability and 0.9 s cooldown, and are perpendicular to the
    current facing (left/right), so camera aim and soft lock steer them. A directional dodge lowers
    the toggle guard like every other combat action.
- **Grab / throw and launcher / aerial.** Flow grab starts a 1.4 s hold; a second F throws for 2 damage
  plus a knockdown control window, and a hold that lapses before the throw's active frame whiffs
  cleanly. Guard launcher puts the dummy airborne for 1.4 s; Q then C deals 3 damage plus a knockdown.
  Target control pauses the dummy and resumes it cleanly afterwards.
- **Enemy tells.** Yellow blockable, cyan counterable, red unblockable (1 damage + knockdown), purple
  grab (no damage, distinct grabbed state). Knockdown and grab both have a delayed E escape (0.35 s /
  0.4 s) with a 4.0 s cooldown each after a successful escape, plus automatic recovery (2.0 s / 1.8 s,
  unchanged). Crowd control locks offence but no longer lowers an existing guard. A large HUD prompt
  names the current E action (`RIPOSTE`, `FINISHER`, `ESCAPE KNOCKDOWN`, `ESCAPE GRAB`, or no context
  action) with its window or cooldown time.
- **Presentation.** A hierarchical primitive rig per fighter (root -> rig -> hip -> torso, head, arms,
  legs, weapon pivot), a ground fan for the enemy telegraph (sized by the locked action's cone/range)
  and for the player's committed swing, a persistent shield slab plus block cone with an idle shimmer,
  a deflection arc on every blocked hit, and a HUD with health, Focus, stance, guard state badge,
  cooldown list, big E prompt, context hints and messages.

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
- **Block.** The toggle guard shows a persistent shield slab plus the frontal block cone with a slow
  idle shimmer (there is no meter to drain and no expiry flash, because the guard has no duration).
  Every blocked hit flashes the shield brighter and spawns a deflection arc aimed along the attacker
  direction plus a spark ring; the guard stays up. The shield is hidden while the player is knocked
  down or held, but the model's guard state persists and the shield returns as soon as the player is
  back on their feet.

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
  boundary expiry, commitment lockdown and movement scales, persistent toggle guard (release is a
  no-op, a repeated raise is a no-op, every combat action lowers it, blocked hits and crowd control do
  not), the absence of the old timed-block rows, Space jump (airborne avoids only the red slam,
  cooldown, guard lowering), 4 s escape cooldowns, the E prompt text, dodge vs dash, riposte/finisher
  and combo windows, stance cooldowns, grab/throw and hold expiry, launcher/aerial and clean landing,
  crowd-control gating, locked enemy direction with sidesteps, and reset.
- `ArenaTests.cs`: XZ flattening, range on the ground plane, camera-relative movement at several
  yaws, the `RightOf` dodge-right basis, arena clamps, movement scale steps, yaw helpers, ground-ray
  aim, and vertical-offset tolerance.
- `ControlBufferTests.cs`: single vs double Q/E (one action only), urgent E never deferred, an urgent
  second E becoming the right dodge, deferred taps cancelled by other input and by reset, and the
  Q/E overlap regressions (a Q after an urgent E is a fresh single tap, not a phantom dodge; a Q
  replaced by a deferred E never fires its stance switch afterwards).
- `SceneTests.cs`: instantiates the real `Main` scene, builds the world/HUD/camera/meshes, advances the
  dummy AI, checks the telegraph mesh, lands a committed hit through the scene's own resolution, raises
  the toggle guard (shield stays up with no duration, a blocked tell keeps it and spawns the deflection
  arc), and checks that target control pauses and then resumes the dummy.
- `AnimationTests.cs`: rig structure for both fighters, effect nodes and their reset, per-tell wind-up /
  strike / recovery silhouettes (weapon pitch, hip drop, lunge) differing by attack kind, slash/thrust/
  shockwave effects following their owner, both a normal and a late-window riposte interrupting the
  enemy strike with no damage and a stagger spin that resolves, phase-seam pose continuity at a 1 ms
  step (wind-up entry, start-up/active and active/recovery for all four tells plus the player lunge),
  the knock-up arc (rises above 0.6 m and lands back down), the jump arc with its landing dust ring, the player knockdown pose entering and leaving, the grab
  lift and tether clearing after the escape, all rig transforms finite and bounded over a 10 s run, and
  `ResetFight()` clearing every effect and pose.

Current result: **424 checks, 0 failures**.

## Notes and simplifications

- Combat geometry is XZ only: a target directly overhead still counts as in range/cone. That keeps the
  rules identical to the 2D model and is covered by `ArenaTests`.
- Aiming is camera-relative (captured mouse) with Tab as the soft lock rather than the 2D cursor aim,
  which is the natural third-person analogue.
- Meshes are primitives, fans and arc ribbons built at runtime; there is no `AnimationPlayer`, no
  skeleton and no external asset. Poses are pure functions of the model state and a few damped blends
  (`CommitPhaseRatio()`, `JumpProgress()`, `EnemyPhase`, `TargetAirborne`, `TargetControlKind`).
- The dummy stands still and attacks on a fixed cadence (idle 1.0 s -> tell -> strike -> recovery), the
  same rhythm as the 2D prototype; it never turns during a locked strike.
