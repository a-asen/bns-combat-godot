# Blade & Soul combat overview

## Scope and confidence

This document describes the original PC Blade & Soul MMORPG. It emphasizes recurring design patterns supported by multiple sources. Exact keybinds, numbers, class balances, skill names, and visual tells change between patches and versions, so those details are intentionally caveated. See [sources](sources.md) for the bibliography.

High-level patterns are high confidence. Patch-specific implementations are medium or low confidence unless explicitly stated.

## Executive summary

Blade & Soul combines MMO character builds with fighting-game-like reads and reactions. Its combat repeatedly asks the player to:

1. Position and face the opponent correctly.
2. Read the current player, target, and enemy-attack state.
3. Choose an available ability, defensive response, or escape.
4. Chain into a conditional follow-up before the window closes.
5. Manage stance, class resources, cooldowns, and crowd control.

The result is not simply "press the highest-damage button when it lights up." A simple button sequence can work, but stronger play comes from learning situational combinations and responses [S6].

## 1. Action targeting and spatial combat

Attacks are not purely target-selected. Players generally need to face an opponent, and many abilities affect a range or area in front of the character. Other abilities snap to a nearby target in front of the player [S1].

Consequences for combat:

- Facing, range, and positioning are part of using an ability correctly.
- Movement is combat-relevant, not just travel between fights.
- Attacks can be intercepted and positioning can create or prevent opportunities [S7].
- Vertical movement and aerial movement add another spatial layer, although their exact importance varies by content and class [S7].

Design takeaway: a soft target lock can reduce camera frustration, but it should not erase facing, range, or positioning requirements.

## 2. Contextual abilities and action-reaction play

The action bar is dynamic. Available abilities change when the player or opponent enters a particular state [S1][S8].

Documented examples include:

- Blocking an attack can expose a counterattack option.
- Being knocked down changes the available actions to recovery or escape options.
- Some responses are time-limited, so the player must react within a window [S1][S8].

This turns the interface into part of the combat model: the game communicates "what can I do now?" by replacing or highlighting actions instead of showing one static bar at all times.

Design takeaway: contextual actions should be deterministic and readable. The player should be able to learn why an action appeared and how long the opportunity lasts.

## 3. Combos are conditional graphs, not one fixed rotation

A combo is a fluid sequence of abilities, but its valid branches depend on state [S1][S2]. The sources describe three recurring patterns:

| Pattern | What unlocks it | Example interpretation |
| --- | --- | --- |
| Conditional combo | A condition on the player or target, such as knockdown or stun | Knock down a target, then use an ability enabled by that state |
| Situational combo | The opponent's current situation, such as being rooted | Root a target, then place a persistent area attack on its location |
| High-impact combo | A sequence or successful interaction empowers a follow-up | A successful block empowers a rapid counterattack [S2] |

Group combos extend the same idea across players. One player can apply a condition that enables another player's follow-up [S1][S2].

A contemporary preview also describes a skill floor and ceiling: basic repeated input can produce a simple chain, while learned combinations vary with attack, defense, counterplay, and party context [S6].

Design takeaway: represent combos as abilities plus prerequisite conditions and cancel windows. Do not reduce them to a single ordered list per class.

## 4. Stances create moveset switching and tradeoffs

Many classes use stances or modes with different available skills. Switching can happen during combat and can be part of the class's combo plan [S4][S9].

Examples:

- Blade Master is described as switching between Basic Stance and Draw Stance, with stance-exclusive skills and fast mid-fight switching [S9]. Its overview also highlights parrying, evading, counterattacking, and offensive Draw Stance pressure [S3].
- Soul Fighter manually switches between Kung Fu Stance and Elemental Stance. Kung Fu emphasizes close-range reactions, dashes, counters, and invulnerability tools; Elemental trades some of that immediacy for ranged control and longer cooldowns [S4].

This should not be generalized into one identical rule for every class. The number of stances, their fiction, their inputs, and their resource interactions are class- and patch-specific.

Design takeaway: a stance should change decisions, not just animation or damage. Good stance switching creates a real tradeoff and enables cross-stance combo planning.

## 5. Resources, cooldowns, and build customization

