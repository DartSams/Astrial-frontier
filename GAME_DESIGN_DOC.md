# Astral Frontier — Game Design Document

> **Historical snapshot:** This design document describes the game as of December 26, 2026, 6:10 PM ET. The current build has newer enemy models, abilities, music, and an updated expedition loop. See [README.md](README.md) for the current overview.

*Current-implementation design doc · snapshot of the Unity scripts as of Dec 26, 2026, 6:10 PM ET · art direction updated to the Elden Ring style*

---

## 1. Executive Vision & Unified Identity

### Elevator pitch
**Astral Frontier** is a single-player PvE looter-extraction shooter set on the **Shattered Crystal Sectors**: fractured moons torn loose by **Astral Resonance storms**, drifting in pieces through open space. You are an **Astral Salvager**, a frontier hunter who drops onto a sector, crosses its Energy Bridges, hunts the monsters that feed on the crystals, and **shatters the resonance crystals off the Apex Crystal Beast** to harvest them as catalysts. Nothing you pick up is yours until you survive the **Extraction Beacon** holdout and bank it in your permanent **Stash**.

### Core fantasy
> Drop in. Cross the bridges. Break the Beast. Get out with the haul.

Every system serves that one sentence:

| Pillar | What it means in play | Systems that deliver it |
|---|---|---|
| **Salvage** | Monsters and the Apex are walking treasure. You break them apart for parts, mods and materials. | Breakable boss parts, loot tables, chests, destructible crystals, explosive barrels |
| **Risk** | Carried loot is lost if you die or fall into the Astral Abyss. Greed is a choice. | Carried vs Stash inventory, death penalty, extraction holdout |
| **Resonance** | The crystals are power. Precision hits charge your gun; harvested parts power your skills; the Fate Terminal gambles them. | Astral Resonance Overcharge, part-driven Skill Tree, Fate Wheel |
| **Frontier traversal** | The world is broken, so you travel it by Energy Bridge and ballistic Jump Pad. | Seeded procedural archipelago, clear-corridor world generation |

### The world in one paragraph
Resonance storms shattered a chain of moons into floating islands. The crystals left behind sing with energy, and the creatures that grew around them (Crystal Stalkers, Void Marksmen, Solar Juggernauts, Arc Skirmisher Drones) guard it. At the heart of each sector sits an **Apex Crystal Beast**, whose four crystal growths are the richest salvage in the frontier. Salvagers stage from a **Frontier Outpost**, push across the drifting islands, and call extraction from a **Golden Extraction Beacon** on a raised overlook.

### Art direction — Elden Ring style (updated direction)
The target look is now an **Elden Ring** art style, replacing the earlier bright neon cel-shaded look.

- **Weathered dark-fantasy PBR lighting.** Physically based materials with worn, tarnished surfaces, soft realistic light falloff and deep shadow, instead of flat two-band cel shading.
- **Golden-hour twilight sky and atmospheric mist.** Low warm sun, dusky amber-to-slate skies, and layered mist between the drifting islands that also doubles as natural distance fog for the render-distance system.
- **Drifting Grace-gold motes.** Slow golden particles in the air, gathering around safe places (the Outpost, shrines, the Extraction Beacon) to guide the eye toward safety and reward.
- **Material palette:** tarnished iron, mossy gothic stone, and antique gold for structures, armor and weapons.
- **Muted accents:** glintstone blue-green and ember orange replace the saturated neon cyan, violet and orange. Element identity stays readable (Astral = glintstone, Void = dusky violet, Solar = ember, Arc = pale storm blue, gold = extraction and reward) but sits inside the muted, weathered palette.
- **Ruins as storytelling:** the gothic temples, spires, archways and watchtowers already in the world suit this direction; they should read as ancient, moss-covered and half-collapsed.

**Current state vs target:** the build still uses the cel-shaded `AstralCelShader`, the neon-accented skybox and glowing crystal materials, so the Elden Ring look is a direction to implement, not something in the game yet. The world, player, boss and props use Blender-made FBX models. The four guns and the three new enemy types are still assembled at runtime from primitive shapes, which is the main reason the game still reads as a prototype (see Section 6).

