# QA Test Plan — Dark Crossoard of Destiny

**Project**: Dark Crossoard of Destiny (Unity, cultivation/combat system)
**Goal**: Verify all delivery types, cross‑cutting scenarios, and regression risks for the cultivation ability system.

---

## 1. Scope of Test Areas

| Area | Description | Key Files |
|------|-------------|-----------|
| **Delivery Types** | Impact, Projectile, Beam, Aura, Self — each technique can use any delivery type. | `Assets/Scripts/Cultivation/Runtime/TechniqueData.cs`, `Assets/Scripts/Combat/AbilitySystem.cs`, `Assets/Scripts/Combat/AbilityData.cs` |
| **Ability System** | Core activation logic: Qi spend, cooldown, hitbox/VFX/spawn, layer/damage filtering. | `Assets/Scripts/Combat/AbilitySystem.cs` |
| **Cultivation Tree** | Technique tree setup: Dao/Realm requirements, prerequisites, ranks, unlock costs. | `Assets/Scripts/Cultivation/Runtime/TechniqueData.cs`, `Assets/Editor/CultivationWorldSetup.cs` |
| **Weapon Integration** | Magic abilities tied to weapon types; hotkey/slot conflicts. | `Assets/Editor/WeaponAssetSetup.cs` |
| **VFX / Prefab Fallback** | Missing VFX prefabs gracefully degrade to hitbox‑only mode. | `Assets/Scripts/Combat/AbilitySystem.cs` (line ~545) |
| **Time Scaling** | Behavior when `Time.timeScale = 0` (pause). | `AbilitySystem.cs` uses `Time.time` indirectly via `Cooldown` counters. |

---

## 2. Test Scenarios per Delivery Type

Each table below lists: **Preconditions**, **Steps**, **Expected Results**, and **Severity** if the test fails.

### 2.1 Impact (Instant hitbox at aim point)

| Preconditions | Steps | Expected Result | Severity |
|---------------|-------|----------------|----------|
| • Player has a technique with `DeliveryType.Impact` <br> • Qi >= cost <br> • No active cooldown <br> • Target in range | 1. Aim at enemy within range <br> 2. Press hotkey <br> 3. Observe hitbox and damage numbers | • MagicHitbox spawns at aim point <br> • Enemy takes `power` damage <br> • Qi is spent <br> • Cooldown starts <br> • VFX: `impactPrefab` (if assigned) or fallback hitbox visualizes <br> • No projectile or aura appears | S1 (Critical) — core damage loop broken |

### 2.2 Projectile (Visible travel + explosion)

| Preconditions | Steps | Expected Result | Severity |
|---------------|-------|----------------|----------|
| • Technique with `DeliveryType.Projectile` <br> • Qi >= cost <br> • No active cooldown <br> • Target within range / projectile travel path | 1. Press hotkey <br> 2. Observe projectile spawn at caster <br> 3. Observe flight toward aim point <br> 4. Observe explosion on impact or lifetime expiry <br> 5. Check damage numbers | • Projectile flies at `speed` m/s <br> • On impact (or `lifetime` expiry) a zone spawns at impact point <br> • Damage applied using `magicRadius` <br> • Qi spent, cooldown starts <br> • `homing` option: projectile turns toward closest damage‑layer target <br> • Muzzle flash plays at cast start <br> • Impact flash (`impactPrefab`) plays on landing | S1 (Critical) — projectile is a primary visual gameplay loop |

### 2.3 Beam (Continuous line from caster to aim point)

| Preconditions | Steps | Expected Result | Severity |
|---------------|-------|----------------|----------|
| • Technique with `DeliveryType.Beam` <br> • Qi >= cost <br> • No active cooldown | 1. Press and hold hotkey (or toggle) <br> 2. Observe beam from caster toward aim point <br> 3. Release to stop | • Beam renders from caster position to aim point <br> • Damage ticks at regular intervals within `magicRadius` <br> • Total damage scaled by `lifetime` (beam duration) <br> • Qi spent once per cast (or per tick, depending on design) <br> • Cooldown starts after beam ends <br> • Beam stops immediately when input releases | S2 (High) — beam timing and damage per tick need precision |

