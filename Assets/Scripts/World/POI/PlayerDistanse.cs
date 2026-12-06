using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Включает и выключает два набора объектов по удалённости от игрока:
    /// крупные — на дальней дистанции, мелочи — только вблизи.
    /// Дистанция проверяется по интервалу, а SetActive вызывается только при смене состояния.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerDistanse : MonoBehaviour
    {
        [Header("Крупные объекты")]
        [Tooltip("Максимальная дистанция видимости крупных объектов, метры. 0 — группа выключена")]
        [SerializeField] private float _farDistance = 300f;

        [Tooltip("Крупные объекты: видны вплоть до этой дистанции от игрока")]
        [SerializeField] private List<GameObject> _farTargets = new List<GameObject>();

        [Header("Мелкие объекты")]
        [Tooltip("Радиус включения мелочей, метры. 0 — группа выключена")]
        [SerializeField] private float _nearDistance = 100f;

        [Tooltip("Мелочи: включаются только вблизи. Объекты, уже присутствующие в списке крупных, " +
                 "сюда не применяются — ими управляет крупная группа")]
        [SerializeField] private List<GameObject> _nearTargets = new List<GameObject>();

        [Header("Проверка")]
        [Tooltip("Интервал проверки дистанции, секунды; 0 — каждый кадр")]
        [SerializeField] private float _checkInterval = 0.5f;

        [Tooltip("Transform игрока; если пусто, ищется объект с именем Player")]
        [SerializeField] private Transform _player;

        private Group _far;
        private Group _near;
        private float _nextCheckTime;
        private bool _warnedMissingPlayer;

        /// <summary>Список объектов и последнее применённое к нему состояние.</summary>
        private struct Group
        {
            public List<GameObject> Targets;
            public bool Applied;
            public bool Active;
        }

        private void Awake()
        {
            // Страховка от null в сериализованных полях.
            if (_farTargets == null) _farTargets = new List<GameObject>();
            if (_nearTargets == null) _nearTargets = new List<GameObject>();

            _far.Targets = _farTargets;

            // Исключаем из мелочей всё, что уже есть в списке крупных.
            // Иначе объект, попавший в оба списка, в средней зоне между nearDistance
            // и farDistance выключится мелочами, а крупная группа не включит его обратно
            // из-за раннего выхода Applied && Active == shouldBeActive.
            // Такой объект должен управляться только крупной группой (больший радиус).
            _near.Targets = new List<GameObject>(_nearTargets.Count);
            for (int i = 0; i < _nearTargets.Count; i++)
            {
                GameObject go = _nearTargets[i];
                if (go != null && !_farTargets.Contains(go))
                    _near.Targets.Add(go);
            }

            ResolvePlayer();
        }

        private void Start()
        {
            // Start, а не Awake: к этому моменту другие системы уже выставили состояния объектов.
            ResolvePlayer();
            CheckDistance();
        }

        private void Update()
        {
            if (_checkInterval > 0f && Time.unscaledTime < _nextCheckTime) return;

            _nextCheckTime = Time.unscaledTime + _checkInterval;
            CheckDistance();
        }

        /// <summary>Сверяет удалённость игрока и переключает наборы, только если их состояние изменилось.</summary>
        private void CheckDistance()
        {
            if (_player == null)
            {
                ResolvePlayer();
                if (_player == null) return;
            }

            // Сравнение по квадрату дистанции: корень на каждой проверке не нужен,
            // знак разности он не меняет. Высота не учитывается, как и раньше.
            float dx = _player.position.x - transform.position.x;
            float dz = _player.position.z - transform.position.z;
            float distanceSqr = dx * dx + dz * dz;

            float farDistance = _farDistance;
            float nearDistance = _nearDistance;

            // Радиус <= 0 означает «группа не настроена» и не должен обнулять вторую:
            // в префабах дальний список часто пуст, и ноль там — нормальное значение.
            // Ограничиваем мелочи дальним радиусом только когда дальняя группа реально включена.
            if (farDistance > 0f && nearDistance > farDistance) nearDistance = farDistance;

            bool nearActive = nearDistance > 0f && distanceSqr <= nearDistance * nearDistance;
            bool farActive = farDistance > 0f && distanceSqr <= farDistance * farDistance;

            // Порядок «сначала мелочи, потом крупные» — на случай, если дубликат всё же
            // просочился в списки мимо Awake: последним применяется больший радиус.
            ApplyGroup(ref _near, nearActive);
            ApplyGroup(ref _far, farActive);
        }

        /// <summary>Переключает набор, если его состояние отличается от нужного; иначе не трогает объекты.</summary>
        private static void ApplyGroup(ref Group group, bool shouldBeActive)
        {
            if (group.Applied && group.Active == shouldBeActive) return;

            group.Applied = true;
            group.Active = shouldBeActive;

            List<GameObject> targets = group.Targets;
            if (targets == null) return;

            // Идём с конца: можно безопасно удалять элементы во время обхода.
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                GameObject target = targets[i];

                // Уничтоженные объекты остаются в списке со «мёртвой» ссылкой.
                // Вычищаем их сразу, чтобы список не зарастал со временем.
                if (target == null)
                {
                    targets.RemoveAt(i);
                    continue;
                }

                if (target.activeSelf == shouldBeActive) continue;

                target.SetActive(shouldBeActive);
            }
        }

        /// <summary>Кэширует игрока один раз; Object.Find в каждом экземпляре был бы лишней работой.</summary>
        private void ResolvePlayer()
        {
            if (_player != null) return;

            // GameObject.Find, а НЕ FindWithTag("Player"): тег Player не объявлен в TagManager,
            // а FindWithTag на необъявленном теге кидает UnityException, и Update перестаёт работать.
            // Имя объекта в проекте — Player (Assets/Player.prefab).
            GameObject found = GameObject.Find("Player");

            if (found == null)
            {
                // Игрок может появиться позже (загрузка сцены), поэтому поиск повторяется,
                // а предупреждение выводится один раз, чтобы не засорять консоль.
                if (!_warnedMissingPlayer)
                {
                    _warnedMissingPlayer = true;
                    Debug.LogWarning("[PlayerDistanse] Объект Player не найден: переключение объектов не работает.", this);
                }

                return;
            }

            _player = found.transform;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (_checkInterval < 0f) _checkInterval = 0f;

            if (_farTargets == null || _nearTargets == null) return;

            if (_farDistance > 0f && _nearDistance > _farDistance)
            {
                Debug.LogWarning(
                    $"[PlayerDistanse] {name}: _nearDistance ({_nearDistance}) больше _farDistance ({_farDistance}). " +
                    "Мелочи будут ограничены дальним радиусом.", this);
            }

            for (int i = 0; i < _nearTargets.Count; i++)
            {
                GameObject go = _nearTargets[i];
                if (go == null) continue;

                if (_farTargets.Contains(go))
                {
                    Debug.LogWarning(
                        $"[PlayerDistanse] {name}: '{go.name}' присутствует и в крупных, и в мелких. " +
                        "Из мелких он будет исключён — состоянием управляет крупная группа.", this);
                }
            }
        }
#endif
    }
}