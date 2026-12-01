using NUnit.Framework;
using UnityEngine;

namespace DarkCrossroad.World.Tests
{
    /// <summary>
    /// Тесты приминания травы. <see cref="GrassTrample"/> проверяется изолированно, на пустой сцене:
    /// он не зависит ни от рельефа, ни от меша — только от цели, конфига и времени.
    /// </summary>
    public class GrassTrampleTests
    {
        private GrassConfig _config;
        private GameObject _target;
        private GrassTrample _trample;

        /// <summary>Создаёт конфиг с дефолтами и цель-пустышку.</summary>
        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<GrassConfig>();
            _target = new GameObject("TrampleTarget");
            _trample = new GrassTrample();
            _trample.Configure(_config, _target.transform);
        }

        /// <summary>Уничтожает созданные объекты и гасит глобальные параметры шейдера.</summary>
        [TearDown]
        public void TearDown()
        {
            _trample.ReleaseAll();
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_config);
        }

        /// <summary>Шаг нулевого времени ничего не делает: точка не ставится даже на первом кадре.</summary>
        [Test]
        public void Tick_ZeroDeltaTime_DoesNothing()
        {
            _trample.Tick(0f);

            Assert.AreEqual(0, _trample.ActiveCount,
                "При deltaTime = 0 точка ставиться не должна: Tick обязан выйти на первой строке");
        }

        /// <summary>Стоящая цель даёт ровно одну точку: второй Tick не ставит вторую.</summary>
        [Test]
        public void Tick_TargetStands_PlacesSinglePoint()
        {
            _target.transform.position = new Vector3(10f, 25f, 10f);

            _trample.Tick(0.016f);
            Assert.AreEqual(1, _trample.ActiveCount, "На первом тике точка ставится");

            _trample.Tick(0.016f);
            _trample.Tick(0.016f);
            Assert.AreEqual(1, _trample.ActiveCount,
                "Цель не двигалась — новых точек быть не должно, иначе массив вытеснится стоя на месте");
        }

        /// <summary>Отсутствие цели: Tick не падает и точек не заводит.</summary>
        [Test]
        public void Tick_WithoutTarget_PlacesNothing()
        {
            var trample = new GrassTrample();
            trample.Configure(_config, null);

            trample.Tick(0.016f);
            trample.Tick(0.016f);

            Assert.AreEqual(0, trample.ActiveCount, "Без цели приминать нечего");
            trample.ReleaseAll();
        }

        /// <summary>Точки затухают линейно и полностью исчезают за trampleLifetimeSeconds.</summary>
        [Test]
        public void Tick_DecaysOverLifetime()
        {
            float lifetime = _config.TrampleLifetimeSeconds;
            _target.transform.position = new Vector3(4f, 20f, 4f);
            _trample.Tick(0.01f);
            Assert.AreEqual(1, _trample.ActiveCount, "Точка поставлена");

            // Половина срока: точка ещё жива, потому что затухание идёт от 1 к 0, а не обрывом.
            _trample.Tick(lifetime * 0.5f);
            Assert.AreEqual(1, _trample.ActiveCount, "На половине срока точка ещё активна");

            // Остаток срока плюс запас: точка обязана исчезнуть сама.
            _trample.Tick(lifetime * 0.5f + 0.01f);
            Assert.AreEqual(0, _trample.ActiveCount, "За lifetime точка обязана отработать полностью");
        }

        /// <summary>
        /// Время жизни точки равно trampleLifetimeSeconds РОВНО, при любой силе приминания.
        ///
        /// Это тот разрыв, который не ловил прежний тест: <c>w</c> точки — это РАДИУС
        /// (<c>radius × strength</c>, §4.18), а затухание вычитало <c>deltaTime / lifetime</c>,
        /// то есть «единицу за lifetime». Точка жила <c>lifetime × radius × strength</c> секунд:
        /// 1.35 с при дефолтах вместо 1.5, а при <c>strength = 0.5</c> — 0.675 с. Проверяется
        /// именно время, а не факт «мертва после lifetime».
        /// </summary>
        [Test]
        public void Tick_LifetimeDoesNotDependOnTrampleStrength()
        {
            float lifetime = _config.TrampleLifetimeSeconds;

            // Каждый замер — на СВОЁМ экземпляре: прошлый оставил бы свои точки в массиве.
            foreach (float strength in new[] { 1f, 0.5f, 0.25f })
            {
                SetStrength(strength);

                var trample = new GrassTrample();
                trample.Configure(_config, _target.transform);
                _target.transform.position = new Vector3(7f, 30f, 7f);

                trample.Tick(0.01f);
                Assert.AreEqual(1, trample.ActiveCount, "Точка не поставлена при strength = " + strength);

                // Чуть меньше lifetime: точка обязана быть жива. При прежней формуле с w = radius
                // и затуханием 1/lifetime при strength = 0.5 она умирала уже на 0.675 с.
                float most = lifetime - 0.02f;
                int steps = 100;
                for (int i = 0; i < steps; i++) trample.Tick(most / steps);
                Assert.AreEqual(1, trample.ActiveCount,
                    "Точка умерла раньше lifetime при strength = " + strength);

                trample.Tick(0.03f);
                Assert.AreEqual(0, trample.ActiveCount,
                    "Точка пережила lifetime при strength = " + strength);

                trample.ReleaseAll();
            }
        }

        /// <summary>Пишет силу приминания в конфиг, минуя инспектор.</summary>
        private void SetStrength(float strength)
        {
            var field = typeof(GrassConfig).GetField("_trampleStrength",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, "Поле _trampleStrength не найдено в GrassConfig");
            field.SetValue(_config, strength);
        }

        /// <summary>Движение с шагом меньше trampleStepMeters новых точек не даёт.</summary>
        [Test]
        public void Tick_MoveBelowStep_KeepsSinglePoint()
        {
            float step = _config.TrampleStepMeters;
            _target.transform.position = Vector3.zero;
            _trample.Tick(0.016f);

            _target.transform.position = new Vector3(step * 0.5f, 0f, 0f);
            _trample.Tick(0.016f);

            Assert.AreEqual(1, _trample.ActiveCount,
                "Смещение меньше шага — та же точка, а не новая");
        }

        /// <summary>
        /// Переполнение: точек больше <see cref="GrassTrample.MaxPoints"/> не бывает,
        /// вытесняется самая слабая (самая старая), а счётчик упирается в максимум.
        /// </summary>
        [Test]
        public void Tick_Overflow_EvictsWeakest()
        {
            float step = _config.TrampleStepMeters;
            _target.transform.position = Vector3.zero;

            // Двенадцать точек по шагу: шаг мелкий по времени, поэтому затухание почти не съедает
            // силу и вытеснение идёт именно по старшинству, а не потому, что все уже погасли.
            for (int i = 0; i < 12; i++)
            {
                _target.transform.position = new Vector3(step * i, 0f, 0f);
                _trample.Tick(0.001f);
            }

            Assert.AreEqual(GrassTrample.MaxPoints, _trample.ActiveCount,
                "Число активных точек обязано упереться в MaxPoints, а не расти дальше");
        }

        /// <summary>ReleaseAll обнуляет счётчик, а после него Tick снова ставит точку.</summary>
        [Test]
        public void ReleaseAll_ZeroesCount()
        {
            _target.transform.position = new Vector3(1f, 2f, 3f);
            _trample.Tick(0.016f);
            Assert.AreEqual(1, _trample.ActiveCount, "Точка поставлена");

            _trample.ReleaseAll();
            Assert.AreEqual(0, _trample.ActiveCount, "ReleaseAll обязан обнулить все точки");

            // Конфиг и цель после сброса сохраняются: иначе трава перестала бы приминаться
            // до следующей инициализации спавнера.
            _target.transform.position = new Vector3(9f, 2f, 9f);
            _trample.Tick(0.016f);
            Assert.AreEqual(1, _trample.ActiveCount, "После ReleaseAll приминание продолжает работать");
        }
    }
}