### 2.4 Aura (Follows player, damages nearby over time)

| Preconditions | Steps | Expected Result | Severity |
|---------------|-------|----------------|----------|
| • Technique with `DeliveryType.Aura` <br> • Qi >= cost <br> • No active cooldown | 1. Press hotkey <br> 2. Observe aura prefab spawn and attach to player <br> 3. Move player near enemies <br> 4. Observe damage ticks | • Aura follows player position (world‑space or attached) <br> • Enemies within `magicRadius` take damage per tick <br> • Damage uses `power` multiplied by damage multiplier <br> • Aura destroys itself after `lifetime` seconds <br> • Qi spent, cooldown starts <br> • Can recast while aura active — old aura destroyed, new one spawned | S2 (High) — aura lifetime and stack‑prevention logic |

### 2.5 Self (Buff / debuff on player, no direct damage)

| Preconditions | Steps | Expected Result | Severity |
|---------------|-------|----------------|----------|
| • Technique with `DeliveryType.Self` <br> • Qi >= cost <br> • No active cooldown | 1. Press hotkey <br> 2. Observe VFX/spawn at player <br> 3. Check buff effects (shield, stats, etc.) | • `vfxPrefab` instantiates at player position <br> • VFX is destroyed after `lifetime` seconds <br> • No damage hitbox spawned (self‑delivery) <br> • Desired gameplay effect applied (e.g., shield HP, speed buff) <br> • Qi spent, cooldown starts <br> • Cannot be self‑harmful unless designed | S3 (Medium) — UI/buff description must match actual effect |

---

## 3. Cross‑Cutting Scenarios Table

| Scenario | Description | Affected Delivery Types | Test Focus | Severity |
|----------|-------------|------------------------|------------|----------|
| **Qi Insufficient** | Player does not have enough Qi to cast. | All | • Cast should fail <br> • No Qi spent <br> • Cooldown NOT started <br> • Error feedback (audio/visual) | S2 (High) |
| **Cooldown Active** | Ability is on cooldown from previous cast. | All | • Cast should be blocked <br> • UI cooldown overlay visible <br> • No Qi spend <br> • No hitbox/VFX spawned | S2 (High) |
| **Wrong Dao/Realm** | Technique requires a specific Dao type or Realm level; player doesn't meet requirement. | All (Active/Passive) | • Cast blocked <br> • Tooltip/notification shows requirement <br> • No Qi spend | S3 (Medium) |
| **Weapon Mismatch** | Ability requires a specific `WeaponType`; player wields different weapon. | All (weapon‑bound abilities) | • Cast blocked or falls back to default <br> • UI indicates required weapon | S3 (Medium) |
| **Meditation Interrupt** | Player is interrupted (hit, stagger) during meditation/cast channel. | Beam, Aura (channelled) | • Cast interrupted <br> • Qi refunded (or not, depending on design) <br> • Cooldown may or may not start <br> • Animation cancels to idle | S2 (High) |
| **VFX Missing / Fallback** | `vfxPrefab` null in asset; also `impactPrefab` / `muzzlePrefab` null. | All | • Mechanism degrades gracefully: hitbox only, no crash <br> • Debug log emitted but no Assert/CRASH <br> • Fallback visual (e.g., simple sphere) if applicable | S2 (High) |
| **Cast Animation vs Hitbox Timing** | Animation length differs from hitbox activation (early/late hit). | Projectile, Beam | • Hitbox should align with visual impact (or intentionally early/late if designed) <br> • No damage before animation commit <br> • No "phantom hit" before animation start | S3 (Medium) |
| **Input Blocking (UI Open)** | Inventory, pause menu, or skill tree open during attempt to cast. | All | • Cast should be blocked <br> • No Qi spend <br> • Cooldown should NOT start (fairness) <br> • Tooltip informs player "UI open" | S2 (High) |
| **Time.timeScale = 0** | Game paused; ability activation attempted. | All | • Cooldown counters that use `Time.deltaTime` should stall <br> • When unpaused, cooldown resumes correctly <br> • No stale state on resume | S3 (Medium) |
| **Self‑Hit Prevention** | Aura or Beam should not damage the caster unless explicitly intended. | Aura, Beam | • Caster is excluded from damage layer filters <br> • If caster should be damaged, designer flag must be present <br> • No accidental self‑damage on cast | S3 (Medium) |

