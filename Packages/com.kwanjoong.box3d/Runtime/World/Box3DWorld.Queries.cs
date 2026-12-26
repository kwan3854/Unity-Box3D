#nullable enable
using System;
using UnityEngine;

namespace Box3D
{
    public sealed partial class Box3DWorld
    {
        // Directions need not be normalised. Distances must be finite. Hits report distance as a fraction of maxDistance.
        // A shape is hit when its layer bits share a bit with the mask, sensors included.

        /// <summary>Finds the nearest hit along a ray.</summary>
        /// <param name="maxDistance">Metres, finite. The hit distance is <c>hit.Fraction * maxDistance</c>.</param>
        /// <param name="mask">Matches <see cref="Box3DShapeDesc.LayerBits"/>.</param>
        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out B3uHit hit,
            ulong mask = ulong.MaxValue)
        {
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
            fixed (B3uHit* results = hits)
            {
                int count = Native.b3u_world_sweep_all(_id, pointA, pointB, radius,
                    direction.normalized * maxDistance, mask, results, hits.Length);
                GC.KeepAlive(this);
                return count;
            }
        }
    }
}
