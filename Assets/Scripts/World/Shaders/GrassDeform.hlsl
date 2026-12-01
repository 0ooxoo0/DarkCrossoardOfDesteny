#ifndef DARKCROSSROAD_GRASS_DEFORM_INCLUDED
#define DARKCROSSROAD_GRASS_DEFORM_INCLUDED

// Деформация травы: ветер плюс приминание под игроком.
//
// ЭТОТ ФАЙЛ ОБЩИЙ ДЛЯ ВСЕХ ПРОХОДОВ ШЕЙДЕРА. Проходы DepthOnly и DepthNormals обязаны
// деформировать вершины ТЕМ ЖЕ кодом, что ForwardLit: иначе depth prepass запишет глубину
// недеформированной травы, и качающиеся травинки будут обрезаться об этот depth.
//
// Все параметры ниже — ГЛОБАЛЬНЫЕ, объявленные ВНЕ CBUFFER(UnityPerMaterial).
// Внутри CBUFFER Unity считает их свойствами материала, и Shader.SetGlobalVectorArray
// до них не достаёт: значения берутся из материала, то есть всегда нулевые,
// и приминание молча не работает (PROJECT_CONTEXT §4.18).

// xyz — направление ветра в мире (y = 0), w — сила 0..1.
float4 _WindDirection;
// Скорость колебания, рад/с.
float _WindSpeed;
// Пространственная частота шума ветра, 1/м.
float _WindFrequency;
// Масштаб смещения кончика в метрах: корень не двигается, кончик уходит на столько.
float _GrassHeightScale;
// Мировая позиция патча: патч не вращается и не масштабируется, поэтому object space
// отличается от world space одним сдвигом.
float4 _GrassPatchOrigin;
// Скорость движения шума ветра по карте, 1/с.
float _WindNoiseSpeed;
// Вторая частота шума, 1/м: крупные порывы поверх мелкой ряби.
float _WindNoiseFrequency2;
// Вес второго слоя шума, 0..1.
float _WindNoiseWeight2;
// Масштаб карты шума, 1/м: сколько метров мира на одно повторение текстуры.
float _WindNoiseScale;

// КАРТА ШУМА ВЕТРА (Assets/TreeMap.png). Импортирована как Default, sRGB ВЫКЛЮЧЕН,
// wrap = Repeat: значение шума — это ЧИСЛО 0..1, а не цвет, и sRGB-преобразование исказило бы его.
// Если текстура не задана, Unity подставит серую 1x1, и ветер станет ровным — это осознанный
// откат, а не падение: трава продолжит рисоваться.
TEXTURE2D(_WindNoiseMap);
SAMPLER(sampler_WindNoiseMap);

// Наибольшее число точек приминания. Обязано совпадать с GrassTrample.MaxPoints.
#define GRASS_MAX_TRAMPLE_POINTS 8

// xyz — мировая позиция игрока в момент постановки, w — радиус (radius * strength).
float4 _TramplePoints[GRASS_MAX_TRAMPLE_POINTS];
// Число активных точек: 0 — приминания нет, цикл не выполняется.
float _TrampleCount;
// Сила пригибания.
float _TrampleStrength;
// Доля вертикального пригибания от общего смещения.
float _TrampleDownRatio;

/// Порыв ветра в точке мира по КАРТЕ ШУМА (Assets/TreeMap.png), 0..1.
///
/// Две выборки с разным масштабом и разной скоростью движения: одна даёт крупные порывы,
/// вторая — мелкую рябь поверх них. Одна карта выглядит как ровные волны, которые глаз
/// читает как узор; две с разными скоростями не повторяются на обозримой площади.
///
/// SAMPLE_TEXTURE2D_LOD с lod = 0, а не SAMPLE_TEXTURE2D: последний требует производных,
/// которых в вершинном шейдере нет.
float WindNoiseMap(float2 worldXZ, float time)
{
    float2 uv1 = worldXZ * _WindNoiseScale + time * _WindNoiseSpeed;
    // Второй слой идёт мельче и в обратную сторону: слои не «слипаются» в один узор.
    float2 uv2 = worldXZ * _WindNoiseScale * _WindNoiseFrequency2 * 9.0
               - time * _WindNoiseSpeed * 0.7 + 0.37;

    float n1 = SAMPLE_TEXTURE2D_LOD(_WindNoiseMap, sampler_WindNoiseMap, uv1, 0).r;
    float n2 = SAMPLE_TEXTURE2D_LOD(_WindNoiseMap, sampler_WindNoiseMap, uv2, 0).r;
    return lerp(n1, n2, _WindNoiseWeight2);
}

