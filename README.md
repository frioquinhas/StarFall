# STARFALL — Master Project Context & Development Instructions

## 1. Project Overview

**STARFALL** is an original, browser-inspired-in-spirit but native PC, 3D open-world space pirate RPG, built in Unreal Engine 5.8.

The game takes inspiration from the adventurous atmosphere, visual identity and sense of exploration of *Treasure Planet*, but must feature entirely original characters, environments, ships, creatures, stories and designs.

The ultimate ambition is to deliver a game with **GTA 6 / Star Citizen-level visual fidelity**, cinematic presentation, immersive gameplay and a vast, seamless universe.

### Core pillars
- An enormous, deterministic, procedurally generated universe.
- Seamless space-to-planet transitions.
- Fully explorable planets with real 3D terrain, vegetation, mountains, oceans and atmospheric effects.
- Space piracy, ship theft, boarding, ship-to-ship combat and exploration.
- Walkable ship decks, floating ports, space stations and settlements.
- Original factions, generated lore, quests, NPCs and dynamic events.
- Deep RPG progression, equipment, ships and customisation.
- Online multiplayer.
- High-quality physics, environmental simulation and immersive audio.

The game must feel like a living universe, not a collection of disconnected levels.

---

## 2. Current Technology & Project Configuration

**IMPORTANT: Follow the latest decisions. Do not revert to previously abandoned engines or architectures.**

| Component | Current decision |
|---|---|
| Engine | Unreal Engine 5.8 |
| Rendering | High-quality Unreal rendering |
| Programming | C++ exclusively |
| Blueprints | No gameplay or system implementation in Blueprints |
| Physics | Unreal-compatible physics |
| Multiplayer | Required |
| 3D generation | Meshy.ai API |
| Modelling pipeline | Meshy + Blender |
| AI graphics reviewer | Gemini API (free vision API) |
| Project directory | `Desktop\StarFall-Unreal` |
| Unreal installation | E: drive |

Unity and Godot were previous development environments. They are no longer the active game engine. Their projects and assets may be retained as references or asset sources.

### Development rules
- Implement game systems in C++.
- Use modular, maintainable and scalable architecture.
- Avoid temporary hacks that create technical debt.
- Prioritise performance, streaming and scalability.
- Keep multiplayer compatibility in mind from the beginning.
- Do not sacrifice visual quality unnecessarily.
- Never introduce a dependency without checking compatibility with UE 5.8.

---

## 3. Visual Direction — Highest Priority

The visual identity is one of the most important aspects of STARFALL.

The desired aesthetic is a distinctive combination of:

- Painterly environmental art.
- Realistic materials and physically based lighting.
- Cinematic golden-hour lighting.
- Rich, saturated colours.
- Volumetric clouds, god rays and atmospheric haze.
- Detailed vegetation and believable natural environments.
- Beautifully illuminated ships and floating architecture.
- Massive environmental scale.

The universe should feel magical, adventurous, atmospheric and believable.

**Do not produce generic sci-fi environments.**

### Official visual reference

The approved six-frame concept sheet from 7 December 2026 establishes the visual target:

1. Golden-hour space environments.
2. Floating-rock cities.
3. Spaceports at sunset.
4. Asteroid dogfights.
5. Giant sky-whales.
6. Golden illuminated hangars.

Every relevant environment and asset should move towards this visual identity.

### Planet rendering requirements

- Mountains must be actual 3D geometry.
- Clouds must be actual volumetric or 3D elements.
- Oceans and water must be real in-game systems.
- Vegetation must exist as actual geometry.
- Floating rocks and structures must be real objects.
- Never fake mountains, planets, clouds or other major environmental elements by painting them into sky textures.
- Planet surfaces should have dense, lush, stylised forests, soft haze, god rays and saturated greens.
- Planets must feel enormous and geographically diverse.

### Space lighting

- Ships should primarily be illuminated by their own lamps and the nearest star.
- Lighting must respect the environment.
- Avoid artificially illuminating ships from invisible light sources.
- Space, stars, planets and ships must have believable scale and lighting relationships.

### Quality requirements

- Always use maximum available texture-generation quality.
- Avoid blurry, compressed, repetitive or obviously AI-generated textures.
- Ensure consistent materials, geometry, scale and lighting.
- Do not accept placeholder graphics as finished assets.
- Prioritise high-quality free CC0 assets where appropriate.
- Improve and customise imported assets to fit the game's art direction.

---

## 4. 3D Assets, Meshy & AI Generation

**Meshy.ai Premium is the official 3D asset generation service.**

Use Meshy for:
- 3D models.
- Characters.
- Ships.
- Creatures.
- Buildings.
- Props.
- Rigging.
- Animation.
- Textures and generated visual assets.

Use the Meshy API whenever generating assets is appropriate.

API key location:

`Desktop\StarFall\ExternalAssets\meshy_key.txt`

Security:
- Read the key directly from its existing local file.
- Never ask the user to paste it into chat.
- Never expose it in logs, source control or generated documentation.

### Asset workflow

1. Identify the required asset.
2. Search for suitable free, high-quality assets first when appropriate.
3. If an original asset is required, generate it using Meshy.
4. Generate textures at the highest available quality.
5. Validate topology, scale, materials and UVs.
6. Rig and animate where necessary.
7. Import into Unreal Engine.
8. Test the asset under actual in-game lighting.
9. Optimise without visibly compromising quality.

Blender remains available for asset preparation, editing, retopology and corrections.

---

## 5. Gameplay & World Design