### Audio direction
- **Menu:** ~104 BPM acid-jazz lounge (`BGM_MenuLounge`), the calm before a drop.
- **In-sector action:** ~126 BPM funk-rock skirmish groove (`BGM_ExploreGroove`).
- **Battle:** ~142 BPM full-throttle funk-rock anthem (`BGM_CombatBoss`) for boss fights, extraction waves and active combat.
- **Adaptive director:** `PersonaAudioDirector` crossfades into combat in 0.45 s, holds combat energy for 12 s after the last threat, and fades back over 1.8 s. Pausing ducks the music to 45% volume and muffles it through a 1,200 Hz low-pass filter.
- **Tactile feedback:** crisp UI hover, confirm, back, tab, pause, skill-unlock and Fate Wheel sounds, plus meaty hit, crit and part-break impacts.

### Gunplay feel
Tight over-the-shoulder (or first-person) shooting with ADS, recoil and bloom per gun, hitmarkers, "WEAK!" crit callouts, micro hit-stop, hit flashes, knockback and impact sparks, so every hit reads as a real strike.

---

## 2. Core Gameplay Loop: Clear Start → Middle → Finish

### The expedition in three phases

```mermaid
flowchart LR
    A["PHASE 1 · DROP-IN & PREPARE<br/>Frontier Outpost spawn pad<br/>Pick guns 1-4 · Starter chest<br/>Resupply · Fate Terminal · Skill Tree"]
    B["PHASE 2 · PUSH & HUNT<br/>Cross Energy Bridges / Jump Pads<br/>Clear mixed enemy squads<br/>Loot chests, shrines, crystals"]
    C["PHASE 2b · APEX HUNT<br/>Boss Sanctuary<br/>Shatter 4 crystal parts<br/>Defeat the Apex Crystal Beast"]
    D["PHASE 3 · CALL EXTRACTION<br/>Extraction Overlook<br/>Hold X at the Golden Beacon<br/>Survive 10 s holdout wave"]
    E["FINISH · LOOT SECURED<br/>Carried loot banked to Stash<br/>Slot parts into Skill Tree<br/>or wager them at the Fate Wheel"]
    W["WIPE<br/>Death or fall into the Abyss<br/>All carried loot lost<br/>Respawn at the Outpost"]
    A --> B --> C --> D --> E
    E -->|"Next expedition (F5 new seed)"| A
    B -.-> W
    C -.-> W
    D -.-> W
    W -.-> A
```

### Phase 1 — Drop-In & Prepare (Start)
- The world generates from a seed (random each Play, shown as a world-seed pill on the main menu). Press **Deploy to Frontier**.
- You start on the **Outpost Spawn** island (Golden Outpost Garrison biome), facing the first Energy Bridge, which is always a bridge.
- Around the outpost, placed off the paths: the **Fate Terminal**, an **Outpost shelter** with a **Field Resupply Station** (full health + magazine refill, 8 s cooldown), a **Starter Supply Chest**, cover barriers and crystals.
- Prepare: choose your gun (`1`–`4`), pick your camera (`V`), check the Stash and Skill Tree (`Tab`, `K`).

### Phase 2 — Push & Hunt (Middle)
- Travel outward across **3–4 main-path combat islands** plus **1–2 side loot spurs**, linked by Energy Bridges or paired ballistic Jump Pads.
- Each combat island holds a squad of **2–4 Crystal Stalkers**, about 45% of which the Enemy Variety Director swaps for Void Marksmen, Solar Juggernauts or Arc Skirmisher Drones, plus up to 2 extra flankers. Squads grow with depth.
- Four biomes vary the look and landmarks: **Obsidian Spire Ruins** and **Amethyst Rift Ridge** (Ruined Temples with buff shrines or apex caches), **Golden Outpost Garrison** (shelter with resupply and cache), **Cyan Crystal Shelf** (Watchtower with a cache on its sniper deck).
- Side objectives: loot chests, high-tier caches, **Astral Buff Shrines**, shootable **explosive barrels** (chain reactions) and **destructible crystals** (shatter AoE).
- **Apex hunt:** the **Boss Sanctuary** (26 m radius arena, Obsidian Spire Ruins) holds the Apex Crystal Beast and 2 Sanctuary Guards (155 HP each). Shatter its **4 crystal parts** (each drops a harvestable part and staggers the boss for 2.2 s), then finish it for high-tier boss loot.

