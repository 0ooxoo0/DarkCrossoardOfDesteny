using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Выбирает логическую группу рендереров-препятствий вместо одного ближайшего:
/// разумный родительский узел (крипта, секция стены, префаб), соседние части
/// и всё, что реально пересекает луч камеры до героя.
/// </summary>
public static class CameraOcclusionGroup
{
    /// <summary>
    /// Собирает рендереры, которые должны раствориться от одного попадания.
    /// Возвращает количество добавленных в <paramref name="results"/> элементов.
    /// </summary>
    /// <param name="colliderRoot">Объект с коллайдером, по которому пришло попадание.</param>
    /// <param name="candidates">Уже отфильтрованные рабочие рендереры под коллайдером.</param>
    /// <param name="hitPoint">Точка попадания луча.</param>
    /// <param name="rayOrigin">Начало луча (камера).</param>
    /// <param name="rayDirection">Нормализованное направление луча.</param>
    /// <param name="rayDistance">Длина луча до цели.</param>
    /// <param name="rayRadius">Радиус сферы луча, чтобы учесть близкую геометрию.</param>
    /// <param name="neighborRadius">Максимальный зазор между соприкасающимися частями группы.</param>
    /// <param name="maxGroupRenderers">Максимум рендереров в одной группе.</param>
    /// <param name="maxRenderers">Общий бюджет рендереров.</param>
    /// <param name="ignoredRoot">Корень, который нельзя растворять (герой).</param>
    public static int Collect(
        Transform colliderRoot,
        List<Renderer> candidates,
        Vector3 hitPoint,
        Vector3 rayOrigin,
        Vector3 rayDirection,
        float rayDistance,
        float rayRadius,
        float neighborRadius,
        int maxGroupRenderers,
        int maxRenderers,
        Transform ignoredRoot,
        List<Renderer> results)
    {
        if (results == null) return 0;

        results.Clear();
        if (candidates == null || candidates.Count == 0 || maxRenderers <= 0) return 0;

        Renderer anchor = FindNearestRenderer(candidates, hitPoint);
        if (anchor == null) return 0;

        AddUnique(anchor, results, maxRenderers, ignoredRoot);

        // Сначала — весь разумный узел иерархии вокруг ближайшего рендерера.
        Transform stopAbove = colliderRoot != null ? colliderRoot.parent : null;
        Transform groupRoot = FindGroupRoot(anchor.transform, stopAbove, candidates, maxGroupRenderers);
        if (groupRoot != null)
        {
            for (int i = 0; i < candidates.Count && results.Count < maxRenderers; i++)
            {
                Renderer candidate = candidates[i];
                if (candidate == null) continue;
                if (!candidate.transform.IsChildOf(groupRoot)) continue;
                AddUnique(candidate, results, maxRenderers, ignoredRoot);
            }
        }

        // Затем — всё, что физически перекрывает луч камеры: даже соседи из других веток.
        if (rayDistance > 0.01f)
        {
            Vector3 direction = rayDirection.sqrMagnitude > 0.0001f
                ? rayDirection.normalized
                : Vector3.forward;
            Ray ray = new Ray(rayOrigin, direction);

            for (int i = 0; i < candidates.Count && results.Count < maxRenderers; i++)
            {
                Renderer candidate = candidates[i];
                if (candidate == null) continue;
                if (IsBackgroundMass(candidate, hitPoint)) continue;
                if (!IntersectsRay(candidate.bounds, ray, rayDistance, rayRadius)) continue;
                AddUnique(candidate, results, maxRenderers, ignoredRoot);
            }
        }

        // Соприкасающиеся части (секции стены, тело/дверь крипты, надгробия внутри)
        // растут связным островом. Даже если они лежат в разных ветках иерархии.
        if (neighborRadius > 0.001f && results.Count < maxRenderers)
        {
            int groupLimit = Mathf.Min(maxRenderers, Mathf.Max(1, maxGroupRenderers));

            for (int cursor = 0; cursor < results.Count && results.Count < groupLimit; cursor++)
            {
                Bounds neighborhood = results[cursor].bounds;
                neighborhood.Expand(neighborRadius * 2f);

                for (int i = 0; i < candidates.Count && results.Count < groupLimit; i++)
                {
                    Renderer candidate = candidates[i];
                    if (candidate == null) continue;
                    if (IsBackgroundMass(candidate, hitPoint)) continue;
                    if (!neighborhood.Intersects(candidate.bounds)) continue;
                    AddUnique(candidate, results, groupLimit, ignoredRoot);
                }
            }
        }

        return results.Count;
    }

