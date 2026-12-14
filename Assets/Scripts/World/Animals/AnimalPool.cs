using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Пул объектов животных: выдаёт выключенные экземпляры префаба и забирает их обратно.
    /// Компоненты животного (Animator, AnimalAI, коллайдер) не трогаются: всю работу делает
    /// включение и выключение объекта, а Destroy случается только при переполнении пула.
    /// </summary>
    public class AnimalPool
    {
        private readonly Stack<GameObject> _free = new Stack<GameObject>();
        private readonly int _capacity;

        private Transform _root;
        private int _created;
        private int _destroyed;

        /// <summary>Создаёт пул с пределом накопления свободных объектов.</summary>
        public AnimalPool(int capacity) => _capacity = capacity > 0 ? capacity : 1;

        /// <summary>Сколько объектов лежит в пуле свободными.</summary>
        public int CountInPool => _free.Count;
        /// <summary>Сколько объектов создано за время работы пула.</summary>
        public int CreatedCount => _created;
        /// <summary>Сколько объектов уничтожено при переполнении пула.</summary>
        public int DestroyedCount => _destroyed;

        /// <summary>Задаёт родителя свободных объектов: он же держит иерархию сцены в порядке.</summary>
        public void SetRoot(Transform root) => _root = root;

        /// <summary>Выдаёт экземпляр префаба в заданной точке, создавая его только при пустом пуле.</summary>
        public GameObject Get(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));

            GameObject instance = _free.Count > 0
                ? _free.Pop()
                : Create(prefab, position, rotation);

            // Позиция и поворот задаются при каждой выдаче: в пуле объект мог лежать где угодно.
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.SetActive(true);
            return instance;
        }

        /// <summary>
        /// Забирает объект обратно, выключая его. При переполнении уничтожает: лимит считается
        /// по зоне спавна, а держать лишние Animator и SkinnedMeshRenderer «на будущее» дороже,
        /// чем создать объект заново.
        /// </summary>
        public void Return(GameObject instance)
        {
            if (instance == null) return;
            instance.SetActive(false);

            if (_free.Count >= _capacity)
            {
                // Destroy в режиме редактора не работает: EditMode-тесты переполняют пул законно.
                if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
                else UnityEngine.Object.DestroyImmediate(instance);

                _destroyed++;
                return;
            }

            instance.transform.SetParent(_root, false);
            _free.Push(instance);
        }

        private GameObject Create(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            // Создаём сразу в точке спавна и выключенным: активный префаб в (0,0,0)
            // на кадр пересекается с игроком и другими животными, и Rigidbody
            // выталкивает всех вверх — «телепорт высоко и падение».
            GameObject instance = UnityEngine.Object.Instantiate(prefab, position, rotation, _root);
            instance.name = prefab.name;
            instance.SetActive(false);
            _created++;
            return instance;
        }
    }
}
