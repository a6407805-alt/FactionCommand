using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public struct BallisticResult
    {
        public bool hitUnit;
        public int hitUnitId;
        public bool hitGround;
        public SimVec3 impactPoint;
        public float flightSeconds;
        public float distanceTravelled;
        /// <summary>How far the round fell below the straight aim line at impact (metres).</summary>
        public float dropMetres;
        /// <summary>Sideways push from wind at impact (metres, signed: + = right of the aim line).</summary>
        public float driftMetres;
        public List<SimVec3> trajectory;
        /// <summary>Muzzle-speed multiplier the jet stream gave this round (1 = none).</summary>
        public float launchMultiplier;
    }

    /// <summary>
    /// Flies one round through gravity, drag and wind in fixed steps and reports what it hits.
    /// Used by the resolver (authoritative, host only) and by the aim preview (local, to show drop and drift).
    /// </summary>
    public static class BallisticsSolver
    {
        public const float StepSeconds = 1f / 240f;

        public delegate bool TargetFilter(SimUnit candidate);

        public static BallisticResult Fly(SimVec3 origin, SimVec3 launchVelocity, WeaponBallistics w, BattleEnvironment env,
                                          IReadOnlyList<SimUnit> units, int shooterUnitId, TargetFilter canHit,
                                          ITerrainQuery terrain, int maxTrajectoryPoints = 24)
        {
            var result = new BallisticResult { hitUnitId = -1, trajectory = new List<SimVec3>(maxTrajectoryPoints + 2) };
            var raw = new List<SimVec3>(256) { origin };

            SimVec3 aimDir = launchVelocity.Normalized;
            SimVec3 pos = origin;
            SimVec3 vel = launchVelocity;
            float t = 0f;
            float travelled = 0f;
            bool done = false;

            if (w.isBeam)
            {
                // Straight line, effectively instant: step it in 0.5 m increments for hit tests.
                float speed = Math.Max(1f, w.muzzleSpeed);
                const float seg = 0.5f;
                while (!done && travelled < w.maxRange)
                {
                    SimVec3 next = pos + aimDir * seg;
                    done = TestSegment(pos, next, env, units, shooterUnitId, canHit, terrain, ref result);
                    travelled += seg;
                    pos = done ? result.impactPoint : next;
                    raw.Add(pos);
                }
                if (!done) result.impactPoint = pos;
                result.flightSeconds = travelled / speed;
                result.distanceTravelled = travelled;
                FinishLine(origin, aimDir, result.impactPoint, ref result);
                Downsample(raw, result.trajectory, maxTrajectoryPoints);
                return result;
            }

            float dragK = Math.Max(0f, w.drag) * env.DragMultiplier;
            float windMul = env.WindMultiplier;
            SimVec3 gravity = new SimVec3(0f, -env.gravity * w.gravityScale, 0f);
            // Fired down a jet stream, the round leaves the barrel faster.
            vel = vel * env.LaunchMultiplier(origin, launchVelocity);
            result.launchMultiplier = env.LaunchMultiplier(origin, launchVelocity);

            while (!done && t < w.maxFlightSeconds && travelled < w.maxRange * 1.5f)
            {
                // Semi-implicit Euler: drag pulls the round's velocity towards the moving air, so inside a jet stream
                // the round is carried along it (faster downstream, pushed sideways when crossing it).
                SimVec3 relAir = vel - env.WindAt(pos) * windMul;
                SimVec3 acc = gravity - relAir * dragK;
                vel = vel + acc * StepSeconds;
                SimVec3 next = pos + vel * StepSeconds;
                t += StepSeconds;

                done = TestSegment(pos, next, env, units, shooterUnitId, canHit, terrain, ref result);
                SimVec3 end = done ? result.impactPoint : next;
                travelled += (end - pos).Length;
                pos = end;
                raw.Add(pos);

                if (!done && pos.y < -60f) { done = true; result.hitGround = true; result.impactPoint = pos; }
            }

            if (!done) result.impactPoint = pos; // ran out of range: the round falls harmlessly
            result.flightSeconds = t;
            result.distanceTravelled = travelled;
            FinishLine(origin, aimDir, result.impactPoint, ref result);
            Downsample(raw, result.trajectory, maxTrajectoryPoints);
            return result;
        }

        private static bool TestSegment(SimVec3 a, SimVec3 b, BattleEnvironment env, IReadOnlyList<SimUnit> units, int shooterUnitId,
                                        TargetFilter canHit, ITerrainQuery terrain, ref BallisticResult result)
        {
            float bestT = float.MaxValue;
            int bestId = -1;
            SimVec3 d = b - a;
            float segLenSq = d.SqrLength;

            // Perimeter Border Wall (Part C2): no round can cross or fly over the walled map bounds.
            if (env != null && env.mapBounds.enabled && !env.mapBounds.ContainsWorld(b.x, b.z))
            {
                float wallT = 1f;
                if (d.x > 1e-5f && b.x > env.mapBounds.maxWorldX)
                    wallT = Math.Min(wallT, Clamp01((env.mapBounds.maxWorldX - a.x) / d.x));
                else if (d.x < -1e-5f && b.x < env.mapBounds.minWorldX)
                    wallT = Math.Min(wallT, Clamp01((env.mapBounds.minWorldX - a.x) / d.x));
                if (d.z > 1e-5f && b.z > env.mapBounds.maxWorldZ)
                    wallT = Math.Min(wallT, Clamp01((env.mapBounds.maxWorldZ - a.z) / d.z));
                else if (d.z < -1e-5f && b.z < env.mapBounds.minWorldZ)
                    wallT = Math.Min(wallT, Clamp01((env.mapBounds.minWorldZ - a.z) / d.z));
                result.hitGround = true;
                result.impactPoint = a + d * wallT;
                return true;
            }

            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    SimUnit u = units[i];
                    if (u == null || !u.alive || u.unitId == shooterUnitId) continue;
                    if (canHit != null && !canHit(u)) continue;
                    if (SegmentSphere(a, d, segLenSq, u.position, u.hitRadius, out float tt) && tt < bestT)
                    {
                        bestT = tt;
                        bestId = u.unitId;
                    }
                }
            }

            // Terrain: did the segment end below the ground surface?
            float groundT = float.MaxValue;
            if (terrain != null)
            {
                float hb = terrain.GroundHeightAt(b.x, b.z);
                if (b.y <= hb)
                {
                    float ha = terrain.GroundHeightAt(a.x, a.z);
                    float above = a.y - ha;
                    float below = hb - b.y;
                    groundT = above <= 0f ? 0f : Clamp01(above / Math.Max(1e-5f, above + below));
                }
            }

            if (bestId >= 0 && bestT <= groundT)
            {
                result.hitUnit = true;
                result.hitUnitId = bestId;
                result.impactPoint = a + d * bestT;
                return true;
            }
            if (groundT <= 1f)
            {
                result.hitGround = true;
                result.impactPoint = a + d * groundT;
                return true;
            }
            return false;
        }

        private static bool SegmentSphere(SimVec3 a, SimVec3 d, float segLenSq, SimVec3 c, float r, out float t)
        {
            t = 0f;
            SimVec3 m = a - c;
            float cc = SimVec3.Dot(m, m) - r * r;
            if (cc <= 0f) { t = 0f; return true; } // segment starts inside the sphere
            if (segLenSq < 1e-10f) return false;
            float bb = SimVec3.Dot(m, d);
            float disc = bb * bb - segLenSq * cc;
            if (disc < 0f) return false;
            t = (-bb - (float)Math.Sqrt(disc)) / segLenSq;
            return t >= 0f && t <= 1f;
        }

        private static void FinishLine(SimVec3 origin, SimVec3 aimDir, SimVec3 impact, ref BallisticResult result)
        {
            // Compare the impact with where the straight aim line would be at the same forward distance.
            SimVec3 delta = impact - origin;
            float along = SimVec3.Dot(delta, aimDir);
            SimVec3 onLine = origin + aimDir * along;
            SimVec3 off = impact - onLine;
            result.dropMetres = Math.Max(0f, onLine.y - impact.y);
            SimVec3 right = new SimVec3(aimDir.z, 0f, -aimDir.x).Normalized;
            result.driftMetres = SimVec3.Dot(off, right);
        }

        private static void Downsample(List<SimVec3> raw, List<SimVec3> into, int max)
        {
            into.Clear();
            if (raw.Count <= max) { into.AddRange(raw); return; }
            for (int i = 0; i < max; i++)
            {
                int idx = (int)Math.Round(i * (raw.Count - 1) / (double)(max - 1));
                into.Add(raw[idx]);
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

        /// <summary>
        /// Aim assist for click-to-fire orders and the AI: the launch direction that drops onto the target in still air
        /// (wind is left out on purpose, so the wind still pushes the round). Falls back to a straight line.
        /// </summary>
        public static SimVec3 SolveStillAirAim(SimVec3 origin, SimVec3 target, WeaponBallistics w, BattleEnvironment env)
        {
            SimVec3 delta = target - origin;
            float horiz = (float)Math.Sqrt(delta.x * delta.x + delta.z * delta.z);
            if (w.isBeam || w.gravityScale <= 0f || horiz < 1e-3f) return delta.Normalized;

            var still = new BattleEnvironment { gravity = env.gravity, weather = env.weather };
            SimVec3 flat = new SimVec3(delta.x / horiz, 0f, delta.z / horiz);
            float angle = (float)Math.Atan2(delta.y, horiz);
            for (int iter = 0; iter < 6; iter++)
            {
                SimVec3 dir = Direction(flat, angle);
                if (!HeightAtHorizontalDistance(origin, dir * w.muzzleSpeed, w, still, horiz, out float y)) break;
                float error = delta.y - (y - origin.y); // + = round arrives too low
                if (Math.Abs(error) < 0.02f) break;
                angle += (float)Math.Atan2(error, horiz);
                if (angle > 1.2f) { angle = 1.2f; break; }
            }
            return Direction(flat, angle);
        }

        private static SimVec3 Direction(SimVec3 flat, float elevation)
            => (flat * (float)Math.Cos(elevation) + new SimVec3(0f, (float)Math.Sin(elevation), 0f)).Normalized;

        /// <summary>Height of the round when it has covered the given ground distance, ignoring terrain and units.</summary>
        public static bool HeightAtHorizontalDistance(SimVec3 origin, SimVec3 launchVelocity, WeaponBallistics w,
                                                      BattleEnvironment env, float horizontalDistance, out float height)
        {
            height = origin.y;
            float dragK = Math.Max(0f, w.drag) * env.DragMultiplier;
            float windMul = env.WindMultiplier;
            SimVec3 gravity = new SimVec3(0f, -env.gravity * w.gravityScale, 0f);
            SimVec3 pos = origin, vel = launchVelocity * env.LaunchMultiplier(origin, launchVelocity);
            float t = 0f, prevH = 0f;
            while (t < w.maxFlightSeconds)
            {
                SimVec3 acc = gravity - (vel - env.WindAt(pos) * windMul) * dragK;
                vel = vel + acc * StepSeconds;
                SimVec3 next = pos + vel * StepSeconds;
                t += StepSeconds;
                float h = (float)Math.Sqrt(Sq(next.x - origin.x) + Sq(next.z - origin.z));
                if (h >= horizontalDistance)
                {
                    float f = (horizontalDistance - prevH) / Math.Max(1e-5f, h - prevH);
                    height = pos.y + (next.y - pos.y) * f;
                    return true;
                }
                prevH = h;
                pos = next;
            }
            return false;
        }

        private static float Sq(float v) => v * v;
    }
}
