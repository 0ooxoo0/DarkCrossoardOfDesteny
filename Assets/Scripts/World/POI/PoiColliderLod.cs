using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Дистанционная активация коллайдеров POI-активности.
    ///
    /// У кладбища сотни коллайдеров; держать их все включёнными, когда игрок
    /// в другом конце карты, бессмысленно. Компонент выключает только те
    /// коллайдеры, которые далеко от игрока, с гистерезисом и запасом:
    /// ближние коллайдеры не трогаются, а выключенный на расстоянии 60 м
    /// коллайдер не окажется под ногами за один интервал обновления.
    ///
    /// Компонент вешается на корень активности рядом с PoiActivitySurface.
    /// В редакторе (вне Play Mode) он ничего не делает: валидатор видит все
    /// коллайдеры включёнными.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PoiColliderLod : MonoBehaviour
    {
        [Header("Дистанция активации")]
        [Tooltip("Ближе этого расстояния коллайдер включается.")]
        [SerializeField, Min(1f)] private float enableRadius = 45f;
        [Tooltip("Дальше этого расстояния коллайдер выключается. Должно быть больше enableRadius.")]
        [SerializeField, Min(1f)] private float disableRadius = 60f;
        [Tooltip("Интервал обновления, секунды.")]
        [SerializeField, Min(0.05f)] private float updateInterval = 0.25f;
        [Tooltip("Запас вокруг габаритов коллайдера: внутри него коллайдер всегда включён.")]
        [SerializeField, Min(0f)] private float keepMargin = 2f;

        private Collider[] _colliders;
        private Transform _player;
        private float _nextUpdate;
        private float _nextPlayerSearch;

        /// <summary>Тестовый вход: назначить игрока вручную.</summary>
        public void SetPlayer(Transform player)
        {
            _player = player;
            _nextPlayerSearch = 0f;
        }

        /// <summary>Немедленно пересчитать ближние/дальние коллайдеры. Нужно телепорту/респавну.</summary>
        public void RefreshNow()
        {
            // В EditMode тестовый Teleport не должен трогать LOD-компоненты
            // открытой сцены: иначе тестовый объект на 50 км выключит коллайдеры.
            if (!Application.isPlaying) return;

            CacheColliders();
            FindPlayer();
            UpdateColliders(true);
        }

        /// <summary>Телепорт мог перенести игрока через полкарты: обновить все активности сразу.</summary>
        public static void RefreshAll()
        {
            var lods = Object.FindObjectsByType<PoiColliderLod>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lods.Length; i++)
            {
                if (lods[i] != null) lods[i].RefreshNow();
            }
        }

        /// <summary>
        /// Пересобрать список коллайдеров. Нужно editor-инструменту: компонент
        /// добавляется после генерации коллайдеров, и кэш должен быть свежим.
        /// </summary>
        public void RefreshColliders()
        {
            _colliders = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < _colliders.Length; i++)
            {
                var collider = _colliders[i];
                if (collider == null) continue;
                collider.enabled = true;
            }
            _nextUpdate = 0f;
        }

        private void Awake()
        {
            CacheColliders();
        }

        private void OnEnable()
        {
            CacheColliders();
            SetAllEnabled(true);
            _nextUpdate = 0f;
        }

        private void Start()
        {
            FindPlayer();
            UpdateColliders(true);
        }

        private void Update()
        {
            if (_colliders == null || _colliders.Length == 0) return;
            if (Time.unscaledTime < _nextUpdate) return;
            _nextUpdate = Time.unscaledTime + Mathf.Max(0.05f, updateInterval);

            if (_player == null && Time.unscaledTime >= _nextPlayerSearch)
            {
                _nextPlayerSearch = Time.unscaledTime + 1f;
                FindPlayer();
            }

            UpdateColliders(false);
        }

        private void OnDisable()
        {
            // Активность выгружают/выключают — вернуть коллайдеры в исходное
            // состояние, чтобы при повторном включении физика была целой.
            SetAllEnabled(true);
        }

        private void CacheColliders()
        {
            if (_colliders != null) return;
            RefreshColliders();
        }

        private void FindPlayer()
        {
            // В проекте персонаж — Rigidbody без CharacterController. Ищем именно
            // объект с тегом Player: Camera.main может быть FlyCamera/орбитой и
            // находиться в другом месте, из-за чего LOD выключал коллайдеры рядом
            // с игроком. Если игрока ещё нет на сцене — остаёмся null и повторим
            // поиск из Update; коллайдеры при этом остаются включёнными.
            var tagged = GameObject.FindGameObjectWithTag("Player");
            if (tagged != null)
            {
                _player = tagged.transform;
                return;
            }

            _player = null;
        }

        private void UpdateColliders(bool force)
        {
            if (_colliders == null) return;
            if (_player == null)
            {
                if (force) SetAllEnabled(true);
                return;
            }

            float enableSqr = enableRadius * enableRadius;
            float disable = Mathf.Max(enableRadius + 0.1f, disableRadius);
            float disableSqr = disable * disable;
            float keepSqr = keepMargin * keepMargin;
            Vector3 playerPosition = _player.position;

            for (int i = 0; i < _colliders.Length; i++)
            {
                var collider = _colliders[i];
                if (collider == null || !collider.gameObject.activeInHierarchy) continue;

                // Bounds читаем живьём: активность инстанцируется в (0,0,0),
                // получает мировую позицию позже, и закэшированные в Awake bounds
                // остались бы в старом месте — LOD выключил бы все коллайдеры.
                float sqr = collider.bounds.SqrDistance(playerPosition);
                if (sqr <= keepSqr)
                {
                    if (!collider.enabled) collider.enabled = true;
                    continue;
                }

                if (collider.enabled)
                {
                    if (sqr > disableSqr) collider.enabled = false;
                }
                else if (sqr < enableSqr)
                {
                    collider.enabled = true;
                }
            }
        }

        private void SetAllEnabled(bool enabled)
        {
            if (_colliders == null) return;
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] != null) _colliders[i].enabled = enabled;
            }
        }
    }
}
