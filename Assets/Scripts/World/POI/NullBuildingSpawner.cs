using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>Заглушка спавнера: ставит маркер-куб по размеру площадки вместо реального здания.</summary>
    public class NullBuildingSpawner : BuildingSpawner
    {
        [Tooltip("Конфиг POI, из него берётся префаб маркера")]
        [SerializeField] private POIConfig _poiConfig;
        [Tooltip("Сколько маркеров сейчас в сцене, для HUD")]
        [SerializeField] private int _markerCount;

        // Маркеры хранятся по идентификатору POI: выгрузка чанка приходит с готовым POI,
        // и без словаря Despawn пришлось бы искать объект по имени.
        private readonly Dictionary<long, GameObject> _markers = new Dictionary<long, GameObject>();
        private readonly List<long> _releaseBuffer = new List<long>();

        /// <summary>Число поставленных маркеров, для HUD.</summary>
        public int MarkerCount => _markerCount;

        /// <summary>Ставит маркер-куб, отмасштабированный под размер площадки.</summary>
        public override void Spawn(POI poi, BuildingConfig config, Transform parent)
        {
            if (_poiConfig == null || _poiConfig.MarkerPrefab == null) return;
            if (_markers.ContainsKey(poi.Id)) return;

            // Маркер — дочерний объект чанка: он пулится вместе с ним, а не живёт сам по себе.
            Vector3 position = poi.Position;
            Vector3 local = parent != null ? parent.InverseTransformPoint(position) : position;
            GameObject marker = Instantiate(_poiConfig.MarkerPrefab, parent);
            marker.transform.localPosition = local;
            marker.transform.localRotation = Quaternion.Euler(0f, poi.RotationY, 0f);
            marker.transform.localScale = new Vector3(poi.PlatformSize.x, 1f, poi.PlatformSize.y);

            _markers[poi.Id] = marker;
            _markerCount = _markers.Count;
        }

        /// <summary>Убирает маркер с площадки POI.</summary>
        public override void Despawn(POI poi)
        {
            if (!_markers.TryGetValue(poi.Id, out GameObject marker)) return;

            _markers.Remove(poi.Id);
            _markerCount = _markers.Count;
            if (marker == null) return;

            // Гашение до Destroy обязательно: уничтожение отложено до конца кадра, а чанк
            // возвращается в пул и может быть выдан заново в этом же кадре — старый маркер
            // мелькнул бы на новом месте. Деактивация убирает его из отрисовки немедленно.
            marker.SetActive(false);

            // Уничтожение отложенное: чанк выгружается в том же кадре, а DestroyImmediate
            // внутри обхода чанков ломал бы иерархию под ногами у вызывающего.
            if (Application.isPlaying) Destroy(marker);
            else DestroyImmediate(marker);
        }

        /// <summary>Убирает все маркеры: пересборка мира не должна оставлять их в сцене.</summary>
        public override void DespawnAll()
        {
            _releaseBuffer.Clear();
            foreach (KeyValuePair<long, GameObject> pair in _markers) _releaseBuffer.Add(pair.Key);
            for (int i = 0; i < _releaseBuffer.Count; i++)
            {
                if (!_markers.TryGetValue(_releaseBuffer[i], out GameObject marker)) continue;
                _markers.Remove(_releaseBuffer[i]);
                if (marker == null) continue;
                marker.SetActive(false);
                if (Application.isPlaying) Destroy(marker);
                else DestroyImmediate(marker);
            }

            _releaseBuffer.Clear();
            _markers.Clear();
            _markerCount = 0;
        }

        /// <summary>
        /// Снимает маркеры при уничтожении спавнера. Без этого они остались бы дочерними
        /// к объектам чанков, которые живут в пуле: чанк переиспользовали бы под другую
        /// координату, и маркер прошлого POI оказался бы в новом месте.
        /// </summary>
        private void OnDestroy() => DespawnAll();
    }
}
