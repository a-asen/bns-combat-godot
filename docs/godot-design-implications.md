# Godot design implications

These are proposed design and implementation choices for an original game. They are not claims about Blade & Soul's internal code.

## Recommended combat model

Use four cooperating layers:

1. **Combatant state**: stance, current action, crowd-control state, resources, cooldowns, and active effects.
2. **Ability definitions**: data describing cost, requirements, geometry, timing, tags, and outcomes.
3. **Combat event resolution**: a single path for hits, blocks, counters, dodges, crowd control, and combo unlocks.
4. **Presentation**: animation, audio, UI, camera, and effects react to resolved events rather than deciding combat outcomes themselves.

This keeps the rules testable without scenes, animations, or input hardware.

## Ability data schema

Implement abilities as custom Godot Resource objects. A useful starting schema is:

| Field group | Examples |
| --- | --- |
| Identity | id, display name, description, icon |
| Availability | allowed stances, allowed action states, required self effects, required target effects |
| Cost | resource costs, cooldown, cooldown group, charges |
| Targeting | soft-lock required, maximum range, facing cone, area shape, can hit airborne targets |
| Timing | startup, active window, recovery, input-buffer window, cancel windows |
| Attack tags | blockable, counterable, dodgeable, grab, unblockable, damage type |
| Control tags | knockdown, daze, stun, root, grapple, defense seal |
| Combo tags | condition applied, condition consumed, follow-up unlocked, party-meter contribution |
| Outcomes | damage, resource gain, healing, buffs, movement, defensive window |
| Presentation | animation, sound, effect, camera impulse, UI hint |

Keep balance numbers in data. Keep resolution rules in code. Do not put damage or crowd-control decisions only in animation callbacks.

## Combo graph and contextual input

Represent each ability as a node. An edge exists when one ability can cancel into another during a defined window and the target or player satisfies the edge condition.

Examples:

- attack -> attack during a cancel window.
- knockdown-applying attack -> knockdown follow-up while the target is knocked down.
- successful block -> empowered counter during the counter window.
- stance A launcher -> stance B finisher if the design allows the switch during that window.

Use a small input buffer so a press slightly before a window opens is not lost. The exact buffer duration is a playtest setting, not a researched Blade & Soul value.

For contextual actions, map logical actions such as primary, defense, escape, and context_1 through Godot's InputMap. Let the current combat state decide which ability each logical action invokes. This avoids duplicating physical keybinds across every contextual moveset.

## Defensive resolution

Give every incoming attack explicit tags and resolve them against the defender's current state. A proposed outcome matrix is:

| Attack property | Defender state | Possible result |
| --- | --- | --- |
| Blockable | Active block, valid facing | Reduced or negated damage; optional counter window |
| Counterable | Active counter during its valid window | Attack defeated; counterattack or resource reward |
| Dodgeable | Movement or invulnerability window | Attack avoided |
| Grab | No valid escape or avoidance | Grapple state and defined follow-up rules |
| Unblockable | No attack-specific answer | Damage or crowd control; block alone does not save the defender |

These are design proposals, not a claim that every Blade & Soul attack follows this exact matrix.

Emit one resolved event such as hit, blocked, countered, avoided, or control_applied. Animation, audio, UI, and combo logic should consume that event. This prevents a blocked attack from still applying hit-only effects because two systems resolved it differently.

## Crowd control as a state machine

Each crowd-control definition should specify:

- Which actions remain allowed.
- Whether movement, turning, blocking, or abilities are disabled.
- Which escape inputs exist and whether they have a time window.
- Which follow-up abilities can target the affected combatant.
- Whether the effect contributes to a boss resistance or party meter.
- How the effect interacts with subsequent crowd control.

Drive the contextual UI from the same state. If the UI shows an escape, the combat model must actually accept it.

## Targeting and hit detection in Godot

A practical starting point:

- Use a soft-lock target selector for camera and ability targeting.
- Validate range and facing independently before committing to an ability.
- Use Area3D or ShapeCast3D for melee shapes and projectiles.
- Trigger hit-shape activation from defined active windows, not from the full animation length.
- Use signals or a small event bus for resolved combat events.
- Use AnimationTree for locomotion and action blending, but keep combat logic outside the animation graph.
- If multiplayer is added, make the server authoritative for ability validation and outcome resolution; client prediction can cover movement and presentation.

## Vertical-slice plan

Build one small original class before adding content:

- Two stances with clearly different roles.
- Six to eight abilities: two resource builders, two spenders, one defensive counter, one mobility tool, and one conditional finisher.
- One training dummy that can apply a readable blockable attack, counterable attack, unblockable attack, and grab.
- One knockdown or stun state with a contextual escape.
- One boss pattern that requires filling a visible control meter before a punish window.
- One AI ally only if needed to demonstrate the party meter; do not build full multiplayer for the first slice.

Acceptance criteria:

1. A player can explain why each contextual ability is available.
2. Every dangerous attack has a readable tell and at least one valid counterplay.
3. Stance switching changes real decisions, not only visuals.
4. At least one combo branches through target state and another through a successful defense.
5. Resource builders and spenders create a visible pacing decision.
6. Combat outcomes can be tested headlessly without playing animations.
7. No required defense depends on an unannounced frame-perfect input.

## Main risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Too many contextual buttons | Use a small logical input set and show only valid high-value actions |
| Animation and logic drift | Drive outcomes from data and resolved events; use animation only for presentation |
| Unreadable enemy attacks | Standardize tell language, audio, timing, and attack tags |
| Reaction-only design excludes players | Add input buffering, remapping, difficulty options, and clear windows |
| Stance switching becomes mandatory spam | Give each stance a real situational advantage and a cost or tradeoff |
| Multiplayer later invalidates the model | Keep validation and resolution server-friendly from the start |
| Scope expands into an MMO | Finish the single-player vertical slice before progression, networking, or large content sets |

## Suggested implementation order

1. Headless combat-state and ability-resolution tests.
2. Gray-box movement, soft lock, one stance, and three abilities.
3. Second stance and one cross-stance or conditional combo.
4. Defensive attacks and crowd-control escapes.
5. One boss with a party-style control meter.
6. Playtest for readability and decision quality before adding art or more classes.
