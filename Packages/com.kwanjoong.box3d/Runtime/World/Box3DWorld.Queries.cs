#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    public sealed partial class Box3DWorld
    {
        // Directions need not be normalised. Distances must be positive and finite. Equal fractions have unspecified order. Hits report distance as a fraction of maxDistance.
        // A shape is hit when its layer bits share a bit with the mask, sensors included.

        /// <summary>Finds the nearest hit along a ray.</summary>
        /// <param name="maxDistance">Metres, finite. The hit distance is <c>hit.Fraction * maxDistance</c>.</param>
        /// <param name="mask">Matches <see cref="Box3DShapeDesc.LayerBits"/>.</param>
        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out B3uHit hit,
            ulong mask = ulong.MaxValue)
        {
            hit = default;
            if (!(maxDistance > 0 && maxDistance <= float.MaxValue))
            {
                return false;
            }
            bool any = Native.b3u_world_raycast(_id, origin, direction.normalized * maxDistance, mask, out hit) != 0;
            GC.KeepAlive(this);
            return any;
        }

        /// <summary>Finds every hit along a ray, nearest first, keeping the nearest that fit.</summary>
        /// <returns>The number of hits written.</returns>
        /// <inheritdoc cref="Raycast"/>
        public unsafe int RaycastAll(Vector3 origin, Vector3 direction, float maxDistance, Span<B3uHit> hits,
            ulong mask = ulong.MaxValue)
        {
            if (!(maxDistance > 0 && maxDistance <= float.MaxValue))
            {
                return 0;
            }
            fixed (B3uHit* results = hits)
            {
                int count = Native.b3u_world_raycast_all(_id, origin, direction.normalized * maxDistance, mask,
                    results, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Sweeps a sphere, nearest hits first, keeping the nearest that fit.</summary>
        /// <inheritdoc cref="RaycastAll"/>
        public int SweepAll(Vector3 center, float radius, Vector3 direction, float maxDistance, Span<B3uHit> hits,
            ulong mask = ulong.MaxValue)
            => SweepAll(center, center, radius, direction, maxDistance, hits, mask);

        /// <summary>Sweeps a capsule given by its two cap centres, nearest hits first, keeping the nearest that fit.</summary>
        /// <inheritdoc cref="RaycastAll"/>
        public unsafe int SweepAll(Vector3 pointA, Vector3 pointB, float radius, Vector3 direction, float maxDistance,
            Span<B3uHit> hits, ulong mask = ulong.MaxValue)
        {
            if (!(maxDistance > 0 && maxDistance <= float.MaxValue))
            {
                return 0;
            }
            fixed (B3uHit* results = hits)
            {
                int count = Native.b3u_world_sweep_all(_id, pointA, pointB, radius,
                    direction.normalized * maxDistance, mask, results, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>
        /// Broad-phase candidates between the two world corners. May include near misses.
        /// All overlaps return one record per shape in tree order, including sensors, truncated to the span.
        /// </summary>
        public unsafe int OverlapAABB(Vector3 min, Vector3 max, Span<B3uOverlap> hits,
            ulong mask = ulong.MaxValue, Box3DBodyHandle ignoreBody = default)
        {
            fixed (B3uOverlap* p = hits)
            {
                int count = Native.b3u_world_overlap_aabb(_id, min, max, mask, ignoreBody.Value, p, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Shapes intersecting the sphere, optionally excluding every shape of one body.</summary>
        public unsafe int OverlapSphere(Vector3 center, float radius, Span<B3uOverlap> hits,
            ulong mask = ulong.MaxValue, Box3DBodyHandle ignoreBody = default)
        {
            fixed (B3uOverlap* p = hits)
            {
                int count = Native.b3u_world_overlap_sphere(_id, center, radius, mask, ignoreBody.Value, p, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Shapes intersecting a capsule given by its two world-space cap centres.</summary>
        public unsafe int OverlapCapsule(Vector3 a, Vector3 b, float radius, Span<B3uOverlap> hits,
            ulong mask = ulong.MaxValue, Box3DBodyHandle ignoreBody = default)
        {
            fixed (B3uOverlap* p = hits)
            {
                int count = Native.b3u_world_overlap_capsule(_id, a, b, radius, mask, ignoreBody.Value, p, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Shapes intersecting the oriented box. A zero rotation means identity.</summary>
        public unsafe int OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion rotation, Span<B3uOverlap> hits,
            ulong mask = ulong.MaxValue, Box3DBodyHandle ignoreBody = default)
        {
            fixed (B3uOverlap* p = hits)
            {
                int count = Native.b3u_world_overlap_box(_id, new Pose(center, rotation), halfExtents, mask,
                    ignoreBody.Value, p, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Allowed fraction of translation, 1 on a miss. Movers skip sensors and cast past initial overlaps.</summary>
        public Box3DResult<float> CastMover(in B3uMover mover, Vector3 translation, ulong mask = ulong.MaxValue,
            Box3DBodyHandle ignoreBody = default)
        {
            float fraction = Native.b3u_world_cast_mover(_id, mover, translation, mask, ignoreBody.Value);
            GC.KeepAlive(this);
            return fraction >= 0f ? fraction : WorldError(Box3DError.InvalidArgument);
        }

        /// <summary>Writes up to 256 non-sensor planes in tree order. A full buffer or 256 results may mean
        /// truncation. Pass just the returned prefix to SolvePlanes.</summary>
        public unsafe int CollideMover(in B3uMover mover, Span<B3uMoverPlane> planes, ulong mask = ulong.MaxValue,
            Box3DBodyHandle ignoreBody = default)
        {
            fixed (B3uMoverPlane* p = planes)
            {
                int count = Native.b3u_world_collide_mover(_id, mover, mask, ignoreBody.Value, p,
                    Math.Min(planes.Length, Native.MaxMoverPlanes));
                GC.KeepAlive(this);
                return count;
            }
        }

        /// <summary>Resolves a displacement and updates Push on at most <see cref="Native.MaxMoverPlanes"/> planes.</summary>
        public static unsafe Box3DResult<B3uPlaneResult> SolvePlanes(Vector3 targetDelta, Span<B3uMoverPlane> planes)
        {
            try
            {
                fixed (B3uMoverPlane* p = planes)
                {
                    return Native.b3u_solve_planes(targetDelta, p, planes.Length, out B3uPlaneResult result) != 0
                        ? result : Box3DError.InvalidArgument;
                }
            }
            catch (Exception e) when (IsLoadFailure(e))
            {
                return LoadError(e);
            }
        }

        /// <summary>Clips once in input order against pushed planes with ClipVelocity enabled.
        /// A later projection can restore inward speed against an earlier plane.</summary>
        public static unsafe Box3DResult<Vector3> ClipVector(Vector3 vector, ReadOnlySpan<B3uMoverPlane> planes)
        {
            try
            {
                fixed (B3uMoverPlane* p = planes)
                {
                    return Native.b3u_clip_vector(vector, p, planes.Length, out Vector3 result) != 0
                        ? result : Box3DError.InvalidArgument;
                }
            }
            catch (Exception e) when (IsLoadFailure(e))
            {
                return LoadError(e);
            }
        }
    }
}