---

## 4. Regression Risk Areas

| Risk Area | Why It Matters | Related Tests |
|-----------|----------------|---------------|
| **Slot / Hotkey Conflicts** | Two techniques may share the same hotkey or UI slot, causing unintended casts. | Verify each hotkey maps to exactly one technique; test rapid switching. |
| **Qi Spend / Refund** | Incorrect Qi spend/refund on fail/interrupt breaks economy. | Test Qi insufficient, meditation interrupt, cooldown cancel. |
| **Lifetime Cleanup** | Orphaned GameObjects (projectiles, auras) left after lifetime expiry or scene change. | Load new scene mid‑cast; verify old instances destroyed. |
| **Layer / Team Filters** | Damage layers and team masks must correctly exclude allies, NPCs, player. | Verify damage only applies to intended layers. |
| **SendMessage / Event Reliability** | Some systems use SendMessage for hit reporting; fragile across prefab instances. | Test hit events on disabled/active objects; verify no null refs. |
| **Editor / Play Mode State** | Technique assets modified in editor; ensure play‑mode state syncs. | Reimport techniques; verify data persistence. |
| **VFX / Prefab Reference Loss** | Artists may remove or rename prefabs; serialized references break. | Open project after asset rename; verify fallback behavior. |

---

## 5. Manual QA Checklist — "Властный культиватор" (Powerful Cultivator)

> *This checklist represents the fantasy fantasy "Powerful Cultivator" playstyle: high‑impact techniques, resource management (Qi), and visual grandeur.*

| # | Checklist Item | Pass Criteria | Notes |
|---|----------------|---------------|-------|
| 1 | **Technique selection** — Cultivator has a full tree of techniques with all 5 delivery types. | All DeliveryType enum values are represented in the cultivator's unlocked nodes. | Cross‑check with Dao/Realm requirements. |
| 2 | **Qi management** — Each cast costs Qi; total Qi displays correctly. | Qi decreases by `qiCost` on successful cast; UI updates; cooldown starts. | Verify refund on interrupt/fail. |
| 3 | **Impact damage feel** — Instant hit with satisfying VFX and numbers. | Hitbox spawns at aim point; impactPrefab plays; damage numbers appear; audio feedback. | Test with and without impactPrefab assigned. |
| 4 | **Projectile flight** — Visible projectile travels at correct speed, homing works. | Projectile spawns at muzzle; flies toward aim point at `speed`; homing rotates toward targets; explodes on impact or lifetime expiry. | Test homing on/off; test travel distance vs range. |
| 5 | **Beam duration** — Beam persists while button held; damage ticks consistent. | Beam renders from caster to aim point; damage ticks every X seconds; stops immediately on release; Qi spent appropriately. | Test hold time vs lifetime. |
| 6 | **Aura uptime** — Aura follows player, damages nearby, self‑expiry. | Aura attaches to player; radius visual; damage ticks to enemies within radius; auto‑destroy after `lifetime`; recast replaces old aura. | Test stacking limit (if any). |
| 7 | **Self‑buff** — Buff on player (shield, speed, etc.) with correct duration. | VFX appears at player; buff icon in UI; effect active; VFX disappears after `lifetime`. | Test buff removal; test recast while buff active. |
| 8 | **Cooldown visibility** — Cooldown bar fills; button disabled until ready. | Cooldown starts after cast; UI reflects progress; button becomes interactable when 100%. | Test rapid double‑cast (should be blocked). |
| 9 | **Dao/Realm gate** — Only techniques matching player's Dao and Realm level are available. | Locked techniques are grayed out/unavailable; tooltip shows requirement; unlocked techniques work immediately when requirements met. | Test progression through Dao levels. |
| 10 | **Weapon compatibility** — Some techniques require specific weapon types. | Incompatible weapon tooltip; technique cannot be cast; switch weapon to enable. | Test with Any vs specific weapon types. |
| 11 | **Meditation interrupt** — If cultivator is hit during meditation, state resets correctly. | Qi refunded (or not, per design); cooldown does NOT start; cultivator returns to idle state; no lingering animation. | Design decision: refund vs lose Qi. |
| 12 | **Pause resilience** — Game paused (`timeScale=0`) during cast; resumes correctly. | No cooldown advancement while paused; after resume, cooldown continues from where it left off; no stale states. | Test with pause during projectile flight. |
| 13 | **VFX fallback** — Missing prefabs do not crash; graceful degradation. | null `vfxPrefab` → hitbox only, no error crash; null `impactPrefab` → no impact flash but damage works; null `muzzlePrefab` → no muzzle flash but projectile spawns. | Intentionally break references in editor to verify. |
| 14 | **Self‑hit exclusion** — Aura/Beam does not damage caster unless intended. | Caster is excluded from damage layer mask; if designer enables self‑damage, it applies only when flag set. | Verify layer masks. |
| 15 | **Hotkey conflict** — No two techniques share the same hotkey unless designer‑intended. | Each hotkey maps to exactly one technique; pressing correct technique triggers expected delivery type. | Check UI slot configuration. |

