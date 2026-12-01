#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Замер стриминга при полёте: перцентили времени кадра, распределение времени стриминга,
    /// счётчики применений и выгрузок по кадрам, рост пула ChunkData и память.
    /// Живёт только в редакторе и в билд не попадает.
    /// </summary>
    public class FrameTimeProbe : MonoBehaviour
    {
        [Tooltip("Сколько кадров держать в окне замера")]
        [SerializeField] private int _capacity = 20000;
        [Tooltip("Сколько первых кадров пропустить как прогрев")]
        [SerializeField] private int _warmupFrames = 60;
        [Tooltip("Интервал телепорта цели, секунды; каждый телепорт вызывает стриминг")]
        [SerializeField] private float _teleportInterval = 5f;
        [Tooltip("Шаг телепорта в метрах по каждой оси")]
        [SerializeField] private float _teleportStep = 900f;

        private readonly List<float> _frameMs = new List<float>(20000);
        private readonly List<float> _streamMs = new List<float>(20000);
        private readonly List<int> _unloadedPerFrame = new List<int>(20000);
        private readonly List<int> _appliedPerFrame = new List<int>(20000);
        private readonly List<int> _firstUnloadsAfterTeleport = new List<int>();
        private readonly List<int> _firstAppliedAfterTeleport = new List<int>();
        private readonly List<int> _createdAtTeleport = new List<int>();
        private readonly List<float> _gpuMs = new List<float>(2048);
        private readonly List<long> _drawCalls = new List<long>(2048);
        private ProfilerRecorder _drawCallRecorder;

        private ChunkManager _chunkManager;
        private float _nextTeleportTime;
        private int _teleports;
        private int _skipFrames;
        private int _gcAtStart;
        private int _gcAtEnd;
        private int _createdAtStart;
        private long _nativeAtStart;
        private long _managedAtStart;
        private long _nativeAtEnd;
        private long _managedAtEnd;
        private int _pendingTeleportSample;
        private int _teleportSampleUnloaded;
        private int _teleportSampleApplied;
        private float _worstMs;
        private string _worstContext = "нет";
        private VegetationSpawner _vegetation;
        private readonly List<string> _heavyFrames = new List<string>();
        private int _lastGc0;
        private int _lastGc1;
        private int _lastGc2;
        private long _lastAlloc;

        /// <summary>Идёт ли замер прямо сейчас.</summary>
        public bool IsRecording { get; private set; }
        /// <summary>Сколько кадров собрано в окне.</summary>
        public int FrameCount => _frameMs.Count;
        /// <summary>Сколько телепортов сделано за замер.</summary>
        public int Teleports => _teleports;

        /// <summary>Начинает замер: прогрев пропускается, стартовые счётчики запоминаются.</summary>
        public void Begin()
        {
            // Find* вызывается один раз на старте замера, а не в Update: внутри кадра их быть не должно.
            _chunkManager = Object.FindFirstObjectByType<ChunkManager>();
            _vegetation = Object.FindFirstObjectByType<VegetationSpawner>();
            _worstMs = 0f;
            _worstContext = "нет";
            _heavyFrames.Clear();
            _lastGc0 = System.GC.CollectionCount(0);
            _lastGc1 = System.GC.CollectionCount(1);
            _lastGc2 = System.GC.CollectionCount(2);
            _lastAlloc = Profiler.GetTotalAllocatedMemoryLong();
            _frameMs.Clear();
            _streamMs.Clear();
            _unloadedPerFrame.Clear();
            _appliedPerFrame.Clear();
            _firstUnloadsAfterTeleport.Clear();
            _firstAppliedAfterTeleport.Clear();
            _createdAtTeleport.Clear();
            _teleports = 0;
            _skipFrames = _warmupFrames;
            _nextTeleportTime = Time.unscaledTime + _teleportInterval;
            _createdAtStart = _chunkManager != null ? _chunkManager.ChunkDataCreated : 0;
            _nativeAtStart = Profiler.GetTotalAllocatedMemoryLong();
            _managedAtStart = System.GC.GetTotalMemory(false);
            _gcAtStart = System.GC.CollectionCount(0) + System.GC.CollectionCount(1) * 10 + System.GC.CollectionCount(2) * 100;
            _gpuMs.Clear();
            _drawCalls.Clear();

            // Счётчик draw calls берётся у профайлера: Renderer-статистика «в моменте» недоступна,
            // а FrameTiming даёт только время, не число вызовов.
            _drawCallRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
            IsRecording = true;
        }

        /// <summary>Останавливает замер и возвращает сводку с цифрами.</summary>
        public string End()
        {
            IsRecording = false;
            if (_drawCallRecorder.Valid) _drawCallRecorder.Dispose();
            _nativeAtEnd = Profiler.GetTotalAllocatedMemoryLong();
            _managedAtEnd = System.GC.GetTotalMemory(false);
            _gcAtEnd = System.GC.CollectionCount(0) + System.GC.CollectionCount(1) * 10 + System.GC.CollectionCount(2) * 100;
            return Report();
        }

        /// <summary>Текущее число созданных пулом ChunkData: сравнение между кругами полёта.</summary>
        public int CreatedNow => _chunkManager != null ? _chunkManager.ChunkDataCreated : 0;

        /// <summary>Пишет сводку в файл: редактор не всегда доступен для чтения ответа.</summary>
        private static string DumpPath => System.IO.Path.Combine(
            System.IO.Directory.GetCurrentDirectory(), "Temp", "frame_time_report.txt");

        /// <summary>Сохраняет отчёт в Temp/frame_time_report.txt; вызывается автоматом по концу окна.</summary>
        public void Dump()
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(DumpPath));
                System.IO.File.WriteAllText(DumpPath, Report());
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        /// <summary>Перцентили времени кадра, времени стриминга, выгрузок и рост пула.</summary>
        public string Report()
        {
            if (_frameMs.Count == 0) return "кадров нет";

            var sorted = new List<float>(_frameMs);
            sorted.Sort();
            var sortedStream = new List<float>(_streamMs);
            sortedStream.Sort();
            var sortedUnload = new List<int>(_unloadedPerFrame);
            sortedUnload.Sort();
            var sortedApplied = new List<int>(_appliedPerFrame);
            sortedApplied.Sort();

            var sb = new StringBuilder(512);
            sb.Append("frames=").Append(sorted.Count).Append(" teleports=").Append(_teleports);
            sb.Append(" | frame p50=").Append(P(sorted, 0.50f).ToString("F1"))
                .Append(" p95=").Append(P(sorted, 0.95f).ToString("F1"))
                .Append(" p99=").Append(P(sorted, 0.99f).ToString("F1"))
                .Append(" max=").Append(sorted[sorted.Count - 1].ToString("F1")).Append("ms");

            int over20 = 0;
            int over50 = 0;
            int over100 = 0;
            for (int i = 0; i < sorted.Count; i++)
            {
                if (sorted[i] > 20f) over20++;
                if (sorted[i] > 50f) over50++;
                if (sorted[i] > 100f) over100++;
            }

            sb.Append(" | over20=").Append(over20).Append(" over50=").Append(over50).Append(" over100=").Append(over100);
            sb.Append(" | streaming p50=").Append(P(sortedStream, 0.50f).ToString("F2"))
                .Append(" p95=").Append(P(sortedStream, 0.95f).ToString("F2"))
                .Append(" p99=").Append(P(sortedStream, 0.99f).ToString("F2"))
                .Append(" max=").Append(sortedStream[sortedStream.Count - 1].ToString("F2")).Append("ms");
            sb.Append(" | unload/frame p50=").Append(P(sortedUnload, 0.50f))
                .Append(" p95=").Append(P(sortedUnload, 0.95f))
                .Append(" max=").Append(sortedUnload[sortedUnload.Count - 1]);
            sb.Append(" | applied/frame p50=").Append(P(sortedApplied, 0.50f))
                .Append(" p95=").Append(P(sortedApplied, 0.95f))
                .Append(" max=").Append(sortedApplied[sortedApplied.Count - 1]);

            sb.Append(" | worst frames:");
            for (int i = sorted.Count - 1; i >= 0 && i >= sorted.Count - 8; i--) sb.Append(' ').Append(sorted[i].ToString("F0"));
            sb.Append(" | worst ctx: ").Append(_worstContext);
            sb.Append(" | heavy frames: ");
            for (int i = 0; i < _heavyFrames.Count; i++) sb.Append('[').Append(_heavyFrames[i]).Append("] ");

            sb.Append(" | first-frame unloads after teleport:");
            for (int i = 0; i < _firstUnloadsAfterTeleport.Count; i++) sb.Append(' ').Append(_firstUnloadsAfterTeleport[i]);
            sb.Append(" | first-frame applied after teleport:");
            for (int i = 0; i < _firstAppliedAfterTeleport.Count; i++) sb.Append(' ').Append(_firstAppliedAfterTeleport[i]);

            sb.Append(" | peaks vis=").Append(_chunkManager != null ? _chunkManager.PeakVisibilityMs.ToString("F2") : "-")
                .Append(" apply=").Append(_chunkManager != null ? _chunkManager.PeakApplyMs.ToString("F2") : "-")
                .Append(" unload=").Append(_chunkManager != null ? _chunkManager.PeakUnloadMs.ToString("F2") : "-")
                .Append(" acquire=").Append(_chunkManager != null ? _chunkManager.PeakAcquireMs.ToString("F2") : "-");

            sb.Append(" | veg rebuild peak=").Append(_vegetation != null ? _vegetation.PeakRebuildMs.ToString("F2") : "-")
                .Append("ms count=").Append(_vegetation != null ? _vegetation.RebuildCount : -1);

            sb.Append(" | ChunkData created start=").Append(_createdAtStart).Append(" end=").Append(CreatedNow);
            sb.Append(" createdAtTeleport:");
            for (int i = 0; i < _createdAtTeleport.Count; i++) sb.Append(' ').Append(_createdAtTeleport[i]);
            sb.Append(" | native ").Append(_nativeAtStart / 1048576).Append("->").Append(_nativeAtEnd / 1048576).Append("MB");
            // Разбивка нативной памяти: счётчиков два, и в отчёте профилировщика они стоят рядом.
            sb.Append(" (driver ").Append(Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576)
                .Append("MB, reserved ").Append(Profiler.GetTotalReservedMemoryLong() / 1048576).Append("MB)");
            sb.Append(" managed ").Append(_managedAtStart / 1048576).Append("->").Append(_managedAtEnd / 1048576).Append("MB");
            sb.Append(" | GC gen0/1/2 weighted ").Append(_gcAtStart).Append("->").Append(_gcAtEnd);

            if (_gpuMs.Count > 0)
            {
                var sortedGpu = new List<float>(_gpuMs);
                sortedGpu.Sort();
                sb.Append(" | GPU p50=").Append(P(sortedGpu, 0.50f).ToString("F2"))
                    .Append(" p95=").Append(P(sortedGpu, 0.95f).ToString("F2"))
                    .Append(" max=").Append(sortedGpu[sortedGpu.Count - 1].ToString("F2")).Append("ms");
            }

            if (_drawCalls.Count > 0)
            {
                var sortedDraws = new List<long>(_drawCalls);
                sortedDraws.Sort();
                long total = 0;
                for (int i = 0; i < sortedDraws.Count; i++) total += sortedDraws[i];
                sb.Append(" | draws p50=").Append(sortedDraws[sortedDraws.Count / 2])
                    .Append(" p95=").Append(sortedDraws[(int)(sortedDraws.Count * 0.95f)])
                    .Append(" max=").Append(sortedDraws[sortedDraws.Count - 1])
                    .Append(" avg=").Append((total / sortedDraws.Count));
            }

            return sb.ToString();
        }

        /// <summary>Копит метрики кадра и раз в интервал телепортирует цель, вызывая стриминг.</summary>
        private void Update()
        {
            if (!IsRecording) return;

            if (_skipFrames > 0)
            {
                _skipFrames--;
                return;
            }

            if (_chunkManager == null) return;

            float frameMs = Time.unscaledDeltaTime * 1000f;
            _frameMs.Add(frameMs);
            _gpuMs.Add(LastGpuMs());

            if (_drawCallRecorder.Valid && _drawCallRecorder.Count > 0) _drawCalls.Add(_drawCallRecorder.LastValue);

            // Кадры дороже 50 мс разбираются по частям: без этого «max = 2000 мс» ничем не объясняется.
            if (frameMs > 50f)
            {
                int gc0 = System.GC.CollectionCount(0);
                int gc1 = System.GC.CollectionCount(1);
                int gc2 = System.GC.CollectionCount(2);
                long alloc = Profiler.GetTotalAllocatedMemoryLong();
                _heavyFrames.Add("frame#" + Time.frameCount + " " + frameMs.ToString("F0") + "ms" +
                    " gc=" + (gc0 - _lastGc0) + "/" + (gc1 - _lastGc1) + "/" + (gc2 - _lastGc2) +
                    " nativeDelta=" + ((alloc - _lastAlloc) / 1048576) + "MB" +
                    " applied=" + (_chunkManager != null ? _chunkManager.AppliedLastFrame : -1) +
                    " acquired=" + (_chunkManager != null ? _chunkManager.AcquiredLastFrame : -1) +
                    " unloaded=" + (_chunkManager != null ? _chunkManager.UnloadedLastFrame : -1) +
                    " vis=" + (_chunkManager != null ? _chunkManager.VisibilityChangesLastFrame : -1) +
                    " stream=" + (_chunkManager != null ? _chunkManager.StreamingMsLastFrame.ToString("F2") : "-") +
                    " rebuild=" + (_vegetation != null ? _vegetation.LastRebuildMs.ToString("F2") : "-"));
                _lastGc0 = gc0;
                _lastGc1 = gc1;
                _lastGc2 = gc2;
                _lastAlloc = alloc;
            }
            else
            {
                _lastGc0 = System.GC.CollectionCount(0);
                _lastGc1 = System.GC.CollectionCount(1);
                _lastGc2 = System.GC.CollectionCount(2);
                _lastAlloc = Profiler.GetTotalAllocatedMemoryLong();
            }

            // Контекст худшего кадра: без него «max = 3000 мс» ничем не объясняется.
            if (frameMs > _worstMs && _chunkManager != null)
            {
                _worstMs = frameMs;
                _worstContext = "applied=" + _chunkManager.AppliedLastFrame +
                    " vis=" + _chunkManager.VisibilityChangesLastFrame +
                    " unloaded=" + _chunkManager.UnloadedLastFrame +
                    " acquired=" + _chunkManager.AcquiredLastFrame +
                    " stream=" + _chunkManager.StreamingMsLastFrame.ToString("F2") +
                    " [vis=" + _chunkManager.VisibilityMsLastFrame.ToString("F2") +
                    " apply=" + _chunkManager.ApplyMsLastFrame.ToString("F2") +
                    " unload=" + _chunkManager.UnloadMsLastFrame.ToString("F2") +
                    " plan=" + _chunkManager.PlanMsLastFrame.ToString("F2") +
                    " acquire=" + _chunkManager.AcquireMsLastFrame.ToString("F2") + "]" +
                    " vegRebuild=" + (_vegetation != null ? _vegetation.LastRebuildMs.ToString("F2") : "-") +
                    " draws=" + (_vegetation != null ? _vegetation.LastDrawCalls : -1);            }

            _streamMs.Add(_chunkManager != null ? _chunkManager.StreamingMsLastFrame : 0f);
            int unloaded = _chunkManager != null ? _chunkManager.UnloadedLastFrame : 0;
            _unloadedPerFrame.Add(unloaded);
            int appliedThisFrame = _chunkManager != null ? _chunkManager.AppliedLastFrame : 0;
            _appliedPerFrame.Add(appliedThisFrame);

            if (_pendingTeleportSample > 0)
            {
                // Телепорт может случиться до или после ChunkManager.Update в том же кадре,
                // поэтому берётся максимум за три кадра: в них точно попадает реакция на телепорт.
                if (unloaded > _teleportSampleUnloaded) _teleportSampleUnloaded = unloaded;
                if (appliedThisFrame > _teleportSampleApplied) _teleportSampleApplied = appliedThisFrame;
                _pendingTeleportSample--;
                if (_pendingTeleportSample == 0)
                {
                    _firstUnloadsAfterTeleport.Add(_teleportSampleUnloaded);
                    _firstAppliedAfterTeleport.Add(_teleportSampleApplied);
                }
            }

            if (_frameMs.Count >= _capacity)
            {
                IsRecording = false;
                Dump();
                return;
            }

            if (Time.unscaledTime < _nextTeleportTime) return;
            _nextTeleportTime = Time.unscaledTime + _teleportInterval;
            _teleports++;
            _pendingTeleportSample = 3;
            _teleportSampleUnloaded = 0;
            _teleportSampleApplied = 0;
            _createdAtTeleport.Add(CreatedNow);

            // Телепорт на 900 м — тот самый случай, который раньше выгружал сотню чанков за кадр.
            Vector3 position = transform.position;
            transform.position = new Vector3(position.x + _teleportStep, position.y, position.z + _teleportStep);
        }

        /// <summary>
        /// Время кадра на GPU из последнего кадра FrameTiming. Пустая очередь даёт 0:
        /// FrameTiming приходит с задержкой в несколько кадров, и на первых кадрах записей нет.
        /// </summary>
        private static float LastGpuMs()
        {
            var timings = new FrameTiming[1];
            uint count = FrameTimingManager.GetLatestTimings(1, timings);
            return count > 0 ? (float)timings[0].gpuFrameTime : 0f;
        }

        /// <summary>Значение квантиля из отсортированного списка чисел.</summary>
        private static float P(List<float> sorted, float q)
        {
            int index = Mathf.Clamp((int)(sorted.Count * q), 0, sorted.Count - 1);
            return sorted[index];
        }

        /// <summary>Значение квантиля из отсортированного списка целых.</summary>
        private static int P(List<int> sorted, float q)
        {
            int index = Mathf.Clamp((int)(sorted.Count * q), 0, sorted.Count - 1);
            return sorted[index];
        }
    }
}
#endif
