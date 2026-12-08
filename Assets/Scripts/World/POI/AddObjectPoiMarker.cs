using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    public class AddObjectPoiMarker : MonoBehaviour
    {
        public List<GameObject> Castle;
        private int i = 0;

        [Header("РџСЂРµРїСЏС‚СЃС‚РІРёРµ РїРѕСЃС‚СЂРѕР№РєРё")]
        [Tooltip("Р”РѕР»СЏ РіР°Р±Р°СЂРёС‚РѕРІ РїРѕСЃС‚СЂРѕР№РєРё, РєРѕС‚РѕСЂР°СЏ Р±Р»РѕРєРёСЂСѓРµС‚ РґРІРёР¶РµРЅРёРµ. 1 вЂ” РІРµСЃСЊ AABB.")]
        [SerializeField, Range(0.1f, 1f)] private float obstacleFill = 0.9f;
        [Tooltip("Р—Р°РїР°СЃ РІРѕРєСЂСѓРі РіР°Р±Р°СЂРёС‚РѕРІ, РјРµС‚СЂС‹.")]
        [SerializeField, Min(0f)] private float obstaclePadding = 0.3f;
        [Tooltip("РњР°РєСЃРёРјР°Р»СЊРЅС‹Р№ РіРѕСЂРёР·РѕРЅС‚Р°Р»СЊРЅС‹Р№ СЂР°Р·РјРµСЂ РѕРґРЅРѕР№ РєРѕСЂРѕР±РєРё, РјРµС‚СЂС‹. РљСЂСѓРїРЅР°СЏ РіСЂСѓРїРїР° РґСЂРѕР±РёС‚СЃСЏ РЅР° С‡Р°СЃС‚Рё.")]
        [SerializeField, Min(1f)] private float maxObstacleExtent = 30f;
        [Tooltip("РњРёРЅРёРјР°Р»СЊРЅР°СЏ РІС‹СЃРѕС‚Р° РїСЂРµРїСЏС‚СЃС‚РІРёСЏ, РјРµС‚СЂС‹. РџР»РѕСЃРєРёРµ РєРѕРІСЂС‹, Р·РµРјР»СЏ Рё РґРµРєР°Р»Рё РЅРµ Р±Р»РѕРєРёСЂСѓСЋС‚.")]
        [SerializeField, Min(0f)] private float minObstacleHeight = 0.2f;

        /// <summary>РћРіСЂР°РЅРёС‡РµРЅРёРµ РіР»СѓР±РёРЅС‹ РґСЂРѕР±Р»РµРЅРёСЏ: Р·Р°С‰РёС‚Р° РѕС‚ РїР°С‚РѕР»РѕРіРёС‡РµСЃРєРёС… РёРµСЂР°СЂС…РёР№.</summary>
        private const int MaxDecompositionDepth = 12;

        void Start()
        {
            switch (transform.lossyScale.x)
            {
                case <=8:
                    i = 0;
                    break;

                case 12:
                    i = 1;
                    break;

                case 20:
                    i = 2;
                    break;

                case >20:
                    i = 3;
                    break;

                    default: break;
            }


            GameObject obj = Instantiate(Castle[i]);
            obj.transform.position = this.transform.position;
            obj.transform.rotation = this.transform.rotation;
            RegisterObstacle(obj);
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Р РµРіРёСЃС‚СЂРёСЂСѓРµС‚ РіР°Р±Р°СЂРёС‚С‹ РїРѕСЃС‚СЂРѕР№РєРё РєР°Рє СЃС‚Р°С‚РёС‡РµСЃРєРѕРµ РїСЂРµРїСЏС‚СЃС‚РІРёРµ. РљРѕР»Р»Р°Р№РґРµСЂС‹ РЅРµ РЅСѓР¶РЅС‹:
        /// РєР°СЂС‚Р° РїРѕР»СѓС‡Р°РµС‚ РїРѕРІС‘СЂРЅСѓС‚С‹Рµ РєРѕСЂРѕР±РєРё, Р° РґРІРёР¶РµРЅРёРµ РїСЂРѕРІРµСЂСЏРµС‚ РёС… Р°РЅР°Р»РёС‚РёС‡РµСЃРєРё.
        /// </summary>
        private void RegisterObstacle(GameObject building)
        {
            StaticObstacleMap map = StaticObstacleMap.Shared;
            System.Func<float, float, float> sampleHeight = null;
            WorldBootstrap bootstrap = WorldBootstrap.Active;
            if (bootstrap != null && bootstrap.HeightField != null)
            {
                HeightField hf = bootstrap.HeightField;
                sampleHeight = (x, z) => hf.SampleHeightBilinear(x, z);
            }

            int owner = RegisterBuildingObstacles(map, building, obstacleFill, obstaclePadding,
                maxObstacleExtent, minObstacleHeight, sampleHeight);
            if (owner <= 0) return;

            StaticObstacleLifetime lifetime = building.AddComponent<StaticObstacleLifetime>();
            lifetime.Bind(map, owner);
        }

        /// <summary>
        /// Р Р°СЃРєР»Р°РґС‹РІР°РµС‚ РіР°Р±Р°СЂРёС‚С‹ РїРѕСЃС‚СЂРѕР№РєРё РІ РїСЂРµРїСЏС‚СЃС‚РІРёСЏ. Р•СЃР»Рё РіСЂСѓРїРїР° С†РµР»РёРєРѕРј Р±РѕР»СЊС€Рµ
        /// <paramref name="maxExtent"/> (РґРµСЂРµРІРЅСЏ СЃ РґРµСЃСЏС‚РєР°РјРё РґРѕРјРѕРІ), РѕРЅР° РґСЂРѕР±РёС‚СЃСЏ РїРѕ РґРµС‚СЏРј:
        /// РёРЅР°С‡Рµ РѕРґРЅР° РєРѕСЂРѕР±РєР° РІ СЃРѕС‚РЅРё РјРµС‚СЂРѕРІ РЅР°РєСЂС‹Р»Р° Р±С‹ РёРіСЂРѕРєР°, Рё СЃС‚Р°С‚РёРєР° РїРµСЂРµСЃС‚Р°Р»Р° Р±С‹ СЂР°Р±РѕС‚Р°С‚СЊ.
        /// Р’РѕР·РІСЂР°С‰Р°РµС‚ РІР»Р°РґРµР»СЊС†Р° РїСЂРµРїСЏС‚СЃС‚РІРёР№ РёР»Рё 0, РµСЃР»Рё Р±Р»РѕРєРёСЂРѕРІР°С‚СЊ РЅРµС‡РµРіРѕ.
        /// </summary>
        internal static int RegisterBuildingObstacles(StaticObstacleMap map, GameObject building,
            float fill, float padding, float maxExtent, float minHeight,
            System.Func<float, float, float> sampleHeight = null)
        {
            if (map == null || building == null) return 0;

            int owner = map.CreateOwner();
            int boxes = 0;
            float groundY = building.transform.position.y;
            RegisterNode(map, owner, building.transform, fill, padding, maxExtent, minHeight, groundY, sampleHeight, 0, ref boxes);

            if (boxes == 0)
            {
                map.ReleaseOwner(owner);
                return 0;
            }

            return owner;
        }

        private static void RegisterNode(StaticObstacleMap map, int owner, Transform node,
            float fill, float padding, float maxExtent, float minHeight, float groundY,
            System.Func<float, float, float> sampleHeight, int depth, ref int boxes)
        {
            if (node == null) return;

            // РРјСЏ РѕРїРёСЃС‹РІР°РµС‚ С‚РѕР»СЊРєРѕ СЃР°РјСѓ РЅРѕРґСѓ, Р° РЅРµ РµС‘ РїРѕРґРґРµСЂРµРІРѕ: РєРѕРЅС‚РµР№РЅРµСЂ Ground/Background
            // РјРѕР¶РµС‚ СЃРѕРґРµСЂР¶Р°С‚СЊ РґРѕРјР°. РџРѕСЌС‚РѕРјСѓ РїСЂРѕРїСѓСЃРєР°РµРј Р»РёС€СЊ СЃРѕР±СЃС‚РІРµРЅРЅСѓСЋ РєРѕСЂРѕР±РєСѓ, РґРµС‚РµР№ РѕР±С…РѕРґРёРј РІСЃРµРіРґР°.
            bool skipOwnBox = IsWalkableSurface(node.name) || IsNonBlockingDecor(node.name);

            // Р РµРіРёСЃС‚СЂРёСЂСѓРµРј СЃРѕР±СЃС‚РІРµРЅРЅС‹Р№ СЂРµРЅРґРµСЂРµСЂ СѓР·Р»Р° (Р° РЅРµ Р°РіСЂРµРіР°С‚ РґРµС‚РµР№), С‡С‚РѕР±С‹ РЅРµ РїРѕР»СѓС‡РёС‚СЊ
            // РѕРґРЅСѓ РѕРіСЂРѕРјРЅСѓСЋ РєРѕСЂРѕР±РєСѓ РЅР° РІСЃСЋ Р°РєС‚РёРІРЅРѕСЃС‚СЊ Рё РЅРµ Р·Р°РєСЂС‹С‚СЊ РїСЂРѕС…РѕРґС‹ РјРµР¶РґСѓ РѕР±СЉРµРєС‚Р°РјРё.
            Renderer ownRenderer = node.GetComponent<Renderer>();
            if (!skipOwnBox && ownRenderer != null && ownRenderer.bounds.size.sqrMagnitude > 1e-6f)
            {
                Bounds bounds = ownRenderer.bounds;
                bool tooLarge = bounds.size.x > maxExtent || bounds.size.z > maxExtent;

                // Р“РµРѕРјРµС‚СЂРёСЏ РЅРёР¶Рµ СѓСЂРѕРІРЅСЏ РїР»РѕС‰Р°РґРєРё (СѓС‚РѕРїР»РµРЅРЅР°СЏ РіРѕСЂР°, РґРѕРј РІ СЃРєР»РѕРЅРµ) РЅРµ РґРѕР»Р¶РЅР°
                // СЃС‚Р°РЅРѕРІРёС‚СЊСЃСЏ СЃС‚РµРЅРѕР№: С‚РµР»Рѕ СЃРЅР°СЂСѓР¶Рё РµС‘ РЅРµ РІРёРґРёС‚, Р° РєР°СЂС‚Р° СЃС‡РёС‚Р°Р»Р° Р±С‹ РµС‘ РѕРїРѕСЂРѕР№.
                // Геометрия ниже уровня площадки/рельефа (утопленная гора, камень под террейном)
                // не должна становиться стеной: визуально её нет, а карта считала бы её преградой.
                float localGround = groundY;
                if (sampleHeight != null)
                {
                    float terrainY = sampleHeight(bounds.center.x, bounds.center.z);
                    if (terrainY > localGround) localGround = terrainY;
                }

                bool buried = bounds.max.y <= localGround + 0.05f;

                if (!buried && !tooLarge && bounds.size.y >= minHeight)
                {
                    float halfX = bounds.extents.x * fill + padding;
                    float halfZ = bounds.extents.z * fill + padding;
                    if (halfX >= 0.1f && halfZ >= 0.1f)
                    {
                        map.AddBox(owner, bounds.center, new Vector2(halfX, halfZ), 0f, bounds.size.y);
                        boxes++;
                    }
                }
            }

            if (depth >= MaxDecompositionDepth) return;

            for (int i = 0; i < node.childCount; i++)
            {
                RegisterNode(map, owner, node.GetChild(i), fill, padding, maxExtent, minHeight, groundY, sampleHeight, depth + 1, ref boxes);
            }
        }

        /// <summary>
        /// РҐРѕРґРёРјС‹Рµ РїРѕРІРµСЂС…РЅРѕСЃС‚Рё (Р»РµСЃС‚РЅРёС†С‹, СЃС‚СѓРїРµРЅРё, РїР°РЅРґСѓСЃС‹) РЅРµ СЂРµРіРёСЃС‚СЂРёСЂСѓСЋС‚СЃСЏ РєР°Рє СЃС‚РµРЅС‹:
        /// РїРѕ РЅРёРј РЅСѓР¶РЅРѕ РїРѕРґРЅРёРјР°С‚СЊСЃСЏ. РћРїРѕСЂСѓ РёРј РґР°С‘С‚ raycast РІ BaseMove, Р° РЅРµ РєР°СЂС‚Р° РїСЂРµРїСЏС‚СЃС‚РІРёР№.
        /// </summary>
        private static bool IsWalkableSurface(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return lower.Contains("stair") || lower.Contains("step") || lower.Contains("ladder") ||
                   lower.Contains("ramp") || lower.Contains("gate") || lower.Contains("door");
        }

        /// <summary>
        /// Р”РµРєРѕСЂ/Р·РµРјР»СЏ/С„РѕРЅ РЅРµ РґРѕР»Р¶РЅС‹ СЃС‚Р°РЅРѕРІРёС‚СЊСЃСЏ СЃС‚РµРЅР°РјРё: РёРЅР°С‡Рµ РЅРµР»СЊР·СЏ РїРѕРґРѕР№С‚Рё Рє Р°РєС‚РёРІРЅРѕСЃС‚СЏРј.
        /// </summary>
        private static bool IsNonBlockingDecor(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string lower = name.ToLowerInvariant();
            return lower.Contains("ground") || lower.Contains("floor") || lower.Contains("dirt") ||
                   lower.Contains("grass") || lower.Contains("terrain") || lower.Contains("sea") ||
                   lower.Contains("ocean") || lower.Contains("water") || lower.Contains("hill") ||
                   lower.Contains("background") || lower.Contains("sky") || lower.Contains("cloud") ||
                   lower.Contains("moon") || lower.Contains("sun") || lower.Contains("stars") ||
                   lower.Contains("light") || lower.Contains("particle") || lower.Contains("fx") ||
                   lower.Contains("decal") || lower.Contains("foliage") || lower.Contains("ivy") ||
                   lower.Contains("flower") || lower.Contains("bush") || lower.Contains("plant") ||
                   lower.Contains("road") || lower.Contains("path") || lower.Contains("pebble") ||
                   lower.Contains("rubble") || lower.Contains("skull") || lower.Contains("bone") ||
                   lower.Contains("debris") || lower.Contains("corpse") || lower.Contains("body") ||
                   lower.Contains("pyre") || lower.Contains("stake");
        }
    }
}
