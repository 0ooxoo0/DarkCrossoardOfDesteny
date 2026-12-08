# Movement: Collider-Based Kinematics Design

## Intent / why
Current movement is custom kinematic (`BaseMove`: direct `transform.position` move) blocked by a hand-maintained `StaticObstacleMap` (circles/boxes) and grounded by mixed HeightField/collider logic. The user reports three reliability problems: invisible/crooked collisions, units getting stuck when sliding around obstacles, and fragile height/step/slope behavior. They also want destructibility to be natural, not manually simulated. They do **not** need physical pushes/impulses/ragdolls.

## Goals
- Reliable kinematic movement for player and enemies (same movement core).
- Collision source of truth = real Unity colliders (primitive shapes), not manually duplicated obstacle shapes.
- Natural destructibility: destroyed object/collider stops blocking movement automatically.
- Fix sticking on corners/edges by using contact-normal sliding.
- Make ground/step/slope behavior consistent and predictable.

## Non-goals
- No Rigidbody-based character movement.
- No physics pushes, knockback impulses, ragdoll, or dynamic body simulation for locomotion.
- No NavMesh rework in this change (enemies already run on `BaseMove`; `NavMeshAgent` remains legacy/disabled).
- No visual/art pass.

## Anti-goals (would be a failure even if it "works")
- Switching to Rigidbody/physics locomotion and inheriting jitter/tunneling/tuning problems.
- Keeping a second manual collision shape system that can drift from visuals/colliders.
- Making enemies ignore obstacles because colliders are toggled only near the player.
- Using MeshColliders for routine obstacles.

## Constraints (user decisions)
- Use simple primitive colliders only: `BoxCollider` / `SphereCollider` / `CapsuleCollider` (no `MeshCollider` for this system).
- Colliders stay enabled (always on). Do **not** add player-proximity toggle; static primitive colliders are cheap, and toggling would risk enemy desync. Revisit only if profiling shows a real FPS problem.
- Keep movement kinematic (no Rigidbody locomotion).

## Current code (audit)
- `Assets/Scripts/Movement/BaseMove.cs` — sweep move in XZ, axis-only slide fallback (X or Z), blocking via `StaticObstacleMap.Overlaps(...)`, ground via `HeightField` + collider raycast + manual step/slope rules. Also already has self-collider filtering and collider-ground sampling.
- `Assets/Scripts/World/Movement/StaticObstacleMap.cs` — spatial hash of circle/box obstacles with owner IDs; supports height ranges and owner release. Shape source is manual.
- `Assets/Scripts/World/Movement/StaticObstacleLifetime.cs` — releases owner on destroy (destructibility hook exists).
- `Assets/Scripts/World/Vegetation/VegetationSpawner.cs` — registers vegetation as circles.
- `Assets/Scripts/World/POI/AddObjectPoiMarker.cs` — registers POI renderer bounds as boxes.
- `Assets/Scripts/DestructibleObject.cs` — legacy destroy-on-trigger object; not integrated with obstacle registration.
- `Assets/Scripts/Player/PlayerController.cs` and `Assets/Scripts/CombatSystem/EnemyCombatAI.cs` — both use `BaseMove` (enemy disables `NavMeshAgent`).

Bug mapping:
- Invisible/crooked collisions <- manual shape mismatch / missing registration.
- Sticking at corners <- axis-only slide.
- Height/step/slope fragility <- split/manual ground rules.

## Approaches considered
### A. Kinematic + real collider queries (CHOSEN)
Keep `BaseMove` as the movement owner, but replace manual obstacle-shape blocking with Unity physics queries against real primitive colliders (e.g. `Physics.OverlapCapsule`/`ComputePenetration` or `CapsuleCast` sweep). Grounding remains a single collider/terrain ground pass with explicit step/slope rules.
- Pros: fixes root cause (shape = collider), automatic destructibility, keeps deterministic kinematic control, low risk, no Rigidbody side effects.
- Cons: requires refactor of `BaseMove`; requires collider/layer discipline on obstacles.

### B. Unity `CharacterController`
Use built-in CC movement/sliding.
- Pros: less custom math.
- Cons: own quirks, less control, requires rewriting player jump/vertical and enemy movement integration; still needs colliders.

### C. Full Rigidbody locomotion
Move by Rigidbody velocity/MovePosition.
- Pros: real physics.
- Cons: rejected. Brings jitter/tunneling/tuning/perf costs and is wrong for a game that does not need physical reactions.

