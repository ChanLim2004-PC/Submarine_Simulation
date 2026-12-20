# Deep Sea Exploration Simulation

A 3D deep-sea exploration simulation built in **Unity (URP)** for a university Computer Graphics team project. Players pilot a physics-driven submarine across a 2,000 m seabed—descending from the sunlit euphotic zone down to the aphotic zone at 1,200 m—to observe underwater optics, marine ecosystems, and deep-sea structures.

<img width="840" height="427" alt="image" src="https://github.com/user-attachments/assets/bd325d0a-cadc-48d8-9232-89b88f17cc7a" />


---

## Core Systems

### 1. Underwater Optics, Water Surface & Audio
- **Beer–Lambert RGB Attenuation:** Applies per-channel exponential light absorption ($\sigma = (0.45, 0.09, 0.04)\text{ /m}$) in a single full-screen pass so red wavelengths vanish first with distance.
- **Depth-Zone Transitions:** Smoothly interpolates water color, ambient light, and sunlight across three ocean zones—Euphotic (0–200 m), Dysphotic (200–1,000 m), and Aphotic (1,000 m+)—using a 5× scaled depth model.
- **Unified Wave, Caustics & Searchlight:** Shares a single Gerstner wave library across the 256×256 underside water surface (Snell's window & Fresnel), Jacobian caustics, and raymarched god rays. Pairs a customized URP volumetric searchlight with raycast-occluded illumination queries, depth-scaled marine snow (up to 25,000 particles), bubble emitters, and depth-reactive low-pass audio.

### 2. Procedural Seabed Terrain & Environment
- **2,000 m Multi-Biome Seabed:** Generates continuous terrain featuring seamounts, deep trenches (reaching ~1,200 m), and abyssal plains with slope/height texture blending and depth-based tinting.
- **Procedural Scattering:** Uses variable-radius **Poisson Disk Sampling** driven by terrain slope and height to distribute rock clusters (talus fields) and depth-zoned corals (abundant in shallow water, sparse cold-water variants in twilight zones, absent in aphotic depths).
- **Structures, Debris & Optimization:** Places shipwrecks, hydrothermal vents, brine pools, sand crusts, and 72 procedurally assembled debris pieces across depth tiers, supported by a `WaterInfoProvider` (pressure, temperature, salinity) and periodic distance-based prop culling (`SeabedDistanceCuller`).

### 3. Multithreaded Marine Life & Flocking AI
- **Parallelized Boids Simulation:** Implements 4-rule flocking (**Cohesion**, **Avoidance**, **Alignment**, and **Habitat Bounds**) decoupled from main-thread `Transform` access via `NativeArray` buffers and parallelized with Unity's **C# Job System** (`IJobParallelFor`) and **`[BurstCompile]`**.
- **Multi-Species Ecosystem & Depth Sync:** Supports 8 marine species ranging from tight schooling fish to solitary roaming sharks and deep-sea fish, with per-prefab axis calibration (`rotationOffset`), depth-zone fade margins (`InverseLerp`), and view-frustum protected off-screen recycling to prevent pop-in/pop-out.
- **3D Obstacle Avoidance:** Combines a 3-ray fan sensor (front + ±28°), zero-allocation close-range checks (`OverlapSphereNonAlloc`), surface-tangent steering (`ProjectOnPlane`), and avoidance inertia memory so marine life smoothly navigates around seabed terrain and the submarine hull.

### 4. Submarine Physics, HUD & Exploration Loop
- **Hydrodynamic & Buoyancy Physics:** Models linear + quadratic drag with depth-dependent water density alongside ballast-tank buoyancy (`Space` / `Ctrl` / `Z` neutral buoyancy) and cruise control.
- **Dual-View HUD & Contour Minimap:** Provides 3rd-person telemetry (depth, speed, battery, buoyancy, compass) and an interactive ±1,000 m contour map with zoom, pan, depth tooltips, and custom pings.
- **Scanning, Codex & Expedition Reports:** Integrates a 1st-person target scanner with lighting exposure checks (requiring the searchlight in dark zones), automatic HUD-free photo capture into a species codex, 27 trackable missions, and persistent expedition reports.

---

## Controls

| Action | Key |
| :--- | :--- |
| Move Forward / Backward / Turn | `W` `S` / `A` `D` |
| Brake / Cruise Toggle | `P` / `` ` `` |
| Ascend / Descend / Neutral Buoyancy | `Space` / `Ctrl` / `Z` |
| Toggle 1st / 3rd Person View | `V` |
| Camera Orbit / Mode / Zoom (3rd Person) | `Right Drag` / `O` / `Scroll` |
| Toggle Searchlight | `L` |
| Scan Target (1st Person, Hold 2s) | `F` |
| Full Map / Missions / Codex / Help | `M` / `J` / `K` / `I` |

---

## Team & Contributions

| Member | GitHub | Role & Module |
| :--- | :--- | :--- |
| **Chan Lim** | [@ChanLim2004-PC](https://github.com/ChanLim2004-PC) | **Marine Life & AI** — Multithreaded Boids (`C# Job System` / Burst), multi-species spawning, obstacle avoidance, depth-zone behavior |
| **Sunwoo Cha** | [@ch4s30nw00](https://github.com/ch4s30nw00) | **Underwater Lighting & Water** — Beer–Lambert fog, depth zones, Gerstner water & caustics, volumetric searchlight, particles & audio |
| **Yena Joo** | [@vaguegeek](https://github.com/vaguegeek) | **Seabed Terrain & Environment** — 2,000 m procedural terrain, Poisson Disk Sampling scattering, structures/debris, distance culling |
| **Geonwoo Jung** | [@qjtkdm](https://github.com/qjtkdm) | **Controls & UI** — Submarine drag/buoyancy physics, HUD, contour minimap, target scanner, codex, missions & expedition reports |

---

## Tech Stack

- **Engine & Languages:** Unity (URP), C#, HLSL / ShaderLab
- **Performance & Systems:** Unity C# Job System (`IJobParallelFor`), Burst Compiler, `NativeArray`, Full-Screen Render Pass, Procedural Mesh / Editor Scripting
- **Collaboration:** Git / GitHub Pull Request Workflow

---

## Credits & Third-Party Assets

All core simulation logic, shaders, scattering scripts, and UI systems were implemented by the team. The following external assets and open-source resources were used for models, textures, audio, and volumetric base shaders:

- **Volumetric Fog Base:** [URP Volumetric Fog](https://github.com/CristianQiu/Unity-URP-Volumetric-Light) by Cristian Qiu (MIT, modified for underwater attenuation)
- **3D Models & Textures:** Fish – PolyPack 1.0, Low Poly Fish 1.0, Stylized Rocks Pack FREE, KHS Korean Maritime Heritage (Unity Asset Store), Submarine Model by T-FLEX CAD ST (CC BY 4.0), Coast Sand 05 (Poly Haven, CC0)
- **Sprites & Audio:** Cassala Bubble Sprites (CC0), OpenGameArt Underwater Ambience (CC0), Internet Archive Submarine Effects (CC0)