### Phase 3 — Call Extraction & Escape (Finish)
- The **Extraction Overlook** branches off the Boss Sanctuary and holds the **Golden Extraction Beacon**.
- Stand within 5.5 m and **hold `X`** to start extraction (you must be carrying loot). A golden sky beam lights up.
- **Holdout:** stay inside the 8.5 m extraction zone for **10 seconds**. 3 Crystal Stalkers spawn, and the Enemy Variety Director adds a Solar Juggernaut, a Void Marksman and 2 Arc Skirmisher Drones. Leaving the zone cancels extraction.
- **Finish:** when the timer ends, all carried boss parts and loot move into the permanent **Stash**.

### Where the start and finish are unclear today (honest status)
- There is **no dedicated drop-pod landing** yet; you simply appear on the Outpost pad.
- There are **no waypoint markers**; the HUD objective pill only shows "APEX GUARDIAN · N PARTS", "EXTRACT AT BEACON" or "EXTRACTING".
- Extraction ends with a notification only. There is **no Expedition Complete screen**, and the boss respawns after 12 s, so a run has no formal ending.
- These are the top roadmap items (Section 7).

### Risk–reward layer

| Layer | Rule | Why it matters |
|---|---|---|
| **Carried loot** | Everything picked up during a run. Lost on death or on falling below y = −25 (the Astral Abyss). | Creates tension: push deeper or cash out? |
| **Permanent Stash** | Loot banked by extraction. Safe from death. | Long-term progress and Skill Tree fuel. Not yet saved to disk, so it resets when the scene reloads. |
| **Part-driven Skill Tree** (`K`) | Only **extracted** boss parts can be slotted into the 6 nodes across Hunter, Assassin and Mage branches. | Turns boss parts into permanent power. |
| **Fate Terminal / Fate Wheel** (`G`) | Wager any unslotted harvested part (carried or stashed): **50% Ascended** (1.55x node power), **15% Corrupted Mythic** (2.2x node power, but +15% damage taken per Mythic part slotted), **35% Bust** (part destroyed). | Optional high-stakes gamble on your salvage. |

---

## 3. How to Play & Complete Controls Reference

### Quick start
1. On the main menu choose **Deploy to Frontier** (`Enter`).
2. Loot the starter chest, pick a gun with `1`–`4`, and cross the first bridge.
3. Fight through the islands. Aim for heads and glowing boss parts; 3 precision hits charge **Astral Resonance**.
4. In the Boss Sanctuary, break all 4 of the Apex's crystal parts, collect the glowing drops (`E`), and defeat the boss.
5. Go to the Extraction Overlook, hold `X` at the Golden Beacon and survive 10 seconds to bank your loot.
6. Spend banked parts in the Skill Tree (`K`) or gamble them on the Fate Wheel (`G`), then press `F5` for a new sector.

### Controls