## Chosen design (how)
### 1. Collision source of truth
- Blocking uses primitive colliders on layers (e.g. `Default`/environment layers; exclude `Player`, `Enemy`, `CameraOccluder`, triggers). Use non-alloc queries.
- `StaticObstacleMap` is removed from movement blocking (or left unused) to avoid shape drift. Destructibility no longer depends on map release; it depends on collider/object lifetime.
- Vegetation/POI spawning must ensure a primitive collider exists (Box/Sphere/Capsule) matching the obstacle footprint. Prefer collider already on prefab; if missing, add a primitive collider sized from bounds (not MeshCollider).

### 2. Movement solver (`BaseMove`)
- Represent mover as capsule (radius/height) from existing fields/collider fit.
- Horizontal move: sweep/step move toward desired delta. On hit, compute slide along contact plane/normal (project remaining motion), with small depenetration for overlaps. Do not use axis-only X/Z fallback except as last-resort safety.
- Keep `MovementEnabled`, `Velocity`, `Teleport`, vertical offset/jump support API stable for `PlayerController`/`EnemyCombatAI`.
- Ignore self colliders and trigger colliders.

### 3. Ground / steps / slopes
- One ground probe path: sweep/raycast down (non-alloc), pick valid support by slope angle and step height.
- Step-up: allow climb when blocked horizontally but a higher support within `stepUpHeight` is walkable and slope <= `maxSlopeDegrees`.
- Slope: block/slide when ground normal exceeds `maxSlopeDegrees`; use the same rule for movement and grounding.
- Keep `snapToGround` behavior and `ApplyVerticalNow()` semantics.

### 4. Destructibility
- Any destructible obstacle that should block movement must have a primitive collider on the blocking layer. When destroyed, its collider goes with it (automatic).
- `StaticObstacleLifetime` becomes unnecessary for movement blocking (may be removed after migration) — confirm no other systems depend on it before deletion.
- `DestructibleObject` (legacy) does not need special movement integration once collider-based blocking is used; but new/active destructibles should follow the collider rule.

### 5. Performance
- Primitive colliders only, always enabled (per user decision).
- Use `Physics.OverlapCapsuleNonAlloc` / `RaycastNonAlloc` / `CapsuleCastNonAlloc`; preallocate buffers.
- LayerMask restricts queries to obstacle layers.
- No per-frame allocations in movement hot path.
- Player-proximity collider toggling is explicitly out of scope unless profiling proves necessary.

### 6. Scope of code changes (expected)
- Core: `Assets/Scripts/Movement/BaseMove.cs` (main refactor).
- Possibly small API-compatible adjustments: `PlayerController.cs`, `EnemyCombatAI.cs` only if needed.
- World registration: `VegetationSpawner.cs`, `AddObjectPoiMarker.cs` (ensure primitive colliders; stop depending on obstacle-map shape for blocking).
- Obstacle map: `StaticObstacleMap.cs`, `StaticObstacleLifetime.cs` (deprecate/remove from movement path after verification).
- Destructibles: ensure active prefabs/objects use primitive blocking colliders.

## Risks / edge cases
- Missing colliders on some spawned prefabs => pass-through (must audit prefabs/spawners).
- Query layer mask mistakes can make units collide with hitboxes/triggers/self.
- Step/slope tuning can affect feel; keep serialized fields and defaults close to current.
- Large/compound objects should use a few primitive colliders, not one oversized box if shape matters.
- Enemy movement uses same core; verify chase/return/stop distance still behave.

## Verification
- Play mode/manual: walk into walls, slide along walls, move into corners (no stick), step on small ledges, walk up/down slopes within limit, blocked above limit.
- Destructible obstacle: destroy object -> path becomes passable immediately.
- Spawned vegetation/POI obstacles: block correctly with no invisible oversized box (spot check).
- Player jump still lands and vertical offset behaves.
- Enemy chases player around obstacles without getting permanently stuck.
- Performance sanity: no GC alloc spikes from movement queries (profiler / deep profile sample).

## Builder notes (my calls)
- Prefer collider-query blocking over keeping `StaticObstacleMap` as authority; map can be deleted later if unused.
- Prefer `CapsuleCast`/`ComputePenetration` based slide over axis fallback; this directly addresses the reported sticking bug.
- Keep public movement API stable to minimize ripple into combat/animation code.