Classes use resources to pace their kits. Examples from the community wiki:

- Blade Master builds Focus through basic actions and spends it on larger abilities [S3].
- Soul Fighter has stack-based mechanics such as Chi and Anima, with abilities that generate, consume, or convert stacks [S4].

These systems make basic abilities useful beyond their direct damage: they can be builders, setup tools, defensive triggers, or combo prerequisites. Cooldowns and stance tradeoffs add another layer of pacing [S4].

Older documentation also describes out-of-combat skill-tree customization and saved build pages [S2]. That specific progression system is version-dependent, but the underlying design lesson is durable: builds can change which situational tools and combo branches are available.

Design takeaway: give each class one small set of legible resource rules. Avoid stacking several currencies unless each one changes a distinct decision.

## 6. Defense is an active read-and-react layer

Launch coverage explicitly identifies dodge, parry, block, and counter among the combat verbs, alongside positioning and awareness [S7]. Other sources describe blocking into a counter opportunity and state-dependent recovery actions [S2][S8].

The broad pattern is:

1. An opponent attack has properties and a readable tell.
2. The defender's state, facing, timing, and chosen response determine the result.
3. A successful defense can create a counter window or resource opportunity.
4. Some attacks require a different response rather than holding one universal defense.

Community class guides describe blockable and unblockable attack tells and class-specific defensive or invulnerability responses [S10]. Exact colors, areas, keybinds, and timing windows should not be treated as universal; they vary by attack, class, and version.

Design takeaway: attack tags and defense states should produce understandable outcomes. Avoid making one button the correct answer to every attack, and avoid untelegraphed unavoidable damage.

## 7. Crowd control changes the available moveset

Status effects do more than deal damage or disable a character. They can change which controls and abilities are available [S1][S5].

The community wiki distinguishes:

- Soft crowd control, which may allow a backstep, retreat, or other limited response.
- Hard crowd control, such as stun or grapple, which generally requires a specific escape mechanic.
- Effects that seal particular categories, such as defenses or movement skills [S5].

Knockdowns, grabs, roots, stuns, and similar states also create conditional combo windows for the opponent [S1][S2][S5].

Design takeaway: define crowd control as a state with allowed actions, escape rules, duration, and follow-up tags. "Stunned" is not enough implementation detail.

## 8. Bosses turn individual combos into party mechanics

Against ordinary targets, one player may apply a condition and immediately exploit it. Bosses can resist that pattern. Older documentation describes boss combo meters: coordinated abilities fill condition-specific bars, after which the boss becomes vulnerable to the corresponding control effect and follow-up damage [S1][S2].

This shifts the combo graph from one player's rotation to a timed party objective:

apply pressure -> fill the required condition meter -> control the boss -> exploit the opening

Design takeaway: boss encounters can ask for coordination without relying only on larger health pools. Use visible progress, clear roles, and a definite punish window.

## 9. PvE and PvP emphasize different parts of the same system

- PvE emphasizes tells, positioning, defensive responses, party combos, and boss-state management [S1][S2][S7].
- PvP puts more pressure on reading opponents, escaping crowd control, managing defensive options, stance switches, and choosing burst windows [S5][S9].

The exact PvP balance is extremely patch-dependent. For a new game, the durable lesson is that the same state rules create both PvE encounters and player-versus-player mind games.

## Design pillars to carry into an original game

| Pillar | Player question |
| --- | --- |
| Spatial action combat | "Am I in range, facing correctly, and positioned safely?" |
| Contextual abilities | "What does the current state allow me to do?" |
| Conditional combos | "What follow-up does this success or target state unlock?" |
| Stance switching | "Which moveset fits this moment, and what do I give up?" |
| Resource pacing | "Do I build, spend, save, or convert now?" |
| Active defense | "Which response beats this specific attack?" |
| Crowd-control states | "Can I act, escape, or only wait for help?" |
| Party boss mechanics | "What must the group complete before the punish window?" |

## What not to copy literally

Use original class names, ability names, fiction, art, audio, interface assets, numbers, and encounter layouts. Treat Blade & Soul as evidence that contextual action combat can work in a persistent-world game, not as a content checklist.
