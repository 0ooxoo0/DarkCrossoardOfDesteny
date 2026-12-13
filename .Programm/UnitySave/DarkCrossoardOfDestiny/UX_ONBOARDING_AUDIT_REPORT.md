# Dark Crossoard of Destiny – UX/UI & Onboarding Audit

**Project:** Dark Crossoard of Destiny (Unity)  
**Path:** D:\.Programm\UnitySave\DarkCrossoardOfDestiny  
**Auditor:** UX/UI + Onboarding Auditor  
**Date:** 2026-12-08

---
## Short Summary

The game has two parallel ability systems — the **AbilitySystem** (weapon/magic hybrid, slots 1–5, hotkeys Digit1–5) and the **CultivationCastController** (demo casting, also slots 1–5, hotkeys Digit1–5). UI reflects both systems via `AbilityBarUI` (AbilitySystem-linked) and `QiBarUI`/`CultivationQuickBarUI` (Cultivation-linked). 

Key UX gaps:
- **Blocked‑reason communication** exists via toasts and tooltips but is easy to miss; no persistent visual state on slots.
- **Hotkey clarity** for newcomers: keys are shown as small text labels, no tooltips until hover, no customization hint.
- **Qi display** is functional (slider + label under HP bar) but lacks explicit feedback on spend events, regen, and depletion states.
- **Mode awareness** (AbilitySystem vs CultivationCastController) has no visual indicator; the two systems can conflict (CastController suppresses itself when AbilitySystem is detected).
- **Onboarding in first 30 seconds**: no tutorial, missing VFX for 47% of techniques, no explanation of Dao/Realm/Qi requirements.

---
## Findings List

### 1. Blocked‑reason communication is easy to miss
**Title:** Blocked-toast and tooltip may go unnoticed by newcomers  
**Severity:** major  
**Evidence:** `AbilityBarUI.HandleActivationBlocked` shows a toast (2.5 s, centered‑bottom, RGB 1, 0.82, 0.35). `AbilitySlotUI.SetAvailable` dims the icon/text when blocked. Tooltip appears only on hover.  
**Confidence:** high (code reviewed)  
**Risks:** Players may cast repeatedly without understanding *why* it fails, leading to frustration.  
**Recommendations:** 
- Add a persistent badge/overlay on the slot when blocked (e.g., red “!” or error text). 
- Extend toast duration to 4 s and add a subtle screen-shake or flash. 
- Make the tooltip persistent (or at least the blocked reason) without requiring hover after a block.  
**What to verify in Unity:** Play session, attempt an blocked cast (wrong Dao, no Qi, attacking), observe toast and slot visual change.  
**Open question for user:** Is the 2.5 s toast duration intentional? Should blocks also display in a permanent UI element (like a small error line under the hotbar)?

### 2. Hotkey opacity for newcomers
**Title:** No visual indication of Digit1–5 hotkeys on the ability bar  
**Severity:** major  
**Evidence:** `AbilitySlotUI.SetAbility` sets `keyLabel.text` (e.g., "1"–"5") but the label is tiny (18 pt, anchored top‑left on each slot). No tooltip explains *which* key controls which slot before hover. `GetKeyLabel` returns `(alphaIndex+1)` for Alpha keys or `(slotIndex+1)` for others.  
**Confidence:** high  
**Risks:** New players won’t know abilities are assignable to keys 1–5, or will press wrong keys.  
**Recommendations:** 
- Add larger, high‑contrast key labels (e.g., "1", "2", etc.) visible at a glance. 
- Add a brief onboarding overlay on first launch showing “Press 1–5 to use abilities”. 
- Optionally support customizable key bindings in Settings.  
**What to verify in Unity:** Examine slot UI in Scene view; check label size, font, contrast against background.  
**Open question for user:** Should hotkey labels be larger/bolder? Is there a settings menu for key remapping?

### 3. Qi feedback lacks spend/regen/depletion clarity
**Title:** Qi bar shows current/max but not spend events or regeneration state  
**Severity:** minor  
**Evidence:** `QiBarUI` displays `"current / max"` label and a slider with Lerp animation. `PlayerVitalsUI.Build` places `QiBarUI` under the HP bar. `AbilitySlotUI.SetQiCostState` colors the qi cost label green/red based on affordability. No UI feedback when Qi is actually spent (no pop, no animation change on Qi bar).  
**Confidence:** high  
**Risks:** Players don’t associate ability casting with Qi depletion; may not notice regen or emptiness.  
**Recommendations:** 
- Add a brief flash/color change on Qi bar when Qi is spent. 
- Show a "regen" animation when Qi is above 0 and not being spent. 
- Add a depleted‑state visual (e.g., bar turns gray, label "OUT of Qi").  
**What to verify in Unity:** Cast abilities that consume Qi, watch Qi bar and slot qiCostLabel; meditate/regen if applicable, watch for visual cues.  
**Open question for user:** Is there a Qi regen mechanic? Should the Qi bar change color or pulse when empty/depleted?