---

## 6. What Can Be Automated & What Is Currently Missing

| Category | Automatable | Currently Missing / Manual |
|----------|-------------|----------------------------|
| **Delivery type activation** | ✅ Unit tests can spawn each delivery type, verify hitbox/VFX spawn, check Qi spend and cooldown start. Use Unity's Test Framework or NUnit with `[UnityTest]`. | — |
| **Cross‑cutting scenarios (Qi insufficient, cooldown, wrong Dao/Realm, weapon mismatch)** | ✅ Parameterized tests with different TechniqueData/AbilityData configs. Can iterate over all techniques in the tree. | — |
| **VFX missing / fallback** | ✅ Null‑reference checks; can assert no crash when `vfxPrefab` is null. | — |
| **Time.timeScale = 0** | ⚠️ Can test pause/unpause flow, but requires test that runs while Time.scale is manipulated. | — |
| **Self‑hit prevention** | ✅ Verify layer masks and damage filtering logic. | — |
| **Slot / hotkey conflicts** | ⚠️ Can test hotkey uniqueness in editor script, but runtime input conflict depends on Input System layout. | — |
| **Lifetime cleanup** | ✅ Spawn object, wait for `lifetime`, verify Destroy called; can use `yield new WaitForSeconds(lifetime)`. | — |
| **SendMessage / event reliability** | ⚠️ Fragile; can test that hit events fire correctly on target with expected components. | — |
| **Meditation interrupt** | ⚠️ Requires simulating hit during channel; may need test that sends collision/messagge during cast. | — |
| **Full regression suite (scene loads, prefab reference loss)** | ⚠️ Editor‑script based; can assert references remain after import/rename. | — |
| **UI open blocking** | ⚠️ Requires testing with Canvas/GameObject active states; may need automation of UI toggling. | — |
| **Complete "Powerful Cultivator" playthrough** | ❌ Too many combinations; best as manual checklist + selective automation. | Manual QA essential for fantasy feel validation. |

---

### Automation Priorities (recommended)

1. **Baseline delivery‑type tests** — spawn projectile/beam/aura/impact/self, verify core behavior (damage, Qi, cooldown).
2. **Qi economy tests** — insufficient Qi, refund on interrupt, cooldown start/stop.
3. **Lifecycle tests** — projectile/ aura lifetime cleanup, scene‑change persistence.
4. **Layer/team filter tests** — damage only reaches intended layers.
5. **VFX fallback tests** — null prefab does not crash; graceful degradation.

All other scenarios (meditation interrupt, UI blocking, timeScale, hotkey conflicts) are **high‑value manual checks** especially for the "Powerful Cultivator" fantasy flow.

---

*End of QA Test Plan.*