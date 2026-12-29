<div align="center">

# ASTRAL FRONTIER

### Drop in. Break the Knight. Get out with the haul.

![Astral Frontier hero key art — AI concept art](thumbnails/01-hero-banner-concept.jpg)

*AI concept art — an illustration of the game's vision, not an in-game screenshot.*

**Unity 6000.0.55f1** · **Universal Render Pipeline 17.0.4** · **Single-player PvE** · **Playable prototype**

[Features](#features) · [Gameplay Loop](#gameplay-loop) · [Enemies](#enemy-roster) · [Controls](#controls) · [Gallery](#gallery) · [Getting Started](#getting-started)

</div>

---

Resonance storms shattered a chain of moons into drifting islands. You are an **Astral Salvager**, a frontier hunter dropping onto those ruins with a stack of exotic guns and a hand full of cosmic magic. Cross energy bridges, clear out alien patrols, and tear the armor off the **Ascendant Knight**. Then reach the Golden Extraction Beacon and bank your loot. Die before you extract, or fall into the Astral Abyss, and everything you were carrying is gone.

Astral Frontier combines the space fantasy, gunplay, and Supers of **Destiny**, the monster-part hunting of **Monster Hunter: World**, and the tension of PvE extraction like **The Division**, with dungeon-crawler exploration, risk-and-reward gambling, and Hunter, Assassin, and Mage builds. Its world leans toward monumental, weathered ruins, and its menus and menu music take cues from **Persona**.

![A hunter casts a black hole into an enemy swarm — AI concept art](thumbnails/02-black-hole-concept.jpg)

*AI concept art — Nova Bomb.*

## Features

- 🔫 **Four exotic guns.** Switch between the Astral Pulse Rifle (3-round bursts), Void Hand Cannon (heavy semi-auto), Solar Auto Rifle (full-auto), and Arc Scatter Shotgun. Three precision hits charge **Astral Resonance**: your next shot deals double damage and releases a cosmic shockwave.
- 🎥 **First- and third-person combat.** Toggle cameras at any time with `V`. Aim down sights, sprint, and double-jump across the islands.
- ✨ **Hand-cast magic.** Every ability is cast from the hunter's hand, in both camera views:
  - **Nova Bomb Super (`F`)**: condense a homing black hole that implodes and erupts into a supernova.
  - **Solar Grenade (`Q`)**: hurl a molten orb that leaves a burning 4-second sunspot.
  - **Overclock Surge (`E`)**: release an Arc lightning shockwave and overcharge your weapon.
  - **Stealth Blink (`C`)**: blink through a Void rift, cloak yourself, and land a critical next hit.
- 🦴 **Boss hunts with breakable parts.** Target the Ascendant Knight's four breakable parts to shatter them, stagger the boss, and collect glowing crafting materials.
- 🎲 **Loot, builds, and the Fate Wheel.** Open loot chests, use buff shrines, equip weapon mods, and slot extracted parts into a six-node skill tree across **Hunter**, **Assassin**, and **Mage**. Wager a part on the **Fate Wheel**: 50% chance of an Ascended upgrade (1.55× skill power), 15% chance of a Corrupted Mythic upgrade (2.2× power, but you take more damage), and 35% chance the part is destroyed.
- 🌌 **A living procedural frontier.** Each seeded world generates floating islands across four biomes, linked by energy bridges and jump pads, with buff shrines, resupply stations, explosive barrels, destructible crystals, and gliding sky-mantas.
- 🧭 **Responsive HUD and character screen.** Corner-anchored HUD with objectives, waypoints, boss health, abilities, ammo, and a loot feed. The Destiny-style pause screen shows a live 3D preview of your hunter, loadout, and stats.
- 🎵 **Adaptive soundtrack.** Synthesized orchestral music crossfades between exploration, combat, and a dedicated boss theme. A Persona-style acid-jazz lounge track plays on the main menu.
- 🎨 **Stylized rendering.** Custom URP cel shader and procedural skybox, golden-hour lighting, atmospheric fog, and bloom. Render distance is adjustable from 60 m to 350 m, with Low, Medium, High, and Ultra graphics presets.

## Gameplay Loop

```mermaid
flowchart LR
    A["Drop in at the Outpost"] --> B["1 · Eliminate patrols"]
    B --> C["2 · Defeat the Ascendant Knight"]
    C --> D["3 · Extract at the Golden Beacon"]
    D --> E["Bank loot · Skill Tree · Fate Wheel"]
    E --> F["Free Roam or a new world"]
    B -.->|Death or abyss fall| L["Carried loot lost"]
    C -.->|Death or abyss fall| L
    D -.->|Death or abyss fall| L
    L -.-> A
```

1. **Eliminate patrols.** Land at the Frontier Outpost, grab supplies, and cross the islands. Defeat **six** patrol enemies (or all of them if the world spawned fewer), looting along the way.
2. **Hunt the Ascendant Knight.** Follow the cyan sky-beam to the Boss Sanctuary. Break the Knight's parts for materials, dodge its telegraphed cleaves and slams, and bring it down.
3. **Reach the Extraction Beacon.** While carrying loot, hold `X` near the Golden Extraction Beacon and stay inside its zone for **10 seconds**. Leaving the zone cancels the extraction.
4. **Build your hunter.** Extracted loot moves into your Stash, where it can power skill nodes or be risked on the Fate Wheel.
5. **Keep exploring.** After extraction, choose **Free Roam**: patrols gradually return, one every 12–18 seconds, 28–45 m away, up to six repopulated enemies at a time. The boss returns in Free Roam after a **120-second** cooldown. Press `F5` to generate a new world.

<table>
  <tr>
    <td width="50%"><img src="thumbnails/04-boss-part-break-concept.jpg" alt="Breaking a boss armor part — AI concept art"></td>
    <td width="50%"><img src="thumbnails/03-extraction-beacon-concept.jpg" alt="Fighting beside a golden extraction beacon — AI concept art"></td>
  </tr>
  <tr>
    <td align="center"><em>AI concept art — breaking boss armor</em></td>
    <td align="center"><em>AI concept art — extraction under the golden beacon</em></td>
  </tr>
</table>

## Enemy Roster

| Enemy | Role | What to watch for |
|---|---|---|
| **Fallen Arc Drone** (Arc Skirmisher Drone) | Hovering harasser | A small, fast airborne scout that circles you and fires three-round bursts of Arc bolts. |
| **Hive Reaver** (Crystal Stalker) | Melee pack hunter | Patrols the islands, then rushes in and attacks up close with a leaping strike. |
| **Vex Void Marksman** (Void Sniper) | Long-range sniper | Keeps its distance and paints you with a targeting laser before firing a Void bolt. Dodge to avoid it. |
| **Cabal Solar Juggernaut** (Solar Brute) | Heavy bruiser | A massive armored brute that resists knockback and unleashes a telegraphed molten ground slam. |
| **Ascendant Knight** (Boss) | Apex boss | A towering Hive knight with glowing green soulfire and a huge sword. Uses close-range cleaves and area slams, and has four breakable parts. |

All five enemies use 12-bone skeletons driven by procedural animations for alternating-leg walking, attacks, hit reactions, and death. The Ascendant Knight, Fallen, Hive, and Vex models were generated with **Voidless**; the Cabal Juggernaut was built in **Blender**.

## Controls

| Action | Key / Input |
|---|---|
| Move | `W` `A` `S` `D` |
| Look around | Mouse |
| Sprint | Hold `Left Shift` or `Left Ctrl` |
| Jump / Double jump | `Space` |
| Toggle first / third person | `V` |
| Fire | Left Click |
| Aim down sights | Hold Right Click |
| Reload | `R` |
| Select weapon | `1` Astral Pulse Rifle · `2` Void Hand Cannon · `3` Solar Auto Rifle · `4` Arc Scatter Shotgun |
| Cycle weapons | Mouse Scroll |
| Solar Grenade | `Q` |
| Pick up loot / Interact (chests, shrines, resupply); otherwise Overclock Surge | `E` |
| Stealth Blink | `C` |
| Nova Bomb Super | `F` |
| Start extraction (near the Golden Beacon, carrying loot) | Hold `X` |
| Inventory | `Tab` or `I` |
| Skill Tree | `K` |
| Fate Wheel | `G` |
| Controls menu | `H` or `F1` |
| Pause / Character screen / Close overlay | `Esc` |
| Switch tabs on the pause screen | `A` / `D` or `←` / `→` |
| Generate a new random world | `F5` |
| Deploy from the main menu | `Enter` or `Space` |

## Gallery

### Model renders (Blender)

These are actual renders of the game's 3D assets made in Blender. They are asset previews, not Unity gameplay screenshots.

**Ascendant Knight — AI-generated 3D model, cleaned up and rendered in Blender**

![Blender render of the Ascendant Knight](thumbnails/05-blender-ascendant-knight.jpg)

**Fallen, Hive, and Vex patrol enemies — AI-generated 3D models rendered in Blender**

![Blender render of the Fallen, Hive, and Vex enemies](thumbnails/06-blender-patrol-enemies.jpg)

**Skeletal walk animation — all five enemies mid-stride, rendered in Blender**

![Blender render of five enemies walking](thumbnails/07-blender-skeletal-walk.jpg)

<details>
<summary>More Blender renders: weapons, environment, and earlier enemy designs</summary>

![Blender render of weapons, jump pads, and earlier enemy designs](thumbnails/09-blender-weapons-and-props.jpg)

*Blender render — exotic guns and props, alongside earlier enemy designs.*

![Blender render of the overgrown environment with earlier patrol enemies and the Cabal Juggernaut](thumbnails/08-blender-environment-and-cabal.jpg)

*Blender render — environment assets and the Cabal Juggernaut (right), alongside earlier designs for the other patrol enemies. Some of those earlier enemy models were later replaced.*

</details>

## Tech Stack

| Component | Details |
|---|---|
| Engine | **Unity 6 — 6000.0.55f1**, C# |
| Rendering | **Universal Render Pipeline 17.0.4**, custom cel shader (`AstralCelShader.shader`) and skybox shader (`AstralSkybox.shader`) |
| Gameplay | Runtime procedural world generation, skeletal animation driven from code, legacy Unity Input Manager |
| UI | Custom-themed Unity IMGUI |
| 3D pipeline | **Blender** for environment, weapon, and character assets, enemy rigging, and FBX export |
| AI 3D models | **Voidless** for the Ascendant Knight, Fallen, Hive, and Vex enemies (2048×2048 albedo textures plus emission maps) |
| Audio | Custom synthesized music and sound effects, adaptive crossfading audio director |

## Getting Started

1. Install **Unity 6000.0.55f1** through **Unity Hub**.
2. Clone or download this repository:
   ```bash
   git clone https://github.com/DartSams/Astrial-frontier.git
   ```
3. In Unity Hub, choose **Add → Add project from disk**, select the repository folder, and open it with Unity 6000.0.55f1.
4. Make sure URP is installed and active as described below, then wait for Unity to import the assets and compile the scripts.
5. Open `Assets/AstralFrontier/Scenes/AstralFrontier_Level01.unity`. This snapshot does not include a prebuilt scene: the editor builds it automatically on first load. If it doesn't, choose **Astral Frontier → Build Full Level Scene** from the top menu bar and save the scene.
6. Press **Play**, then press `Enter` or click **Deploy to Frontier** on the main menu.

### Missing project settings or packages

The original `ProjectSettings/` and `Packages/` folders exist only on the development machine and will be added from there. This snapshot also does not include the original Unity `.meta` files or saved scenes.

- **Preferred:** copy `ProjectSettings/` and `Packages/` from the development machine into the repository root. Copying the original `Assets`, including their `.meta` files, together with the saved scene keeps all asset references intact.
- **If those folders are still missing:** Unity generates a default `Packages/manifest.json`, default `ProjectSettings/`, and new `.meta` files when it initializes the project. It does **not** recreate the original custom settings or automatically configure URP.
- **Easiest fallback without the originals:** in Unity Hub, create a new **Universal 3D** project with Unity 6000.0.55f1, close it, and copy this repository's `Assets/AstralFrontier/` folder into the new project's `Assets/` folder. Reopen it and run **Astral Frontier → Build Full Level Scene**.

To configure URP manually:

1. Open **Window → Package Manager** and install **Universal Render Pipeline 17.0.4** (`com.unity.render-pipelines.universal`).
2. Create a **URP Asset** (right-click in the Project window → **Create → Rendering → URP Asset (with Universal Renderer)**), or use the existing one.
3. Assign it under **Edit → Project Settings → Graphics → Default Render Pipeline**, and to the active quality levels under **Project Settings → Quality**.
4. The game uses the legacy Input Manager. If keyboard or mouse input doesn't work, set **Edit → Project Settings → Player → Active Input Handling** to **Input Manager (Old)** or **Both**, and restart Unity.

## Project Structure

```text
Astrial-frontier/
├── Assets/
│   └── AstralFrontier/
│       ├── Audio/                     # Combat, movement, and loot sound effects
│       ├── Editor/                    # One-click level builder, auto-setup, import fixes
│       ├── Models/                    # Hunter, boss, environment, and prop FBX models
│       ├── Resources/
│       │   ├── AstralFrontierAudio/   # Music and adaptive audio / UI sounds
│       │   ├── AstralFrontierModels/  # Enemy, weapon, and environment models loaded at runtime
│       │   └── AstralFrontierTextures/# Enemy albedo/emission maps and PBR textures
│       ├── Scenes/                    # Generated level scene (created by the editor)
│       ├── Scripts/                   # Gameplay, AI, animation, UI, audio, and world systems
│       ├── Shaders/                   # Custom cel shader and skybox
│       └── Textures/                  # Additional environment textures
├── thumbnails/                        # README concept art and Blender renders
├── GAME_DESIGN_DOC.md                 # Earlier design document (some details are outdated)
└── README.md
```

> The boss keeps the internal file name `CrystalBeastBoss.fbx` from an earlier version of the game. That file now contains the rigged Ascendant Knight.

## Roadmap

- [ ] Add the original `ProjectSettings/`, `Packages/`, `.meta` files, and saved scene from the development machine.
- [ ] Continue moving the world toward the darker, weathered art direction described in the design document.
- [ ] Try a ground-based movement option for the Fallen scout, which currently hovers.
- [ ] Replace the Assassin branch's legacy Sky Reaper node, which still refers to the removed Energy Glaive, and expand the skill tree.
- [ ] Save the Stash and skill tree progress between sessions.
- [ ] Add a drop-pod landing intro to the start of each expedition.
- [ ] Scale extraction difficulty with the value of the loot being carried.

## Credits and Inspirations

- **Astral Frontier** was created by [DartSams](https://github.com/DartSams).
- **3D modeling and rigging:** Blender. Four enemy models were generated with **Voidless** and finished in Blender.
- **Concept art:** the hero banner and the Nova Bomb, boss armor, and extraction illustrations are AI-generated concept art.
- **Music and sound:** custom procedurally synthesized audio created for this project.
- **Inspirations:** Destiny (Bungie), Monster Hunter: World (Capcom), Tom Clancy's The Division (Ubisoft), Elden Ring (FromSoftware), and Persona (Atlus). Astral Frontier is an independent fan-inspired project and is not affiliated with or endorsed by any of these companies.

No license file is included yet; all rights are reserved by the author unless a license is added.