/// Смещение вершины травинки в object space: ветер плюс приминание.
/// Возвращает вектор, который прибавляется к positionOS.
float3 GrassDeform(float3 positionOS, float2 uv)
{
    // Мировые координаты нужны и ветру (волна идёт по миру), и приминанию (точки — в мире).
    float3 worldPos = positionOS + _GrassPatchOrigin.xyz;

    // Квадрат по высоте: корень почти не двигается, кончик гнётся сильнее.
    // При uv.y = 0 смещение ровно ноль, поэтому травинка не отрывается от земли.
    float bend = uv.y * uv.y;

    // Приминание: трава ложится ОТ игрока — кончик уходит наружу и вниз.
    float2 trampleOffset = float2(0, 0);
    float trampleDown = 0;
    float trampleFactor = 0;

    if (_TrampleCount > 0)
    {
        // [unroll] обязателен: индекс в _TramplePoints должен быть константой на каждой
        // итерации, иначе выборка из массива константного буфера требует шейдерной модели 4.0,
        // а шейдер собран под target 2.0.
        [unroll]
        for (int i = 0; i < GRASS_MAX_TRAMPLE_POINTS; i++)
        {
            // Выход по счётчику — внутри тела, а не в условии цикла: условие цикла обязано
            // остаться константным, иначе unroll невозможен.
            if (i >= (int)_TrampleCount) continue;

            // Имя переменной не `point`: в HLSL это служебное слово, компилятор падает
            // на «syntax error: unexpected token 'point'».
            float4 tp = _TramplePoints[i];
            float2 delta = worldPos.xz - tp.xz;
            float dist = length(delta);
            // w — радиус, поэтому точка исчезает сама: след «схлопывается», а не выцветает.
            if (dist >= tp.w || tp.w <= 0) continue;

            float falloff = 1 - dist / tp.w;   // 1 в центре, 0 на краю
            falloff *= falloff;                // мягкая кромка, без резкого обрыва

            float2 dir = dist > 1e-4 ? delta / dist : float2(0, 0);
            float amount = falloff * _TrampleStrength * bend * _GrassHeightScale;
            trampleOffset += dir * amount;
            trampleDown += amount * _TrampleDownRatio;
            trampleFactor += falloff;
        }
    }

    // ВЕТЕР ПО КАРТЕ ШУМА. Порыв приходит пятнами разного размера и плывёт по миру;
    // одна и та же точка мира всегда качается одинаково, поэтому стык патчей не виден.
    float noise = WindNoiseMap(worldPos.xz, _Time.y);

    // Собственная фаза травинки: соседние качаются не в такт. Uv.x заполнен в джобе
    // детерминированно от мировых координат, поэтому фаза не зависит от положения патча.
    float flutter = sin(_Time.y * _WindSpeed * 3.1 + uv.x * 6.2831853) * 0.12;

    // Порыв 0..1: шум минус порог, чтобы между порывами трава почти замирала.
    float gust = saturate(noise * 1.35 - 0.18 + flutter);

    // Примятая трава ветром не качается: без гашения лежащая травинка дрожала бы по земле.
    float windFade = 1 - min(1, trampleFactor);
    float2 windOffset = _WindDirection.xz *
                        (_WindDirection.w * gust * bend * _GrassHeightScale * windFade);

    float2 offset = trampleOffset + windOffset;
    return float3(offset.x, -trampleDown, offset.y);
}

#endif
