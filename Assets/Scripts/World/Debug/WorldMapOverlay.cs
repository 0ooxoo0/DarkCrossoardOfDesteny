using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Profiling;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Карта мира без прогрузки чанков: миникарта в углу экрана и полная карта по клавише.
    /// Обе рисуются из того же источника, что и мир: <see cref="HeightField"/> и <see cref="RoadNetwork"/>
    /// — оба считаются от мировых координат, а не от сгенерированных чанков.
    /// Растеризация идёт в фоновом потоке (см. <see cref="WorldMapBaker"/>), применение пикселей —
    /// в main thread: Texture2D.Apply из фона запрещён, схема та же, что у RoadRenderer.
    /// </summary>
    [AddComponentMenu("DarkCrossroad/World/WorldMapOverlay")]
    public class WorldMapOverlay : MonoBehaviour
    {
        private static readonly ProfilerMarker SnapshotPoisMarker = new ProfilerMarker("WorldMapOverlay.SnapshotPois");
        private static readonly ProfilerMarker SnapshotRoadsMarker = new ProfilerMarker("WorldMapOverlay.SnapshotRoads");
        private static readonly ProfilerMarker OverlaysMarker = new ProfilerMarker("WorldMapOverlay.BakeOverlays");
        private static readonly ProfilerMarker ApplyMarker = new ProfilerMarker("WorldMapOverlay.ApplyTiles");

        /// <summary>Поток main thread: по нему доказывается, что сбор POI идёт НЕ из Update/OnGUI.</summary>
        private static readonly int MainThreadId = Thread.CurrentThread.ManagedThreadId;

        /// <summary>Сколько раз собран список площадок POI; для чек-листа приёмки M8.</summary>
        private int _poiSnapshotCount;
        /// <summary>Сколько из этих сборов пришло из main thread: обязано быть 0.</summary>
        private int _poiSnapshotOnMainThread;


        /// <summary>Слой карты: две текстуры (готовая и собираемая), область мира, состояние сборки.</summary>
        private sealed class Layer
        {
            /// <summary>Готовая текстура: показывается на экране; null, пока не посчитан ни один бейк.</summary>
            public Texture2D Texture;
            /// <summary>Текстура текущей сборки: в неё идут тайлы, она становится видимой последним шагом.</summary>
            public Texture2D Build;
            /// <summary>Пиксели собираемой текстуры.</summary>
            public Color32[] Pixels;
            /// <summary>Область мира, под которую идёт сборка.</summary>
            public WorldMapBaker.Area Area;
            /// <summary>Область мира готовой текстуры: по ней ставится маркер игрока.</summary>
            public WorldMapBaker.Area DisplayArea;
            /// <summary>Мировая точка центра области сборки, по ней решается, пора ли пересчитывать.</summary>
            public Vector2 Center;
            /// <summary>Есть ли готовая текстура: до первого полного бейка показывать нечего.</summary>
            public bool Ready;
            /// <summary>Есть незавершённая работа: снимается только после последнего тайла.</summary>
            public bool Pending;
            /// <summary>Сколько тайлов уже посчитано в текущем бейке.</summary>
            public int TilesDone;
            /// <summary>Сторона текстуры, под которую идёт сборка.</summary>
            public int Resolution;
            /// <summary>Снимок дорог слоя: делается в main thread, до конца бейка не меняется.</summary>
            public readonly List<WorldMapBaker.RoadLine> Roads = new List<WorldMapBaker.RoadLine>(128);
            /// <summary>Снимок площадок POI слоя: собирается в фоне на первом тайле.</summary>
            public readonly List<WorldMapBaker.PoiMark> Marks = new List<WorldMapBaker.PoiMark>(32);
            /// <summary>Буфер сбора POI: свой на слой, иначе слои затирают окно друг друга.</summary>
            public readonly List<POI> PoiScratch = new List<POI>(32);
            /// <summary>Буферы тайлов одного шага: переиспользуются, чтобы не мусорить в куче.</summary>
            public readonly List<Color32[]> TileBuffers = new List<Color32[]>(8);
            /// <summary>Буфер переупаковки обрезанного тайла: SetPixels32 требует плотной раскладки.</summary>
            public Color32[] Repack;
        }

        [Header("Ссылки")]
        [Tooltip("Точка входа мира: даёт высоты, граф дорог и менеджер POI")]
        [SerializeField] private WorldBootstrap _bootstrap;
        [Tooltip("За кем следит миникарта; пусто — за этим объектом")]
        [SerializeField] private Transform _target;
        [Tooltip("Конфиг мира: цвета биомов, масштаб высоты, размер чанка")]
        [SerializeField] private WorldConfig _worldConfig;
        [Header("Миникарта")]
        [Tooltip("Показывать миникарту")]
        [SerializeField] private bool _showMinimap = true;
        [Tooltip("Сторона миникарты на экране, пиксели")]
        [SerializeField] private int _minimapScreenSize = 200;
        [Tooltip("Сторона текстуры миникарты, пиксели")]
        [SerializeField] private int _minimapTextureSize = 128;
        [Tooltip("Сколько метров мира попадает в миникарту")]
        [SerializeField] private float _minimapWorldSize = 400f;
        [Header("Полная карта")]
        [Tooltip("Клавиша открытия полной карты")]
        [SerializeField] private KeyCode _fullMapKey = KeyCode.M;
        [Tooltip("Сторона текстуры полной карты, пиксели")]
        [SerializeField] private int _fullMapTextureSize = 256;
        [Tooltip("Сколько метров мира попадает в полную карту")]
        [SerializeField] private float _fullMapWorldSize = 4000f;
        [Header("Слои")]
        [Tooltip("Рисовать дороги")]
        [SerializeField] private bool _drawRoads = true;
        [Tooltip("Рисовать площадки POI")]
        [SerializeField] private bool _drawPois = true;
        [Tooltip("Доля половины стороны области, на которой начинается упреждающий пересчёт. " +
                 "0.6 — на 60% пути от центра к краю миникарты: остаётся 40% запаса, " +
                 "а готовая карта подменяется целиком, поэтому «телевизора» не видно")]
        [Range(0.1f, 0.95f)]
        [SerializeField] private float _preloadFraction = 0.6f;
        [Tooltip("Бюджет бейка карты на кадр в миллисекундах. Прервать фон нельзя, поэтому проверка " +
                 "идёт ПЕРЕД следующим тайлом. Замер: тайл 16×16 на 400 м — около 1 мс")]
        [SerializeField] private float _bakeBudgetMs = 1.5f;
        [Tooltip("Подпись заглушки, пока карта считается")]
        [SerializeField] private string _loadingLabel = "Загрузка карты";

        /// <summary>Предел стороны текстуры: SetPixelData принимает не больше 2 ГБ, но 512² уже 1 МБ.</summary>
        private const int MaxTextureSide = 512;
        /// <summary>Сторона маркера игрока на миникарте, пиксели. Ширина треугольника — 44% стороны.</summary>
        private const float ArrowSize = 18f;
        /// <summary>Во сколько раз маркер может вырасти на полной карте: на большой карте 18 px не видно.</summary>
        private const float ArrowMaxScale = 1.8f;
        /// <summary>
        /// Насколько центр масс треугольника ниже центра его квадрата, в долях стороны.
        /// Ось вращения ставится туда, иначе маркер при повороте камеры «облетает» точку игрока.
        /// </summary>
        private const float ArrowCentroidBelowCenter = 0.177f;

        private static Texture2D _arrow;
        private Camera _viewCamera;

        private readonly Layer _mini = new Layer();
        private readonly Layer _full = new Layer();

        private Color32[] _biomeColors;
        private bool _building;
        private bool _fullOpen;
        private bool _hudHidden;
        private GUIStyle overlayButtonStyle;

        /// <summary>
        /// Счётчик бейков обычным полем, а не авто-свойством: Unity сериализует backing-поле
        /// авто-свойства и при перезагрузке домена восстанавливает счётчик из прошлого домена,
        /// тогда как <see cref="_mini"/>/<see cref="_full"/> обнуляются — счётчик начинал врать
        /// (§5 PROJECT_CONTEXT.md).
        /// </summary>
        private int _bakeCount;

        /// <summary>Открыта ли полная карта; читается внешним UI, если ему нужно блокировать ввод.</summary>
        public bool IsFullMapOpen => _fullOpen;

        /// <summary>Скрыта ли миникарта вместе с игровым HUD (полная карта при этом рисуется сама).</summary>
        public bool HudHidden => _hudHidden;

        /// <summary>Прямоугольник миникарты в координатах IMGUI (начало сверху-слева).</summary>
        public Rect MinimapRect => MapOverlayModel.MinimapRect(Screen.width, _minimapScreenSize, MapOverlayModel.MinimapMargin);

        /// <summary>Попал ли курсор (Input.mousePosition, начало снизу-слева) в миникарту.</summary>
        public bool IsPointerOverMinimap(Vector2 mouseScreenPosition)
        {
            return MapOverlayModel.IsPointerOverMinimap(mouseScreenPosition, Screen.width, Screen.height,
                _minimapScreenSize, MapOverlayModel.MinimapMargin);
        }

        /// <summary>Скрывает/показывает миникарту, не выключая отрисовку полной карты.</summary>
        public void SetHudHidden(bool hidden)
        {
            _hudHidden = hidden;
        }

        /// <summary>Подпись клавиши закрытия для строки под картой (задаёт аудио/UI-хук).</summary>
        public string CloseKeyLabel { get; set; }

        /// <summary>Открывает полную карту (ввод и курсор ведёт MapOverlayPanelUI).</summary>
        public void OpenFullMap()
        {
            _fullOpen = true;
        }

        /// <summary>Закрывает полную карту.</summary>
        public void CloseFullMap()
        {
            _fullOpen = false;
        }

        /// <summary>Переключает полную карту. Ввод обрабатывает внешний слой (SceneAudioDirector/меню).</summary>
        public void ToggleFullMap()
        {
            _fullOpen = !_fullOpen;
        }

        /// <summary>Кнопка «Инвентарь» на полной карте: карта закрывается, запрос уходит в UI-слой.</summary>
        public event Action InventoryRequested;

        /// <summary>Кнопка «Настройки Дао» на полной карте: карта закрывается, запрос уходит в UI-слой.</summary>
        public event Action DaoSettingsRequested;

        /// <summary>Запрос открытия инвентаря с полной карты.</summary>
        public void RequestInventoryFromMap()
        {
            CloseFullMap();
            InventoryRequested?.Invoke();
        }

        /// <summary>Запрос открытия «Настроек Дао» с полной карты.</summary>
        public void RequestDaoSettingsFromMap()
        {
            CloseFullMap();
            DaoSettingsRequested?.Invoke();
        }
        /// <summary>Готовность: без высот и конфига карту строить не из чего.</summary>
        public bool IsReady => _bootstrap != null && _worldConfig != null && _bootstrap.HeightField != null;
        /// <summary>Число пересчётов слоёв с момента старта, для отладки.</summary>
        public int BakeCount => _bakeCount;
        /// <summary>Посчитанных тайлов миникарты; для замеров чек-листа.</summary>
        public int MiniTilesDone => _mini.TilesDone;
        /// <summary>Полное число тайлов миникарты при её разрешении.</summary>
        public int MiniTilesTotal => TilesTotal(_mini.Resolution);
        /// <summary>Посчитанных тайлов полной карты.</summary>
        public int FullTilesDone => _full.TilesDone;
        /// <summary>Полное число тайлов полной карты.</summary>
        public int FullTilesTotal => TilesTotal(_full.Resolution);
        /// <summary>Осталась ли у слоя незавершённая работа.</summary>
        public bool MiniPending => _mini.Pending;
        /// <summary>Осталась ли у полной карты незавершённая работа.</summary>
        public bool FullPending => _full.Pending;
        /// <summary>Сколько раз собран список площадок POI: доказательство чек-листа M8.</summary>
        public int PoiSnapshotCount => _poiSnapshotCount;
        /// <summary>Сколько сборов POI пришло из main thread: чек-лист требует ровно 0.</summary>
        public int PoiSnapshotOnMainThread => _poiSnapshotOnMainThread;

        /// <summary>Проверяет готовность мира и переключает полную карту.</summary>
        private void Update()
        {
            if (!IsReady) return;

            TryBake();
        }

        /// <summary>Рисует слои и маркер игрока. Недорисованный слой не показывается: вместо него заглушка.</summary>
        private void OnGUI()
        {
            if (!IsReady) return;

            Transform target = ResolveTarget();

            if (_fullOpen)
            {
                Rect rect = MapOverlayModel.FullMapRect(Screen.width, Screen.height);

                Color previous = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = previous;

                // Пока слой не готов, вместо «проявляющейся» карты — заглушка с прогрессом.
                if (!_full.Ready) DrawLoading(rect, _full);
                else
                {
                    GUI.DrawTexture(rect, _full.Texture, ScaleMode.StretchToFill, false);
                    GUI.Box(rect, GUIContent.none);
                    DrawPlayerMarker(_full, rect, target);
                }

                string closeKey = string.IsNullOrEmpty(CloseKeyLabel) ? _fullMapKey.ToString() : CloseKeyLabel;
                GUI.Label(new Rect(rect.x, rect.y + rect.height + 6f, rect.width, 24f),
                    "Карта мира: " + _fullMapWorldSize.ToString("F0") + " м. " + closeKey + " — закрыть");

                // Кнопки рисуются тем же IMGUI-слоем, что и карта, поэтому гарантированно
                // видны и кликабельны поверх канваса (порядок IMGUI/Canvas не зависит от сцены).
                DrawOverlayButtons(rect);
                return;
            }

            if (!_showMinimap || _hudHidden) return;

            Rect minimap = MapOverlayModel.MinimapRect(Screen.width, _minimapScreenSize, MapOverlayModel.MinimapMargin);
            if (!_mini.Ready)
            {
                DrawLoading(minimap, _mini);
                return;
            }

            GUI.DrawTexture(minimap, _mini.Texture, ScaleMode.StretchToFill, false);
            GUI.Box(minimap, GUIContent.none);
            DrawPlayerMarker(_mini, minimap, target);
        }
        /// <summary>Кнопки «Инвентарь» / «Настройки Дао» / «Закрыть» рядом с полной картой.</summary>
        private void DrawOverlayButtons(Rect mapRect)
        {
            MapOverlayButtonLayout[] layouts = MapOverlayModel.BuildFullMapButtons(Screen.width, Screen.height, mapRect);
            if (overlayButtonStyle == null)
            {
                overlayButtonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height * 0.022f)),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                };
                overlayButtonStyle.normal.textColor = new Color(0.93f, 0.88f, 0.78f, 1f);
                overlayButtonStyle.hover.textColor = Color.white;
                overlayButtonStyle.active.textColor = Color.white;
            }

            for (int i = 0; i < layouts.Length; i++)
            {
                if (GUI.Button(layouts[i].Rect, layouts[i].Label, overlayButtonStyle))
                    HandleOverlayButton(layouts[i].Button);
            }
        }

        private void HandleOverlayButton(MapOverlayButton button)
        {
            switch (button)
            {
                case MapOverlayButton.Inventory:
                    RequestInventoryFromMap();
                    break;
                case MapOverlayButton.DaoSettings:
                    RequestDaoSettingsFromMap();
                    break;
                case MapOverlayButton.Close:
                    CloseFullMap();
                    break;
            }
        }

        /// <summary>Заглушка вместо недорисованной карты: плита, подпись и полоса прогресса.</summary>
        private void DrawLoading(Rect rect, Layer layer)
        {
            Color previous = GUI.color;
            GUI.color = new Color(0.06f, 0.08f, 0.11f, 0.95f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;

            // Разрешение может быть ещё не задано: слой создаётся при первом бейке.
            int total = layer.Resolution > 0 ? TilesTotal(layer.Resolution) : 0;
            float progress = total > 0 ? Mathf.Clamp01(layer.TilesDone / (float)total) : 0f;

            const float barHeight = 8f;
            var track = new Rect(rect.x + rect.width * 0.15f, rect.y + rect.height * 0.5f + 14f,
                rect.width * 0.7f, barHeight);
            GUI.color = new Color(1f, 1f, 1f, 0.18f);
            GUI.DrawTexture(track, Texture2D.whiteTexture);
            GUI.color = new Color(0.55f, 0.78f, 1f, 1f);
            GUI.DrawTexture(new Rect(track.x, track.y, track.width * progress, track.height), Texture2D.whiteTexture);
            GUI.color = previous;

            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(rect.height * 0.075f)),
                fontStyle = FontStyle.Bold,
            };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(rect.x, rect.y + rect.height * 0.5f - 20f, rect.width, 24f),
                _loadingLabel + " " + Mathf.RoundToInt(progress * 100f) + "%", style);
        }

        /// <summary>
        /// Маркер игрока поверх слоя: вытянутая стрелка с подсвеченным остриём, повёрнутая по
        /// направлению взгляда. Позиция считается по области ГОТОВОЙ текстуры, поэтому при
        /// пересчёте маркер не прыгает вместе со сборкой.
        /// </summary>
        private void DrawPlayerMarker(Layer layer, Rect rect, Transform target)
        {
            float areaSize = layer.DisplayArea.Size;
            if (areaSize <= 0f) return;

            Vector3 world = target.position;
            float u = (world.x - layer.DisplayArea.MinX) / areaSize;
            float v = (world.z - layer.DisplayArea.MinZ) / areaSize;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return;

            var center = new Vector2(rect.x + u * rect.width, rect.y + (1f - v) * rect.height);
            float angle = ResolveHeadingAngle(target);

            // На миникарте маркер фиксированный, на полной карте растёт вместе с ней до ArrowMaxScale.
            float markerSize = Mathf.Clamp(rect.width * 0.06f, ArrowSize, ArrowSize * ArrowMaxScale);

            Color previous = GUI.color;
            Matrix4x4 previousMatrix = GUI.matrix;
            GUI.color = Color.white;

            // Крутим вокруг центра масс треугольника, а не центра квадрата: тогда маркер
            // вращается на месте и остриё честно показывает направление.
            var pivot = new Vector2(center.x, center.y + markerSize * ArrowCentroidBelowCenter);
            GUIUtility.RotateAroundPivot(angle, pivot);
            GUI.DrawTexture(new Rect(center.x - markerSize * 0.5f, center.y - markerSize * 0.5f,
                markerSize, markerSize), ArrowTexture());
            GUI.matrix = previousMatrix;
            GUI.color = previous;
        }

        /// <summary>Heading angle in degrees: 0 = north (+Z), 90 = east (+X).</summary>
        private float ResolveHeadingAngle(Transform target)
        {
            // North-up map: the marker follows the view camera, so orbiting the camera turns the arrow.
            if (_viewCamera == null || !_viewCamera.isActiveAndEnabled || _viewCamera.targetTexture != null)
            {
                _viewCamera = ResolveViewCamera();
            }

            Transform facing = _viewCamera != null ? _viewCamera.transform : target;
            Vector3 forward = facing.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f)
            {
                forward = target.forward;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 1e-6f) return 0f;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>Find an active scene camera that renders to the screen.</summary>
        private static Camera ResolveViewCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled && main.targetTexture == null) return main;

            Camera[] cameras = FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera candidate = cameras[i];
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                if (candidate.targetTexture != null || candidate.cullingMask == 0) continue;
                return candidate;
            }
            return null;
        }

        /// <summary>
        /// Текстура стрелки: вытянутый треугольник остриём вверх, общий на все слои. Создаётся лениво,
        /// потому что только в OnGUI известно, что карта вообще рисуется.
        /// </summary>
        private static Texture2D ArrowTexture()
        {
            if (_arrow != null) return _arrow;

            const int side = 32;

            // Высота — во всю текстуру, ширина — 44% высоты: остриё читается с первого взгляда,
            // а не сливается с квадратом при повороте.
            const float halfWidth = side * 0.22f;
            // Передняя треть — светлая: на 18 px у самого острия пометка была бы тоньше пикселя.
            const float noseStart = 0.62f;

            var empty = new Color32(0, 0, 0, 0);
            var body = new Color32(226, 54, 44, 255);
            var nose = new Color32(255, 247, 232, 255);
            var contour = new Color32(18, 12, 10, 200);

            _arrow = new Texture2D(side, side, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "WorldMapArrow",
                hideFlags = HideFlags.DontSave,
            };

            var pixels = new Color32[side * side];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = empty;

            // Маска нужна контуру: соседний с треугольником пиксель затемняется.
            var inside = new bool[side * side];
            float centerX = (side - 1) * 0.5f;

            for (int y = 0; y < side; y++)
            {
                // Ширина строки падает от широкого основания к острию: передняя сторона — вверху.
                float t = y / (float)(side - 1);
                float half = halfWidth * (1f - t);
                for (int x = 0; x < side; x++)
                {
                    if (Mathf.Abs(x - centerX) > half) continue;

                    int i = y * side + x;
                    inside[i] = true;
                    // Пометка на передней стороне: светлый нос, по нему видно, куда смотрит игрок.
                    pixels[i] = t >= noseStart ? nose : body;
                }
            }

            for (int y = 1; y < side - 1; y++)
            {
                for (int x = 1; x < side - 1; x++)
                {
                    int i = y * side + x;
                    if (inside[i]) continue;
                    if (!inside[i - 1] && !inside[i + 1] && !inside[i - side] && !inside[i + side]) continue;
                    pixels[i] = contour;
                }
            }

            _arrow.SetPixels32(pixels);
            _arrow.Apply(false, false);
            return _arrow;
        }

        /// <summary>
        /// Выбирает слой, которому нужен пересчёт, и запускает бейк. Сборка идёт тайлами
        /// с бюджетом <see cref="_bakeBudgetMs"/>: замер дал ~1.1 с на 256² целиком, такой рывок недопустим.
        /// </summary>
        private void TryBake()
        {
            // Работа идёт: она сама себя продолжит по await внутри StepBake, терять её не нужно.
            if (_building) return;

            Layer layer = SelectLayer();
            if (layer == null) return;

            // Готовый слой не трогается, пока цель не ушла за упреждающий порог; слой без
            // сборочной текстуры собирается всегда — она создаётся здесь же, в BeginLayer.
            if (!layer.Pending && NeedsRebuild(layer))
            {
                // Область фиксируется на весь бейк: иначе игрок успевает уйти, пересчёт начинается
                // заново, и карта «мигает рывками». Пока Pending, область не пересчитывается вообще.
                BeginLayer(layer, WorldMapBaker.Area.Centered(Position.x, Position.z, WorldSize(layer)));
            }

            if (layer.Pending) StepBake(layer);
        }

        /// <summary>Слой, которым сейчас занят компонент: открытая полная карта важнее миникарты.</summary>
        private Layer SelectLayer() => _fullOpen ? _full : _showMinimap && !_hudHidden ? _mini : null;
        /// <summary>Сторона области слоя в метрах.</summary>
        private float WorldSize(Layer layer) => ReferenceEquals(layer, _full) ? _fullMapWorldSize : _minimapWorldSize;

        /// <summary>Сторона текстуры слоя, ограниченная разумными рамками.</summary>
        private int TextureSize(Layer layer) => Mathf.Clamp(
            ReferenceEquals(layer, _full) ? _fullMapTextureSize : _minimapTextureSize, 2, MaxTextureSide);

        /// <summary>
        /// Пора ли считать слой заново. Порог упреждающий: при <c>_preloadFraction = 0.6</c> сборка
        /// начинается, когда цель прошла 60% пути от центра области к её краю, то есть за 40% половины
        /// стороны до выхода за карту. Пока идёт сборка, видна прежняя готовая текстура,
        /// поэтому упреждение ничего не ломает.
        /// </summary>
        private bool NeedsRebuild(Layer layer)
        {
            if (layer.Build == null || layer.Pixels == null) return true;
            if (layer.Resolution != TextureSize(layer)) return true;

            float step = WorldSize(layer) * 0.5f * Mathf.Clamp01(_preloadFraction);
            Vector3 position = Position;
            return Mathf.Abs(position.x - layer.Center.x) > step || Mathf.Abs(position.z - layer.Center.y) > step;
        }

        /// <summary>Готовит слой к новому бейку: область, буферы, фон и обнулённый счётчик тайлов.</summary>
        private void BeginLayer(Layer layer, in WorldMapBaker.Area area)
        {
            int resolution = TextureSize(layer);
            EnsureLayer(layer, resolution, area);
            layer.TilesDone = 0;
            layer.Roads.Clear();
            layer.Marks.Clear();
            layer.Pending = true;

            // Фон заливается в СБОРОЧНУЮ текстуру: она станет видимой только целиком, поэтому
            // «проявляющегося телевизора» не будет — на экране всё это время прежняя карта.
            Color32 background = WorldMapBaker.WaterColor;
            Color32[] pixels = layer.Pixels;
            for (int i = 0; i < pixels.Length; i++) pixels[i] = background;
            layer.Build.SetPixelData(pixels, 0);
            layer.Build.Apply(false, false);
        }

        /// <summary>Позиция цели, за которой следит карта.</summary>
        private Vector3 Position => ResolveTarget().position;

        /// <summary>Map target: bootstrap streaming target (the player) first, then explicit reference, then self.</summary>
        private Transform ResolveTarget()
        {
            // The streaming target is the real player; the overlay's own reference may still point at
            // the disabled debug FlyCamera from an older scene setup.
            if (_bootstrap != null && _bootstrap.Target != null) return _bootstrap.Target;
            if (_target != null) return _target;
            return transform;
        }

        /// <summary>Число тайлов по стороне текстуры.</summary>
        private static int TilesPerSide(int resolution) =>
            Mathf.CeilToInt(resolution / (float)WorldMapBaker.TileSize);

        /// <summary>Полное число тайлов слоя: последний неполный тайл тоже считается.</summary>
        private static int TilesTotal(int resolution)
        {
            int side = TilesPerSide(resolution);
            return side * side;
        }

        /// <summary>
        /// Считает слой до конца: main thread снимает входные данные, фон считает тайлы до
        /// <see cref="_bakeBudgetMs"/>, main thread заливает их по областям. Цикл вместо «шаг на Update»
        /// намеренно: продолжение после await приходит уже после следующего Update, и флаг «идёт работа»
        /// съедал бы кадр на каждый тайл. Ожидание внутри цикла отдаёт кадр планировщику, работа — нет.
        /// </summary>
        private async void StepBake(Layer layer)
        {
            _building = true;

            try
            {
                int resolution = layer.Resolution;
                int tilesPerSide = TilesPerSide(resolution);
                int total = tilesPerSide * tilesPerSide;
                int tileSize = WorldMapBaker.TileSize;

                ITerrainSampler terrain = _bootstrap.HeightField;
                float heightScale = _worldConfig.HeightScale;
                Color32 background = WorldMapBaker.WaterColor;
                Color32[] pixels = layer.Pixels;
                WorldMapBaker.Area area = layer.Area;
                List<Color32[]> buffers = layer.TileBuffers;

                // Снимки слоя делаются ровно один раз, на первом тайле его бейка: дороги — в main thread
                // (RoadNetwork без потоковой защиты), POI — уже в фоне, POIManager потокобезопасен.
                if (layer.TilesDone == 0)
                {
                    if (_drawRoads) SnapshotRoads(layer);
                    EnsureBiomeColors();
                }

                POIManager poi = layer.TilesDone == 0 && _drawPois ? _bootstrap.PoiManager : null;
                int chunkSize = _worldConfig.ChunkSize;
                Color32[] biomeColors = _biomeColors;

                while (layer.Pending)
                {
                    int applied = 0;

                    await Awaitable.BackgroundThreadAsync();

                    if (poi != null) SnapshotPois(poi, area, chunkSize, layer);
                    poi = null;

                    // Бюджет — время, а не строки: прервать фон нельзя, поэтому проверка идёт
                    // ПЕРЕД следующим тайлом, как и написано в FrameBudget. Первый тайл считается
                    // всегда (applied == 0): иначе при недостижимом бюджете цикл не двигался бы.
                    var budget = new FrameBudget(_bakeBudgetMs);
                    while (layer.TilesDone + applied < total && (applied == 0 || budget.HasTimeLeft()))
                    {
                        int index = layer.TilesDone + applied;
                        int tileX = index % tilesPerSide;
                        int tileY = index / tilesPerSide;
                        Color32[] buffer = RentTileBuffer(buffers, applied);

                        if (!WorldMapBaker.BakeTerrainTile(terrain, area, resolution, biomeColors, heightScale,
                                background, tileX, tileY, tileSize, buffer))
                        {
                            layer.Pending = false;
                            break;
                        }

                        applied++;
                    }

                    await Awaitable.MainThreadAsync();

                    using (ApplyMarker.Auto())
                    {
                        for (int i = 0; i < applied; i++)
                        {
                            int index = layer.TilesDone + i;
                            ApplyTile(layer, index % tilesPerSide, index / tilesPerSide, buffers[i]);
                        }

                        // Apply ОДИН раз на кадр, а не на тайл: он загружает текстуру целиком,
                        // и вызов внутри ApplyTile умножал бы стоимость кадра на число тайлов.
                        // Сборочная текстура не видна до подмены, поэтому запаздывание безопасно.
                        layer.Build.Apply(false, false);
                    }

                    layer.TilesDone += applied;

                    if (!layer.Pending || layer.TilesDone < total) continue;

                    // Последний тайл слоя: дороги и площадки поверх готового рельефа, один раз.
                    using (OverlaysMarker.Auto())
                    {
                        WorldMapBaker.BakeOverlays(area, resolution,
                            _drawRoads ? layer.Roads : null, _drawPois ? layer.Marks : null, pixels);
                    }

                    layer.Build.SetPixelData(pixels, 0);
                    layer.Build.Apply(false, false);

                    // Подмена целиком: на экране оказывается только полностью готовая карта,
                    // «проявляющихся» тайлов не видно. Старая текстура освобождается.
                    Texture2D previous = layer.Texture;
                    layer.Texture = layer.Build;
                    layer.Build = previous;
                    layer.DisplayArea = layer.Area;
                    layer.Ready = true;

                    layer.Pending = false;
                    _bakeCount++;
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                layer.Pending = false;
            }
            finally
            {
                _building = false;
            }
        }

        /// <summary>Буфер тайла по индексу: список растёт по факту, а не на весь слой заранее.</summary>
        private static Color32[] RentTileBuffer(List<Color32[]> buffers, int index)
        {
            while (buffers.Count <= index)
            {
                buffers.Add(new Color32[WorldMapBaker.TileSize * WorldMapBaker.TileSize]);
            }

            return buffers[index];
        }

        /// <summary>
        /// Заливает посчитанный тайл в текстуру по его области и в общий буфер слоя: последний
        /// нужен финальному проходу оверлеев, иначе он затёр бы рельеф фоном. Последний столбец
        /// и строка переупаковываются: SetPixels32 читает blockWidth пикселей на строку.
        /// Apply здесь НЕ вызывается: он загружает текстуру целиком, и вызов на каждый тайл
        /// превращал бы бюджет кадра в произведение числа тайлов на размер текстуры.
        /// </summary>
        private static void ApplyTile(Layer layer, int tileX, int tileY, Color32[] buffer)
        {
            const int tileSize = WorldMapBaker.TileSize;
            int originX = tileX * tileSize;
            int originY = tileY * tileSize;
            int width = Mathf.Min(tileSize, layer.Resolution - originX);
            int height = Mathf.Min(tileSize, layer.Resolution - originY);
            if (width < 1 || height < 1) return;

            Color32[] pixels = layer.Pixels;
            for (int y = 0; y < height; y++)
            {
                Array.Copy(buffer, y * tileSize, pixels, (originY + y) * layer.Resolution + originX, width);
            }

            if (width == tileSize && height == tileSize)
            {
                layer.Build.SetPixels32(originX, originY, tileSize, tileSize, buffer);
            }
            else
            {
                int cells = tileSize * tileSize;
                if (layer.Repack == null || layer.Repack.Length < cells) layer.Repack = new Color32[cells];
                for (int y = 0; y < height; y++)
                {
                    Array.Copy(buffer, y * tileSize, layer.Repack, y * width, width);
                }

                layer.Build.SetPixels32(originX, originY, width, height, layer.Repack);
            }
        }

        /// <summary>
        /// Готовит обе текстуры слоя под нужное разрешение: показываемую и сборочную. Пересоздаются
        /// только при смене разрешения; при обычном пересчёте обе живут, и подмена идёт ссылками.
        /// </summary>
        private static void EnsureLayer(Layer layer, int resolution, in WorldMapBaker.Area area)
        {
            if (layer.Texture == null || layer.Build == null || layer.Texture.width != resolution
                || layer.Build.width != resolution)
            {
                if (layer.Build != null) Destroy(layer.Build);
                if (layer.Texture != null) Destroy(layer.Texture);

                layer.Texture = NewMapTexture(resolution);
                layer.Build = NewMapTexture(resolution);
                // Обе текстуры пустые: до конца первого бейка слоя показывается заглушка загрузки.
                layer.Ready = false;
            }

            int cells = resolution * resolution;
            if (layer.Pixels == null || layer.Pixels.Length != cells) layer.Pixels = new Color32[cells];

            layer.Area = area;
            if (!layer.Ready) layer.DisplayArea = area;
            layer.Resolution = resolution;
            layer.Center = new Vector2(area.MinX + area.Size * 0.5f, area.MinZ + area.Size * 0.5f);
        }

        /// <summary>Новая текстура карты нужного разрешения с настройками слоя.</summary>
        private static Texture2D NewMapTexture(int resolution) =>
            new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                // Билинейная фильтрация: 15.6 м на пиксель большой карты при Point выглядят блочно.
                filterMode = FilterMode.Bilinear,
                name = "WorldMap",
            };

        /// <summary>
        /// Копирует дороги слоя в плоский список: фон читать RoadNetwork не имеет права.
        /// Где планировщик уже посчитал путь — рисуется трасса A*, иначе одно прямое ребро.
        /// Прореживание обязательно: после сглаживания шаг точек ~0.25 м, это 62 отрезка на пиксель.
        /// </summary>
        private void SnapshotRoads(Layer layer)
        {
            using (SnapshotRoadsMarker.Auto())
            {
                layer.Roads.Clear();
                RoadNetwork network = _bootstrap.RoadNetwork;
                if (network == null) return;

                RoadPathPlanner planner = _bootstrap.PathPlanner;
                float minStep = Mathf.Max(1f, layer.Area.Size / layer.Resolution * 0.5f);
                float minStepSqr = minStep * minStep;

                IReadOnlyList<RoadEdge> edges = network.Edges;
                for (int i = 0; i < edges.Count; i++)
                {
                    RoadEdge edge = edges[i];
                    if (!network.TryGetPoint(edge.AId, out Vector3 a)) continue;
                    if (!network.TryGetPoint(edge.BId, out Vector3 b)) continue;

                    if (planner != null && planner.TryGetPath(edge.MinId, edge.MaxId, out RoadPath path) && path.IsValid)
                    {
                        AppendPath(layer.Roads, path.Points, a, b, minStepSqr);
                        continue;
                    }

                    layer.Roads.Add(new WorldMapBaker.RoadLine { Ax = a.x, Az = a.z, Bx = b.x, Bz = b.z });
                }
            }
        }

        /// <summary>Раскладывает точки трассы на последовательные отрезки, выбрасывая слишком близкие.</summary>
        private static void AppendPath(List<WorldMapBaker.RoadLine> into, List<Vector3> points,
            Vector3 start, Vector3 end, float minStepSqr)
        {
            if (points == null || points.Count == 0)
            {
                into.Add(new WorldMapBaker.RoadLine { Ax = start.x, Az = start.z, Bx = end.x, Bz = end.z });
                return;
            }

            float previousX = start.x;
            float previousZ = start.z;

            for (int i = 0; i < points.Count; i++)
            {
                Vector3 point = points[i];
                float dx = point.x - previousX;
                float dz = point.z - previousZ;
                if (dx * dx + dz * dz < minStepSqr) continue;

                into.Add(new WorldMapBaker.RoadLine { Ax = previousX, Az = previousZ, Bx = point.x, Bz = point.z });
                previousX = point.x;
                previousZ = point.z;
            }

            into.Add(new WorldMapBaker.RoadLine { Ax = previousX, Az = previousZ, Bx = end.x, Bz = end.z });
        }

        /// <summary>
        /// Собирает площадки POI слоя. Вызывается из ФОНОВОГО потока на первом тайле бейка:
        /// POIManager держит кэш клеток и карту окна в [ThreadStatic] и потокобезопасен,
        /// а сбор из main thread стоил бы 169 мс на большой карте. Счётчики ниже фиксируют
        /// и поток, и число сборов — это доказательство чек-листа M8, а не комментарий.
        /// </summary>
        private void SnapshotPois(POIManager poi, in WorldMapBaker.Area area, int chunkSize, Layer layer)
        {
            using (SnapshotPoisMarker.Auto())
            {
                _poiSnapshotCount++;
                if (Thread.CurrentThread.ManagedThreadId == MainThreadId) _poiSnapshotOnMainThread++;

                layer.PoiScratch.Clear();

                ChunkCoord center = ChunkCoord.FromWorld(
                    area.MinX + area.Size * 0.5f, area.MinZ + area.Size * 0.5f, chunkSize);
                int radius = Mathf.CeilToInt(area.Size / (2f * chunkSize)) + 1;

                poi.CollectPOIs(center, radius, layer.PoiScratch);

                float minX = area.MinX;
                float maxX = area.MinX + area.Size;
                float minZ = area.MinZ;
                float maxZ = area.MinZ + area.Size;

                for (int i = 0; i < layer.PoiScratch.Count; i++)
                {
                    POI candidate = layer.PoiScratch[i];
                    if (candidate.Position.x < minX || candidate.Position.x > maxX) continue;
                    if (candidate.Position.z < minZ || candidate.Position.z > maxZ) continue;

                    layer.Marks.Add(new WorldMapBaker.PoiMark
                    {
                        X = candidate.Position.x,
                        Z = candidate.Position.z,
                        HalfWidth = candidate.HalfWidth,
                        HalfHeight = candidate.HalfHeight,
                    });
                }
            }
        }

        /// <summary>Снимает цвета земли биомов в main thread: чтение ассетов из фона недопустимо.</summary>
        private void EnsureBiomeColors()
        {
            BiomeConfig[] biomes = _worldConfig.BiomeConfigs;
            int count = biomes != null ? biomes.Length : 0;
            if (_biomeColors != null && _biomeColors.Length == count) return;

            _biomeColors = new Color32[count];
            for (int i = 0; i < count; i++)
            {
                _biomeColors[i] = biomes[i] != null ? (Color32)biomes[i].VertexColorGround : WorldMapBaker.FallbackGround;
            }
        }
    }
}