### 4. No visual indicator of active casting mode (AbilitySystem vs CultivationCastController)
**Title:** Player has no clue which system is handling ability activation  
**Severity:** major  
**Evidence:** `CultivationCastController.CheckExternalSystems` suppresses itself (shows message “Найден AbilitySystem — демо‑каст отключён”) when an `AbilitySystem` component exists on the same GameObject. `CultivationUIRoot.IsInputBlocked` blocks input when cultivation panels are open. But there is **no UI element** telling the player whether presses 1–5 go to the AbilitySystem or the CultivationCastController.  
**Confidence:** high  
**Risks:** Confusion when both systems are present; player presses key, nothing happens, doesn't know why.  
**Recommendations:** 
- Add a small persistent badge (e.g., "Ability" vs "Technique") near the hotbar indicating which system is active. 
- When CultivationCastController suppresses itself, show a transient message: "Ability system taking over – use hotkeys 1–5". 
- Or disable the QuickBar when AbilitySystem is active (already partially done via `UpdateQuickBarVisibility`).  
**What to verify in Unity:** Build with both components present; observe which system responds to 1–5 keys, check if any UI hint appears.  
**Open question for user:** Should the game prioritize one system over the other? Is the CultivationCastController meant to be a temporary demo that disappears once AbilitySystem is assigned?

### 5. First‑30‑seconds onboarding: no tutorial, missing VFX
**Title:** New players have no guided lesson on how magic works in the first 30 seconds  
**Severity:** blocker  
**Evidence:** 
- Project has **no tutorial system** visible in the scripts reviewed. 
- `CultivationCastController.SpawnVfx` logs warning: `"VFXPrefab missing for technique {technique.DisplayName}. Falling back to factory."` — **47 % of techniques missing VFX** (per audit context). 
- Ability requirements (Dao, Realm, Qi) are deep in validation logic (`AbilitySystem.ValidateCultivation`) with no introductory explanation. 
- No onboarding screens, popups, or tooltips that teach the core loop: *press key → check requirements → spend Qi → cooldown*.  
**Confidence:** high  
**Risks:** Players quit early because they can't understand the magic system; the 47% missing VFX reinforces the feeling that "magic doesn't work".  
**Recommendations:** 
- Create a 3‑step onboarding overlay (or persistent tutorial mode) that covers: 
  1. Hotkeys 1–5 
  2. Why an ability might be blocked (Dao, Realm, Qi, cooldown) 
  3. What Qi is and how it regenerates 
- Ensure all technique prefabs have VFX assigned, or the fallback factory is visually distinctive. 
- Add a "?" icon on the first unlocked slot that, when clicked/tutored, explains the basics.  
**What to verify in Unity:** Start a fresh game/session, observe first 30 seconds — is there any text/prompt guiding the player? Are VFX present for at least the first technique?  
**Open question for user:** Should onboarding be a separate scene/level, or integrated into the first few minutes of gameplay? Is there a planned tutorial system we should be aware of?

---
## Overall Recommendations

1. **Immediate UI fixes:** 
   - Add persistent blocked-state badges on ability slots. 
   - Enlarged, high‑contrast key labels (1‑5) on the hotbar. 
   - Qi bar depletion/regeneration visual feedback.

2. **Onboarding (priority blocker):** 
   - Implement a minimal 3‑screen onboarding covering hotkeys, blocked reasons, and Qi basics. 
   - Fix or assign VFX for techniques currently missing prefabs (≈ 47%). 

3. **Mode clarity:** 
   - Add a small indicator (text or icon) showing which ability system is active. 
   - Ensure CultivationCastController suppression is communicated to the player.

4. **Longer term:** 
   - Consider a key‑binding settings menu. 
   - Add a "technique?" tooltip on slots that explains Dao/Realm/Qirequirements on hover (already partially present, but can be improved).

---
## Verification Checklist (Unity)

- [ ] Attempt a blocked ability cast; verify toast appears, slot dims, tooltip shows reason.  
- [ ] Observe key labels on AbilityBar slots; verify readability at typical UI scale.  
- [ ] Cast an ability that consumes Qi; verify Qi bar updates and any spend feedback.  
- [ ] Start a new game/session; observe first 30 seconds for any onboarding prompts.  
- [ ] Check that Technique prefabs have VFX assigned; count how many fall back to factory.  
- [ ] Presence of both AbilitySystem and CultivationCastController; verify which handles 1–5 presses and if any UI hint appears.  
- [ ] Qi bar color/state when Qi is 0, above 0, being spent.  

---
*End of report*