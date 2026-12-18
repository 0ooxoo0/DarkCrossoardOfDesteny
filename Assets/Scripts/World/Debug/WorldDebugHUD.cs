using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace DarkCrossroad.World
{
    /// <summary>Отладочный HUD: FPS, слои готовности чанков, бюджет стриминга и память.</summary>
    public class WorldDebugHUD : MonoBehaviour
    {
        [Header("Ссылки")]
        [Tooltip("Менеджер чанков для счётчиков")]
        [SerializeField] private ChunkManager _chunkManager;
        [Tooltip("Точка входа мира для кнопки Regenerate")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Система растительности для счётчиков инстансов")]
        [SerializeField] private VegetationSpawner _vegetation;
        [Tooltip("Спавнер маркеров POI для счётчика площадок")]
        [SerializeField] private NullBuildingSpawner _buildingSpawner;
        [Tooltip("Спавнер животных для счётчиков пула и живых")]
        [SerializeField] private AnimalSpawner _animalSpawner;
        [Tooltip("Трава вокруг героя: счётчик травинок и времена перестройки")]
        [SerializeField] private GrassSpawner _grassSpawner;
        [Tooltip("Конфиг мира для радиусов и бюджета")]
        [SerializeField] private WorldConfig _worldConfig;
        [Header("Отображение")]
        [Tooltip("Интервал обновления строк, секунды")]
        [SerializeField] private float _refreshInterval = 0.5f;
        [Tooltip("Рисовать границы площадок POI в окне Scene")]
        [SerializeField] private bool _showPlatformBounds;

        // Окно POI для Gizmos: собирается в main thread по требованию, а не каждый кадр.
        private readonly List<POI> _gizmoPois = new List<POI>(32);
        private POIManager _poi;
        private Transform _gizmoTarget;

        // Строки собираются заранее: OnGUI вызывается по нескольку раз за кадр,
        // и любая аллокация или интерполяция там стоит лишних сборок мусора.
        private readonly StringBuilder _builder = new StringBuilder(512);
        private string _cachedText = string.Empty;
        private float _nextRefreshTime;
        private int _frames;
        private float _fpsTimer;
        private float _fps;
        private long _nativeMemoryMb;
        private long _managedMemoryMb;

        // По умолчанию HUD скрыт и не перехватывает ввод; включается осознанно по F9.
        private bool _visible;

        public bool IsVisible => _visible;

        public void SetVisible(bool visible)
        {
            _visible = visible;
        }

        public void ToggleVisibility()
        {
            _visible = !_visible;
        }

        /// <summary>Снимок памяти за прошлое обновление: счётчики памяти в Update не аллоцируют.</summary>
        private void RefreshMemory()
        {
            // GetTotalAllocatedMemoryLong читается раз в интервал, а не в OnGUI: OnGUI вызывается
            // по нескольку раз за кадр, и нативный запрос там был бы лишним.
            _nativeMemoryMb = Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            _managedMemoryMb = GC.GetTotalMemory(false) / (1024 * 1024);
        }

        /// <summary>Кэширует строки статистики раз в интервал обновления.</summary>
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F9)) ToggleVisibility();
            if (!_visible) return;

            _frames++;
            _fpsTimer += Time.unscaledDeltaTime;
            if (_fpsTimer >= _refreshInterval)
            {
                _fps = _frames / _fpsTimer;
                _frames = 0;
                _fpsTimer = 0f;
            }

            if (Time.unscaledTime < _nextRefreshTime) return;
            _nextRefreshTime = Time.unscaledTime + _refreshInterval;
            RefreshMemory();

            _builder.Clear();
            _builder.Append("FPS: ").Append(Mathf.RoundToInt(_fps));

            if (_worldConfig != null)
            {
                _builder.Append("\nРадиусы (видно/задел): ").Append(_worldConfig.RenderRadiusChunks)
                    .Append(" / ").Append(_worldConfig.TargetRadiusChunks)
                    .Append(", бюджет ").Append(_worldConfig.StreamingBudgetMs.ToString("F1")).Append(" мс");
            }

            if (_chunkManager != null)
            {
                _builder.Append("\nЧанков: видно ").Append(_chunkManager.VisibleCount)
                    .Append(", задел ").Append(_chunkManager.MeshAppliedCount)
                    .Append(", генерируется ").Append(_chunkManager.GeneratingCount)
                    .Append(", в очереди ").Append(_chunkManager.QueuedCount);
                _builder.Append("\nЗагружено: ").Append(_chunkManager.LoadedCount)
                    .Append(", в пуле чанков ").Append(_chunkManager.PooledCount);
                _builder.Append("\nПрименено: ").Append(_chunkManager.AppliedLastFrame)
                    .Append(", видимость: ").Append(_chunkManager.VisibilityChangesLastFrame)
                    .Append(", выгружено: ").Append(_chunkManager.UnloadedLastFrame);
                _builder.Append("\nСтриминг: ").Append(_chunkManager.StreamingMsLastFrame.ToString("F2"))
                    .Append(" мс, пик 60 кадров ").Append(_chunkManager.StreamingMsPeak60.ToString("F2")).Append(" мс");
                _builder.Append("\nChunkData: создано ").Append(_chunkManager.ChunkDataCreated)
                    .Append(", в пуле ").Append(_chunkManager.ChunkDataPooled);
            }

            if (_gizmoTarget != null)
            {
                Vector3 targetPosition = _gizmoTarget.position;
                _builder.Append("\nЦель «").Append(_gizmoTarget.name).Append("»: ")
                    .Append(targetPosition.x.ToString("F1")).Append(", ")
                    .Append(targetPosition.y.ToString("F1")).Append(", ")
                    .Append(targetPosition.z.ToString("F1"));
            }

            if (_vegetation != null)
            {
                _builder.Append("\nИнстансов: ").Append(_vegetation.InstanceCount)
                    .Append(", чанков ").Append(_vegetation.ResidentChunkCount)
                    .Append(", рисуется ").Append(_vegetation.RenderedChunkCount);
                _builder.Append("\nРасстановка: ").Append(_vegetation.LastBuildMs.ToString("F2")).Append(" мс");
                _builder.Append("\nРендер: ").Append(_vegetation.LastRenderMs.ToString("F2")).Append(" мс, вызовов ").Append(_vegetation.LastDrawCalls);
                if (!_vegetation.InstancingSupported)
                {
                    _builder.Append("\nМатериалов без instancing: ").Append(_vegetation.InstancingWarnings);
                }

                if (_vegetation.ActiveColliders > 0)
                {
                    _builder.Append("\nКоллайдеров: ").Append(_vegetation.ActiveColliders);
                }
            }

            if (_chunkManager != null)
            {
                _builder.Append("\nPOI в окне чанка: ").Append(_chunkManager.PoiCount);
                if (_buildingSpawner != null) _builder.Append(", маркеров ").Append(_buildingSpawner.MarkerCount);
            }

            if (_animalSpawner != null)
            {
                _builder.Append("\nЖивотных: живых ").Append(_animalSpawner.AliveCount)
                    .Append(", в пуле ").Append(_animalSpawner.PooledCount)
                    .Append(", создано ").Append(_animalSpawner.PoolCreatedCount)
                    .Append(", чанков ").Append(_animalSpawner.ChunkCount);
                _builder.Append("\nСпавн/деспавн всего: ").Append(_animalSpawner.SpawnedTotal)
                    .Append(" / ").Append(_animalSpawner.DespawnedTotal)
                    .Append(" | тик ").Append(_chunkManager != null ? _chunkManager.AnimalMsLastFrame.ToString("F3") : "-")
                    .Append(" мс");
            }

            // Трава: патч строится целиком в фоне, поэтому время сборки и применения
            // разведены — по ним видно, что именно стоит денег при перестройке.
            if (_grassSpawner != null)
            {
                _builder.Append("\nТравы: травинок ").Append(_grassSpawner.BladeCount)
                    .Append(" из ").Append(_grassSpawner.CandidateCount)
                    .Append(", перестроек ").Append(_grassSpawner.RebuildCount);
                _builder.Append("\nПатч: origin ").Append(_grassSpawner.PatchOrigin.x.ToString("F0"))
                    .Append(", ").Append(_grassSpawner.PatchOrigin.y.ToString("F0"))
                    .Append(" | сборка ").Append(_grassSpawner.LastBuildMs.ToString("F2"))
                    .Append(" мс, применение ").Append(_grassSpawner.LastApplyMs.ToString("F2")).Append(" мс");
                _builder.Append("\nОтсев: радиус ").Append(_grassSpawner.RejectRadius)
                    .Append(", склон ").Append(_grassSpawner.RejectSlope)
                    .Append(", вода ").Append(_grassSpawner.RejectWater)
                    .Append(", биом ").Append(_grassSpawner.RejectBiome)
                    .Append(", кучность ").Append(_grassSpawner.RejectClump)
                    .Append(" | приминание ").Append(_grassSpawner.TrampleActiveCount);
                if (!string.IsNullOrEmpty(_grassSpawner.LastError))
                {
                    _builder.Append("\nОШИБКА травы: ").Append(_grassSpawner.LastError);
                }
            }

            // Граф дорог: рёбер пока нет — строка не выводится, чтобы не занимать место зря.
            if (_bootstrap != null && _bootstrap.RoadNetwork != null)
            {
                RoadNetwork roads = _bootstrap.RoadNetwork;
                _builder.Append("\nГраф дорог: POI ").Append(roads.PointCount)
                    .Append(", рёбер ").Append(roads.Edges.Count)
                    .Append(" (MST ").Append(roads.MstEdgeCount)
                    .Append(", доп. ").Append(roads.ExtraEdgeCount).Append(")");
                _builder.Append("\nСтепени: 0 — ").Append(roads.IsolatedCount)
                    .Append(", 1 — ").Append(roads.Degree1Count)
                    .Append(", 2 — ").Append(roads.Degree2Count)
                    .Append(", 3+ — ").Append(roads.Degree3PlusCount)
                    .Append(" | ").Append(roads.LastRebuildMs.ToString("F3")).Append(" мс");
            }

            // Планировщик путей: строки появляются только когда он подключён и что-то посчитал.
            if (_chunkManager != null && _chunkManager.PathCacheCount + _chunkManager.PathsQueued > 0)
            {
                _builder.Append("\nПути: посчитано ").Append(_chunkManager.PathsBuilt)
                    .Append(", в кэше ").Append(_chunkManager.PathCacheCount)
                    .Append(", в очереди ").Append(_chunkManager.PathsQueued)
                    .Append(", отменено ").Append(_chunkManager.PathsCancelled);
                _builder.Append("\nОжидание: p50 ").Append(_chunkManager.PathMedianMs.ToString("F1"))
                    .Append(" мс, последний ").Append(_chunkManager.PathLastMs.ToString("F1")).Append(" мс");
                _builder.Append("\nВоркеров занято: ").Append(_chunkManager.BusyPathWorkers).Append(" из ")
                    .Append(_chunkManager.PathWorkerCount)
                    .Append(" | задача ~").Append(_chunkManager.EstimatedPathMs.ToString("F1")).Append(" мс")
                    .Append(", шаг ").Append(_chunkManager.PathPlanMsLastFrame.ToString("F3")).Append(" мс");
            }

            _builder.Append("\nПамять: нативная ").Append(_nativeMemoryMb).Append(" МБ")
                .Append(", managed ").Append(_managedMemoryMb).Append(" МБ");

            _cachedText = _builder.ToString();
        }

        /// <summary>Подключает источник POI и цель: вокруг неё собираются площадки для Gizmos и выводится её позиция.</summary>
        public void BindPOI(POIManager poi, Transform target)
        {
            _poi = poi;
            _gizmoTarget = target;
        }

        /// <summary>Рисует строки статистики и кнопки без аллокаций.</summary>
        private void OnGUI()
        {
            if (!_visible) return;

            GUI.Label(new Rect(10f, 10f, 520f, 260f), _cachedText);

            if (_bootstrap != null && GUI.Button(new Rect(10f, 280f, 140f, 24f), "Regenerate"))
            {
                _bootstrap.Regenerate();
            }

            if (_bootstrap != null && GUI.Button(new Rect(10f, 310f, 140f, 24f), "Toggle Colliders"))
            {
                _bootstrap.ToggleColliders(true);
            }

            if (GUI.Button(new Rect(10f, 340f, 180f, 24f), _showPlatformBounds ? "Границы площадок: вкл" : "Границы площадок: выкл"))
            {
                _showPlatformBounds = !_showPlatformBounds;
            }
        }

        /// <summary>
        /// Рисует границы площадок POI вокруг цели: рамка на высоте площадки плюс вертикальная стойка.
        /// Собирается только когда отрисовка включена. Хук общий, а не OnDrawGizmosSelected:
        /// кнопка включения рисует границы независимо от того, выбран объект HUD или нет.
        /// </summary>
        private void OnDrawGizmos()
        {
            if (!_showPlatformBounds || _poi == null || _worldConfig == null) return;

            Transform target = _gizmoTarget != null ? _gizmoTarget : transform;
            ChunkCoord center = ChunkCoord.FromWorld(target.position.x, target.position.z, _worldConfig.ChunkSize);
            _gizmoPois.Clear();
            _poi.CollectPOIs(center, 1, _gizmoPois);

            Gizmos.color = Color.yellow;
            for (int i = 0; i < _gizmoPois.Count; i++)
            {
                POI poi = _gizmoPois[i];
                if (poi.PlatformSize.x == 0) continue;

                var center3 = poi.Position;
                var size = new Vector3(poi.PlatformSize.x, 1f, poi.PlatformSize.y);
                Gizmos.DrawWireCube(center3, size);
                Gizmos.DrawLine(new Vector3(center3.x, 0f, center3.z), new Vector3(center3.x, center3.y, center3.z));
            }
        }
    }
}
