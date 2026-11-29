using System.Text;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Отладочный HUD: FPS, счётчики чанков и POI, кнопки управления миром.</summary>
    public class WorldDebugHUD : MonoBehaviour
    {
        [Header("Ссылки")]
        [Tooltip("Менеджер чанков для счётчиков")]
        [SerializeField] private ChunkManager _chunkManager;
        [Tooltip("Точка входа мира для кнопки Regenerate")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("Система растительности для счётчиков инстансов")]
        [SerializeField] private VegetationSpawner _vegetation;
        [Header("Отображение")]
        [Tooltip("Интервал обновления строк, секунды")]
        [SerializeField] private float _refreshInterval = 0.5f;

        // Строки собираются заранее: OnGUI вызывается по нескольку раз за кадр,
        // и любая аллокация или интерполяция там стоит лишних сборок мусора.
        private readonly StringBuilder _builder = new StringBuilder(256);
        private string _cachedText = string.Empty;
        private float _nextRefreshTime;
        private int _frames;
        private float _fpsTimer;
        private float _fps;

        /// <summary>Кэширует строки статистики раз в интервал обновления.</summary>
        private void Update()
        {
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

            _builder.Clear();
            _builder.Append("FPS: ").Append(Mathf.RoundToInt(_fps));
            _builder.Append("\nЧанков загружено: ").Append(_chunkManager != null ? _chunkManager.LoadedCount : 0);
            _builder.Append("\nВ очереди: ").Append(_chunkManager != null ? _chunkManager.QueuedCount : 0);
            _builder.Append("\nГотово к применению: ").Append(_chunkManager != null ? _chunkManager.ReadyCount : 0);
            _builder.Append("\nВ фоне: ").Append(_chunkManager != null ? _chunkManager.InFlightCount : 0);
            _builder.Append("\nВ пуле: ").Append(_chunkManager != null ? _chunkManager.PooledCount : 0);
            if (_vegetation != null)
            {
                _builder.Append("\nИнстансов: ").Append(_vegetation.InstanceCount);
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

            _cachedText = _builder.ToString();
        }

        /// <summary>Рисует строки статистики и кнопки без аллокаций.</summary>
        private void OnGUI()
        {
            GUI.Label(new Rect(10f, 10f, 320f, 130f), _cachedText);

            if (_bootstrap != null && GUI.Button(new Rect(10f, 150f, 140f, 24f), "Regenerate"))
            {
                _bootstrap.Regenerate();
            }

            if (_bootstrap != null && GUI.Button(new Rect(10f, 180f, 140f, 24f), "Toggle Colliders"))
            {
                _bootstrap.ToggleColliders(true);
            }
        }
    }
}
