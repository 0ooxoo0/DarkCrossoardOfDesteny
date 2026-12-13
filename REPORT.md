# Report: Add warning for null VFX in CultivationCastController.SpawnVfx

## Short summary
Added `Debug.LogWarning` in the `SpawnVfx` method of `CultivationCastController` to warn when `technique.VfxPrefab` is null, preventing the "silent charging" effect where players spend Qi but see no VFX.

## Path to modified file
`Assets/Scripts/Cultivation/Runtime/CultivationCastController.cs`

## Evidence - code changes

**Before:**
```csharp
if (technique.VfxPrefab != null)
{
    // Эффект смотрит в сторону цели, а не «как повёрнут персонажа».
    Vector3 spawn = transform.position + Vector3.up * 1f + transform.forward * casterReach;
    Vector3 direction = point - spawn;
    Quaternion rotation = direction.sqrMagnitude > 0.0001f
        ? Quaternion.LookRotation(direction)
        : Quaternion.identity;

    var instance = Instantiate(technique.VfxPrefab, spawn, rotation);
    Destroy(instance, 5f);
    return;
}

CultivationVfxFactory.CreateCastBurst(point, ResolveColor(technique.DaoType));
```

**After:**
```csharp
if (technique.VfxPrefab != null)
{
    // Эффект смотрит в сторону цели, а не «как повёрнут персонажа».
    Vector3 spawn = transform.position + Vector3.up * 1f + transform.forward * casterReach;
    Vector3 direction = point - spawn;
    Quaternion rotation = direction.sqrMagnitude > 0.0001f
        ? Quaternion.LookRotation(direction)
        : Quaternion.identity;

    var instance = Instantiate(technique.VfxPrefab, spawn, rotation);
    Destroy(instance, 5f);
    return;
}
else
{
    Debug.LogWarning($"[Cultivation] VFXPrefab missing for technique {technique.DisplayName}. Falling back to factory.");
}

CultivationVfxFactory.CreateCastBurst(point, ResolveColor(technique.DaoType));
```

## Confirmation
The `else` branch was added after the `if (technique.VfxPrefab != null)` block. When `VfxPrefab` is null, a warning is now logged to the Unity Console with the technique display name, making designers aware of the missing prefab during playtesting.