    /// <summary>Ближайший к точке попадания рабочий рендерер.</summary>
    public static Renderer FindNearestRenderer(List<Renderer> candidates, Vector3 hitPoint)
    {
        Renderer best = null;
        float bestDistance = float.MaxValue;

        if (candidates == null) return null;

        for (int i = 0; i < candidates.Count; i++)
        {
            Renderer candidate = candidates[i];
            if (candidate == null) continue;

            // Крупные bounds (скала, крона) могут накрывать точку попадания,
            // поэтому при равной дистанции предпочитаем компактную деталь.
            float distance = candidate.bounds.SqrDistance(hitPoint) +
                             0.001f * candidate.bounds.size.sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>
    /// Поднимается по родителям, пока поддерево остаётся небольшим.
    /// Так крипта из тела/стекла/двери растворяется целиком,
    /// а корень кладбища на сотни рендереров не захватывается.
    /// </summary>
    public static Transform FindGroupRoot(
        Transform anchor,
        Transform stopAbove,
        List<Renderer> candidates,
        int maxGroupRenderers)
    {
        if (anchor == null) return null;
        if (maxGroupRenderers <= 0) return anchor;

        Transform root = anchor;
        Transform cursor = anchor.parent;

        while (cursor != null && cursor != stopAbove)
        {
            int count = 0;
            bool tooMany = false;

            for (int i = 0; i < candidates.Count; i++)
            {
                Renderer candidate = candidates[i];
                if (candidate == null) continue;
                if (!candidate.transform.IsChildOf(cursor)) continue;

                count++;
                if (count > maxGroupRenderers)
                {
                    tooMany = true;
                    break;
                }
            }

            if (tooMany || count == 0) break;

            root = cursor;
            cursor = cursor.parent;
        }

        return root;
    }

    /// <summary>Пересекает ли расширенный на радиус луч отрезок камеры до цели.</summary>
    public static bool IntersectsRay(Bounds bounds, Ray ray, float maxDistance, float radius)
    {
        if (radius > 0f) bounds.Expand(radius * 2f);

        float distance;
        if (!bounds.IntersectRay(ray, out distance)) return false;
        return distance <= maxDistance + 0.001f;
    }

    /// <summary>Рендерер можно растворять и он реально видим.</summary>
    public static bool IsUsable(Renderer renderer)
    {
        if (renderer == null || !renderer.enabled) return false;
        if (!renderer.gameObject.activeInHierarchy) return false;

        // Партиклы/трейлы не переносятся на dissolve-шаблон без потери вида.
        if (renderer is ParticleSystemRenderer) return false;
        if (renderer is LineRenderer) return false;
        if (renderer is TrailRenderer) return false;

        // Пол и плоские плиты растворять нельзя: в экранной маске получится дыра в земле.
        Vector3 size = renderer.bounds.size;
        float footprint = Mathf.Max(size.x, size.z);
        if (size.y <= 0.3f && footprint >= 1f) return false;

        // Срезанная/прозрачная листва и стекло на dissolve-шаблоне теряют вид.
        Material material = renderer.sharedMaterial;
        if (material != null)
        {
            // Уже растворённый рендерер остаётся в кэше, несмотря на прозрачную очередь.
            if (material.HasProperty("_DissolveAmount")) return true;
            if (material.renderQueue >= 3000) return false;
            if (material.HasProperty("_Surface") && material.GetFloat("_Surface") > 0.5f) return false;
            if (material.HasProperty("_AlphaClip") && material.GetFloat("_AlphaClip") > 0.5f) return false;
        }

        return true;
    }

    /// <summary>
    /// Крупные скалы/деревья с огромными bounds часто лишь касаются луча,
    /// но не перекрывают героя. Их растворяем, только если попали в якорь.
    /// </summary>
    private static bool IsBackgroundMass(Renderer renderer, Vector3 hitPoint)
    {
        Vector3 size = renderer.bounds.size;
        if (size.sqrMagnitude <= 36f) return false; // диагональ до 6 м

        return Vector3.Distance(renderer.bounds.center, hitPoint) > 3f;
    }

    private static void AddUnique(
        Renderer renderer,
        List<Renderer> results,
        int maxRenderers,
        Transform ignoredRoot)
    {
        if (renderer == null || results.Count >= maxRenderers) return;
        if (ignoredRoot != null &&
            (renderer.transform == ignoredRoot || renderer.transform.IsChildOf(ignoredRoot)))
        {
            return;
        }

        if (results.Contains(renderer)) return;
        results.Add(renderer);
    }
}