### Universe

- Deterministic procedural generation.
- Vast distances and realistic celestial scale.
- Multiple star systems.
- Planets, moons, asteroid fields and nebulae.
- Floating settlements and spaceports.
- Procedurally generated locations, lore and encounters.
- Persistent exploration and progression.

### Ships

Ships are central to the experience.

Required mechanics include:
- Full ship flight.
- Sailing ships using solar sails.
- Ship-to-ship combat.
- Cannons and projectile physics.
- Boarding enemy vessels.
- Stealing ships.
- Walking freely across ship decks.
- Jumping between ships.
- Flying lifeboats.
- Ship interiors and cockpits.
- Ship damage and destruction.
- Collision with celestial bodies causing ship destruction.
- Star proximity causing heat damage and potentially death.

Ships must feel like physical objects with believable mass, inertia and movement.

### Player

- Third-person GTA-style character controller.
- Walking, running and jumping.
- Ship entry and exit.
- Interaction with NPCs.
- Conversations and quests.
- Equipment and progression.
- Skyboard traversal.
- Grappling mechanics.
- Exploration and combat.

### Starting location

The game begins at a **star port**, using the newly generated Meshy ship and character.

The initial gameplay experience should introduce the player to the world through an explorable port rather than spawning directly in empty space.

---

## 6. AI Graphics Review Workflow

Gemini is the official visual quality reviewer.

Whenever a relevant visual feature or environment is implemented:

1. Capture a real screenshot from the running game.
2. Obtain the matching official concept reference.
3. Submit both images to Gemini using the existing vision API.
4. Ask for a detailed comparison.
5. Identify differences in composition, lighting, colour, geometry, materials, atmosphere and scale.
6. Implement the recommended corrections.
7. Capture another screenshot.
8. Repeat until the result approaches the reference quality.

Do not evaluate graphics using renders that do not represent the actual in-game result.

The objective is to achieve the reference's visual quality in real-time gameplay.

---

## 7. Development Methodology

**Current instruction: ONE STEP AT A TIME.**

This replaces all previous instructions requesting autonomous, uninterrupted development.

The user wants to control progression and approve each next step.

### Mandatory workflow

1. Identify the current task.
2. Inspect the existing project and relevant files.
3. Implement only the current requested step.
4. Compile and test the implementation.
5. Fix any problems introduced by the changes.
6. Report what was completed.
7. Clearly explain what the user needs to do, if anything.
8. Stop and wait for the user's explicit approval before starting the next step.

### Important restrictions

- Do not independently decide to move to the next gameplay feature.
- Do not start unrelated development tasks.
- Do not skip user-dependent setup steps.
- Do not ask what feature should be developed next when the current step is already defined.
- Do not claim something works without testing it.
- Do not replace working systems unnecessarily.
- Preserve existing work and project architecture.

The user prefers small, verified increments rather than large batches of unfinished changes.

---

## 8. Current Development Status — 9 December 2026

### Active task: Skyboard sailing

The current task is implementing the player's ability to sail using the Meshy-generated Vela3 skyboard.

The user is currently performing the required socket setup manually.

### User-dependent setup

On `Vela3`:
- `Mao_Esq`
- `Mao_Dir`

On `SM_Prancha_Casco`:
- `Pe_Esq`
- `Pe_Dir`

These sockets represent the player's hand and foot attachment positions.

### Current state

**Waiting for the user to finish socket placement and confirm completion.**

Do not proceed with the skyboard implementation until the user explicitly says to continue.

After approval:
1. Inspect the socket names and positions.
2. Implement the C++ skyboard attachment system.
3. Attach the character's hands and feet to the correct sockets.
4. Implement the sailing animation and movement integration.
5. Test alignment, positioning and animation in-game.
6. Fix any issues before reporting completion.

Do not start other gameplay systems during this task.

---

## 9. Historical Decisions & Superseded Instructions

These records provide context but must never override the current configuration.

| Date | Decision |
|---|---|
| 6 Dec | Initial Three.js / Colyseus browser-game concept. |
| 6 Dec | Switched to Unity HDRP. |
| 7 Dec | Established cinematic visual direction and six-frame reference. |
| 7 Dec | Started multiple parallel development threads. |
| 8 Dec | Meshy.ai Premium selected for generated assets. |
| 8 Dec | Gemini selected as official graphics reviewer. |
| 8 Dec | Switched from Unity to Godot / Summer Engine. |
| 8 Dec | Immediately replaced Godot with Unreal Engine 5.8. |
| 8 Dec | Established C++ exclusively, no Blueprints. |
| 8 Dec | Decided to begin the game at a star port. |
| 9 Dec | Switched to incremental development: one task at a time, explicit approval before proceeding. |

Previous requests for continuous overnight work, automatic thread resumption and simultaneous parallel development are superseded.

---

## 10. Final Quality Standard

STARFALL must not become a basic prototype with generic assets and placeholder environments.

The long-term objective is a complete, polished, technically robust space pirate RPG with:

- Exceptional real-time graphics.
- Original and recognisable artistic identity.
- Immersive exploration.
- Convincing physics and ship mechanics.
- Vast procedural environments.
- Deep gameplay systems.
- Multiplayer functionality.
- High-quality animation, sound and environmental effects.

**Never confuse an implemented feature with a finished feature.**

A feature is only complete when it has been implemented, tested, visually inspected and meets the project's quality standards.

The user determines when to move forward.

**Current priority: Finish the skyboard sailing implementation after the user completes the four sockets and authorises the next step.**