| Input | Action | Notes |
|---|---|---|
| `W` `A` `S` `D` | Move | Walk 7.2 m/s |
| `Left Shift` or `Left Ctrl` | Sprint | 10.5 m/s; disabled while aiming |
| `Space` | Jump / Double Jump | Jump force 7.8 |
| Mouse | Look | Sensitivity 0.5–6.0 in Settings; Invert Y option |
| `V` | Toggle 1st / 3rd person | Smooth blend; 1st person shows a camera-mounted weapon viewmodel and hides the body |
| `Left Click` | Fire | Hold for full-auto guns (Pulse Rifle, Auto Rifle) |
| `Right Click` (hold) | Aim down sights | FOV narrows to 45 (49 in 1st person); move speed ×0.68; recoil ×0.62 |
| `R` | Reload | Also auto-reloads when firing on an empty magazine |
| `1` `2` `3` `4` | Select gun | Pulse Rifle, Hand Cannon, Auto Rifle, Scatter Shotgun |
| Mouse Scroll | Cycle guns | |
| `Q` | Solar Grenade | Parabolic grenade, 85 damage, 5.5 m radius, 6 s cooldown |
| `E` | Overclock Surge **or** Interact | Picks up loot / opens chests / uses shrines and resupply when one is highlighted; otherwise activates Overclock Surge |
| `C` | Stealth Blink | 7.5 m swept blink, 4 s cloak, next hit deals 2.5x, 5 s cooldown |
| `F` | Space-Magic Nova | 85 damage, 7.5 m radius, staggers the boss 1.8 s, 14 s cooldown |
| `Tab` or `I` | Inventory | Carried / Stash, equip weapon mods, use consumables, drop items |
| `K` | Skill Tree | Slot extracted boss parts |
| `G` | Fate Wheel | Wager harvested parts |
| Hold `X` | Start extraction | Within 5.5 m of the Golden Beacon, while carrying loot |
| `H` or `F1` | Controls menu | |
| `F5` | Generate new random world | |
| `Esc` | Pause / close overlay | Pause menu: Resume, New Random World, Inventory, Skill Tree, Controls, Settings, Restart Expedition, Main Menu |
| `Enter` or `Space` | Deploy | Main menu only |

**Settings today:** Master Volume, Mouse Sensitivity, Field of View (55–95), Invert Mouse Y-Axis, Reset Defaults. There is no render-distance or graphics-preset option yet.

---

## 4. Weapons & Guardian Abilities

### The four guns (`ExoticWeaponController.cs`)

| Gun | Key | Fire mode | Mag | Damage | Crit mult. | Cadence | Range | Reload | Spread hip / ADS |
|---|---|---|---|---|---|---|---|---|---|
| **Astral Pulse Rifle** (cyan) | `1` | 3-round burst, repeats while held | 36 | 22 per round | 1.6x | 0.065 s between rounds, 0.28 s between bursts | 95 m | 1.45 s | 0.011 / 0.002 |
| **Void Hand Cannon** (violet) | `2` | Semi-auto, heavy | 10 | 62 per shot | 2.0x | 0.38 s per shot | 85 m | 1.60 s | 0.008 / 0.0012 |
| **Solar Auto Rifle** (orange) | `3` | Full-auto | 45 | 15 per round | 1.45x | 0.095 s per round (~10.5 rounds/s) | 85 m | 1.75 s | 0.018 / 0.0055 |
| **Arc Scatter Shotgun** (blue) | `4` | Pump, 8 pellets | 6 | 18 per pellet (144 max) | 1.5x | 0.68 s per shot | 34 m | 2.00 s | 0.056 / 0.036 |

- Each gun keeps its own magazine when you switch. Switching takes 0.14 s. Reserve ammo is unlimited.
- **Critical hits:** boss parts always count as crits; Crystal Stalkers crit when hit more than 1.05 m above their base; the new enemy types crit above 1.25 m; a Stealth Blink crit applies to any hit.
- **Weapon mods** (one equipped at a time from the Inventory): damage mods add their full bonus to damage; crit mods add their full bonus to crit damage plus 35% of it to base damage.
- The Insect Glaive has been removed. `EnergyGlaive.fbx` is still in the Models folder but unused.

