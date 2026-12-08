using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkCrossroad.World
{
    /// <summary>
    /// Immutable road-corridor lookup built on the main thread and read from background jobs/threads.
    /// Contains resolved road path segments with a clearance radius.
    /// </summary>
    internal sealed class RoadCorridorIndex
    {
        internal struct Segment
        {
            public float Ax;
            public float Az;
            public float Bx;
            public float Bz;
            public float RadiusSq;
        }

        private readonly Segment[] _segments;
        private readonly float _maxRadius;

        internal static readonly RoadCorridorIndex Empty = new RoadCorridorIndex(Array.Empty<Segment>(), 0f);

        private RoadCorridorIndex(Segment[] segments, float maxRadius)
        {
            _segments = segments ?? Array.Empty<Segment>();
            _maxRadius = maxRadius;
        }

        internal int SegmentCount => _segments.Length;

        internal bool IsNearRoad(float x, float z)
        {
            // Quick reject is not needed: segment count is small (resolved road paths only).
            Segment[] segments = _segments;
            for (int i = 0; i < segments.Length; i++)
            {
                float dx = segments[i].Bx - segments[i].Ax;
                float dz = segments[i].Bz - segments[i].Az;
                float lenSq = dx * dx + dz * dz;
                float t = 0f;
                if (lenSq > 0.0001f)
                {
                    t = ((x - segments[i].Ax) * dx + (z - segments[i].Az) * dz) / lenSq;
                    if (t < 0f) t = 0f;
                    else if (t > 1f) t = 1f;
                }

                float px = segments[i].Ax + dx * t;
                float pz = segments[i].Az + dz * t;
                float ddx = x - px;
                float ddz = z - pz;
                if (ddx * ddx + ddz * ddz <= segments[i].RadiusSq)
                    return true;
            }

            return false;
        }

        internal static RoadCorridorIndex BuildFromPoints(IReadOnlyList<Vector3> points, float radius)
        {
            if (points == null || points.Count < 2 || radius <= 0f)
                return Empty;

            List<Segment> list = new List<Segment>(points.Count - 1);
            float radiusSq = radius * radius;
            for (int p = 0; p < points.Count - 1; p++)
            {
                Vector3 a = points[p];
                Vector3 b = points[p + 1];
                float adx = b.x - a.x;
                float adz = b.z - a.z;
                if (adx * adx + adz * adz < 0.0001f)
                    continue;

                Segment seg;
                seg.Ax = a.x;
                seg.Az = a.z;
                seg.Bx = b.x;
                seg.Bz = b.z;
                seg.RadiusSq = radiusSq;
                list.Add(seg);
            }

            if (list.Count == 0)
                return Empty;

            return new RoadCorridorIndex(list.ToArray(), radius);
        }

        internal static RoadCorridorIndex Build(RoadNetwork network, RoadPathPlanner planner, float radius)
        {
            if (network == null || planner == null || radius <= 0f)
                return Empty;

            IReadOnlyList<RoadEdge> edges = network.Edges;
            if (edges == null || edges.Count == 0)
                return Empty;

            List<Segment> list = new List<Segment>(edges.Count * 8);
            float radiusSq = radius * radius;

            for (int i = 0; i < edges.Count; i++)
            {
                RoadEdge edge = edges[i];
                RoadPath path;
                if (!planner.TryGetPath(edge.MinId, edge.MaxId, out path))
                    continue;
                if (path == null || path.Points == null || path.Points.Count < 2)
                    continue;

                List<Vector3> points = path.Points;
                for (int p = 0; p < points.Count - 1; p++)
                {
                    Vector3 a = points[p];
                    Vector3 b = points[p + 1];
                    float adx = b.x - a.x;
                    float adz = b.z - a.z;
                    if (adx * adx + adz * adz < 0.0001f)
                        continue;

                    Segment seg;
                    seg.Ax = a.x;
                    seg.Az = a.z;
                    seg.Bx = b.x;
                    seg.Bz = b.z;
                    seg.RadiusSq = radiusSq;
                    list.Add(seg);
                }
            }

            if (list.Count == 0)
                return Empty;

            return new RoadCorridorIndex(list.ToArray(), radius);
        }
    }
}