### Astral Resonance Overcharge
- Every precision hit (boss part or crit) adds 1 Resonance stack. At **3 stacks** the gun is **Overcharged**.
- The next trigger pull deals **2x damage** and releases a **cosmic shockwave** (3.8 m radius, 75% of the shot's damage as splash).

### Guardian abilities (`PlayerController.cs`)

| Ability | Key | Effect | Cooldown |
|---|---|---|---|
| **Solar Grenade** | `Q` | Thrown in an arc (launch 19.5 m/s + 4.8 up, detonates on impact or after 2 s). 85 damage in 5.5 m; boss parts take 85%. | 6 s |
| **Overclock Surge** | `E` | Instantly refills the active magazine; +35% fire rate and +25% damage for 5 s. | 10 s |
| **Stealth Blink** | `C` | Blinks 7.5 m forward (swept, stops at walls), 4 s cloak, next hit deals 2.5x (+0.5x per Phantom Step part multiplier). | 5 s (reduced by Phantom Step) |
| **Space-Magic Nova** | `F` | 85 damage to everything within 7.5 m; boss parts take 75%; staggers the boss for 1.8 s. | 14 s |

### Player survivability
- 100 HP. No passive regeneration; heal with consumables, shrines or resupply stations.
- Death lasts 2.2 s, then respawn at the Outpost with full health and no carried loot.

### Astral Buff Shrines (`E`, 30 s buff, 60 s recharge)

| Shrine | Buff |
|---|---|
| **Void Haste** | +30% movement speed |
| **Overcharge** | +25% weapon damage and fire rate |
| **Aegis Ward** | Full heal and 35% less incoming damage |

### Skill Tree (`K`) — 6 nodes, powered by extracted boss parts

| Branch | Node | Base bonus (× part multiplier) |
|---|---|---|
| Hunter | Exotic Frame Tuning | +20% weapon damage |
| Hunter | Part Shredder | +30% damage to breakable boss parts |
| Assassin | Sky Reaper | +35% Aerial Energy Glaive Damage — **legacy node, does nothing since the Glaive was removed** |
| Assassin | Phantom Step | −25% Stealth cooldown (max 55%) and +0.5x Stealth crit |
| Mage | Cosmic Surge | +40% Nova damage |
| Mage | Gravity Well | +30% Nova radius and −20% Nova cooldown (max 50%) |

Part multipliers: Standard 1.0x, Ascended 1.55x, Corrupted Mythic 2.2x (each slotted Mythic part also adds +15% damage taken).

---

## 5. Bestiary & Combat Encounters

| Enemy | Role | HP | Behavior & attacks | Drops |
|---|---|---|---|---|
| **Crystal Stalker** | Melee pack hunter | 140 (Sanctuary Guards 155) | Patrols, chases at 6.8 m/s from 28 m, 0.32 s crouch windup then a swept leap-bite for 14 damage, 2.2 s cooldown | 1–2 items from the standard table |
| **Void Marksman** | Long-range sniper | 95 | Keeps 14–32 m, aggro at 42 m; 0.85 s targeting laser (tracks, then locks for the last 30% so you can dodge); Void bolt 22 damage at 44 m/s; 2.6 s cooldown | Standard table + 45% Void Optic Lens (Rare) |
| **Solar Juggernaut** | Heavy bruiser | 260 | Marches at 4.6 m/s, aggro at 32 m; within 5.5 m winds up 0.75 s with a warning ring, then molten ground slam: 28 damage in 5.8 m plus knockback; 3.0 s cooldown | Standard table + guaranteed Solar Furnace Core (Exotic) |
| **Arc Skirmisher Drone** | Fast aerial harasser | 65 | Hovers 2.6–4.2 m up, orbits at ~11.5 m, aggro at 36 m; 0.35 s charge then a 3-bolt Arc burst (9 damage each, 0.14 s apart); 2.35 s cooldown | Standard table + 40% Arc Gyro Capacitor (Uncommon) |
| **Apex Crystal Beast** (boss) | Sector apex, part-break target | 1,400 body | Detects at 36 m; Crystal Lunge (0.65 s crouch telegraph, 22 damage) or Crystal Slam AoE (0.85 s ring telegraph, 28 damage in 5.8 m) every 3.2 s; staggered 2.2 s per part break, 1.8 s by Nova; respawns 12 s after death | 3–4 high-tier items (see below) |

**Standard drop table** (1 item 45%, 2 items 55%): Prism Stalker Fang 28%, Void Crystal Shard 26%, Nano-Medkit (+45 HP) 20%, Shield Capacitor Cell (+65 HP) 14%, Pulse Coil weapon mod 12%.

**Boss drops:** Astral Titan Heart (Exotic, 35% Astral) + Astral Singularity Barrel (+30% damage, 38%) or Solaris Overdrive Core (+24% crit) + Sovereign Crown Fragment or Prism Core (Exotic) + 65% Quantum Med-Injector (+80 HP).

### Apex Crystal Beast breakable parts

| Part | Part HP | On break |
|---|---|---|
| Crown Horns | 170 | Detaches, drops a harvestable part, staggers boss 2.2 s |
| Left Wing Crystal | 190 | Same |
| Right Wing Crystal | 190 | Same |
| Tail Reactor Core | 160 | Same |

Part damage also deals 65% of that damage to the boss body. Harvested parts are picked up with `E` within 4.5 m.

### Encounter structure
- **Combat islands:** 2–4 stalkers, ~45% replaced by the three new types (round-robin), plus up to 2 flankers (a drone and a marksman) placed 5.5–9.5 m from encounter anchors. Nothing new spawns within 16 m of the Outpost pad.
- **Boss Sanctuary:** Apex + 2 Sanctuary Guards.
- **Extraction holdout:** 3 stalkers + 1 Solar Juggernaut, 1 Void Marksman, 2 Arc Skirmisher Drones.

### Environmental hazards and tools
- **Explosive barrels:** 20 HP, 75 AoE damage in 8.5 m, chains to other barrels and crystals.
- **Destructible crystals:** 45 HP, shatter for 45 AoE damage in 8 m, respawn after 35 s.
- **Jump Pads:** paired ballistic launchers between islands with a large height difference or gap.
- **Astral Abyss:** falling below y = −25 kills you and loses carried loot.

---

## 6. Current Implementations Inventory (What's Built Today)

| System | Status | What's in the build |
|---|---|---|
| **Procedural world generation** | Built, clearance pass done | Seeded archipelago: Outpost Spawn, 3–4 main combat islands, 1–2 loot spurs, Boss Sanctuary, Extraction Overlook (7–9 islands), 4 biomes, Energy Bridges or Jump Pads, sky vista. Clear corridors are reserved before props spawn: 5.0 m bridge corridor half-width with 7.5 m aprons, 6.0 m landing pads, 4.2 m travel-lane half-width, 7.5 m spawn, 12 m boss arena and 8.0 m extraction clear circles, 4.5 m jump-pad clearance, 2.0 m gap between obstacles, plus a post-generation sweep that relocates or removes blockers. `F5` regenerates. |
| **Start / finish flow** | Partial | Fixed Outpost start facing the first bridge and a working extraction holdout exist, but no drop-pod intro, waypoints, or Expedition Complete screen. |
| **Physics & collision** | Built | `CollisionUtility`: solid mesh colliders, swept CharacterController movement, obstacle avoidance, ground-ahead checks, entity separation, safe grounded spawns. Stealth Blink is swept so it can't pass through walls. |
| **Player & camera** | Built | 3rd-person over-the-shoulder and 1st-person with `V`, ADS, sprint, double jump, death orbit camera. |
| **Weapons** | Built (art pending) | 4 guns with per-gun stats, recoil, bloom, tracers, Resonance Overcharge. Gun models are runtime primitive assemblies. |
| **Abilities** | Built | Solar Grenade, Overclock Surge, Stealth Blink, Space-Magic Nova. |
| **Enemies** | Built (art pending) | Crystal Stalker (scaled boss model), Void Marksman, Solar Juggernaut, Arc Skirmisher Drone (primitive-built), Enemy Variety Director for mixed squads and extraction waves. |
| **Boss & part breaking** | Built | 1,400 HP Apex with 4 breakable parts, telegraphed lunge and slam, stagger, part drops, 12 s respawn. |
| **Hit-feel system** | Built | Hit flash, directional sparks, knockback, camera punch, hit-stop (20 ms crits, 30 ms Nova, 55 ms part breaks), hit/crit/part-break SFX, hitmarkers, "WEAK!" and "PART BREAK!" callouts. |
| **Loot, inventory & stash** | Built | Rarity tiers Common → Astral, categories Monster Part / Weapon Mod / Consumable / Core Material, carried vs stash, equip mods, use consumables, drop items (`Tab`/`I`). |
| **Extraction** | Built | Hold `X`, 10 s holdout, zone check, wave spawns, bank to Stash. |
| **Skill Tree** | Built, one stale node | 6 nodes, extracted parts only; Sky Reaper still references the removed Glaive. |
| **Fate Wheel** | Built | 50 / 15 / 35 odds, opened with `G` from anywhere (the Outpost Fate Terminal is currently a decorative prop). |
| **World interactables** | Built | Loot chests, high-tier caches, 3 shrine types, resupply stations, explosive barrels, destructible crystals, jump pads. |
| **Adaptive audio** | Built | 3 music loops, combat crossfades, pause ducking, 10 UI/gameplay SFX plus impact SFX. |
| **UI** | Built | Main menu and pause (user approved), in-game HUD, inventory, controls, skill tree, Fate Wheel, loot hover cards. The user still finds the in-game UI weak. |
| **Art direction** | Target changed, not yet implemented | User moved the target to an Elden Ring style (dark-fantasy PBR, golden-hour twilight, mist, Grace-gold motes, tarnished iron, mossy gothic stone, antique gold, muted glintstone/ember accents). Build still renders with the cel-shaded shader and neon accents. |
| **3D assets** | Partial | FBX: Hunter (static + rigged), Crystal Beast, islands, bridge, jump pad, beacon, Fate Terminal, outpost, temple, watchtower, spire, archway, cover, crates, crystals, ringed planet. Missing dedicated models for the 4 guns and 3 new enemies. |
| **Render distance & performance presets** | Not built yet | No render-distance slider, distance culling or Low/Medium/High/Ultra presets in the scripts at snapshot time. Requested by the user and in progress separately. |
| **Persistence** | Not built | Stash, skills and settings live in memory only; Restart Expedition reloads the scene. |

---

## 7. Roadmap / Next Polish Milestones

1. **Clear start:** drop-pod landing on the Outpost pad with a short intro beat and an expedition briefing ("Hunt the Apex Crystal Beast, then extract").
2. **Guidance:** objective waypoints and distance markers for the Boss Sanctuary, Extraction Beacon and dropped parts; a phase tracker on the HUD.
3. **Clear finish:** after extraction, show an **Expedition Complete** screen with run stats (kills, parts broken, loot secured, time) and choices: next sector, Skill Tree, Fate Wheel, main menu. Stop the boss respawning once extraction is complete.
4. **Art pass (Elden Ring direction):** move lighting and materials from cel shading to weathered dark-fantasy PBR; add the golden-hour twilight sky, atmospheric mist and drifting Grace-gold motes; retexture structures and gear in tarnished iron, mossy gothic stone and antique gold with muted glintstone/ember accents. Replace primitive gun and new-enemy models with detailed FBX designs in the same style; give Crystal Stalkers their own model instead of a scaled boss.
5. **Performance:** render-distance slider (about 60–350 m) with matching fog, distance culling of props, lights and particles, and Low/Medium/High/Ultra presets; profile hot loops.
6. **Progression cleanup:** replace the dead Sky Reaper node with a gun- or grenade-focused Assassin node; make the Fate Terminal the place where `G` works, or keep `G` global by design; save Stash and skills to disk.
7. **In-game UI pass:** iterate on the HUD with the user until it matches the approved main-menu quality.
8. **Extraction tension:** scale holdout waves with carried loot value so greedier runs are harder to escape.
