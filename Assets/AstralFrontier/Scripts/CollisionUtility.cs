using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Shared physics and collision helpers for solid world geometry, swept movement,
    /// obstacle avoidance, entity separation, and safe grounded spawning.
    /// </summary>
    public static class CollisionUtility
    {
        private static readonly Collider[] OverlapBuffer = new Collider[48];
        private static readonly RaycastHit[] CastBuffer = new RaycastHit[48];

        private static bool IsNonSolidVfxName(string objName)
        {
            if (string.IsNullOrEmpty(objName)) return false;
            return objName.IndexOf("SkyBeam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("VFX", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("Ember", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("Light", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("Beam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("Halo", System.StringComparison.OrdinalIgnoreCase) >= 0
                || objName.IndexOf("Aura", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Ensures every solid MeshFilter in a hierarchy has an enabled, non-trigger MeshCollider
        /// on a collidable layer (never Ignore Raycast).
        /// </summary>
        public static void EnsureSolidMeshColliders(GameObject root)
        {
            if (root == null) return;

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                if (IsNonSolidVfxName(mf.gameObject.name)) continue;

                // Ensure solid world geometry is on a collidable layer (Layer 2 = Ignore Raycast)
                if (mf.gameObject.layer == 2)
                {
                    mf.gameObject.layer = 0;
                }

                Collider existing = mf.gameObject.GetComponent<Collider>();
                if (existing == null)
                {
                    MeshCollider mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = false;
                    mc.isTrigger = false;
                }
                else
                {
                    existing.isTrigger = false;
                    existing.enabled = true;
                    if (existing is MeshCollider mc && mc.sharedMesh == null)
                    {
                        mc.sharedMesh = mf.sharedMesh;
                    }
                }
            }
        }

        /// <summary>
        /// Computes the world-space bottom sphere center, top sphere center, and radius of a CharacterController.
        /// Accounts for non-unit transform.lossyScale.
        /// </summary>
        public static void GetWorldCapsule(
            CharacterController cc,
            out Vector3 bottomSphere,
            out Vector3 topSphere,
            out float worldRadius,
            out float worldHeight)
        {
            Transform t = cc.transform;
            Vector3 scale = t.lossyScale;
            float horizScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float vertScale = Mathf.Abs(scale.y);
            if (horizScale < 0.0001f) horizScale = 1f;
            if (vertScale < 0.0001f) vertScale = 1f;

            worldRadius = Mathf.Max(0.05f, cc.radius * horizScale);
            worldHeight = Mathf.Max(worldRadius * 2f, cc.height * vertScale);

            Vector3 worldCenter = t.TransformPoint(cc.center);
            float halfCyl = Mathf.Max(0f, (worldHeight * 0.5f) - worldRadius);
            bottomSphere = worldCenter - Vector3.up * halfCyl;
            topSphere = worldCenter + Vector3.up * halfCyl;
        }

        /// <summary>
        /// Returns true if the collider belongs to the given root transform or any of its children.
        /// </summary>
        public static bool IsSelfCollider(Collider col, Transform selfRoot)
        {
            if (col == null || selfRoot == null) return false;
            return col.transform == selfRoot || col.transform.IsChildOf(selfRoot);
        }

        /// <summary>
        /// Ignores collisions between an entity's CharacterController and all child colliders on its own hierarchy
        /// so the controller never snags on its own hitboxes or breakable parts.
        /// </summary>
        public static void IgnoreOwnHierarchyColliders(CharacterController cc)
        {
            if (cc == null) return;
            Collider[] cols = cc.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i] != cc)
                {
                    Physics.IgnoreCollision(cc, cols[i], true);
                }
            }
        }

        /// <summary>
        /// Sweeps a CharacterController's capsule along direction and returns the safe move distance
        /// before hitting any solid (non-trigger, non-self) collider.
        /// </summary>
        public static float ComputeSweptMoveDistance(
            CharacterController cc,
            Vector3 direction,
            float maxDistance,
            float skinBuffer = 0.08f)
        {
            if (cc == null || maxDistance <= 0.0001f || direction.sqrMagnitude < 0.000001f)
                return 0f;

            Vector3 dir = direction.normalized;
            GetWorldCapsule(cc, out Vector3 p1, out Vector3 p2, out float radius, out _);

            float castRadius = Mathf.Max(0.04f, radius * 0.94f);
            float castDist = maxDistance + skinBuffer;
            int hitCount = Physics.CapsuleCastNonAlloc(
                p1, p2, castRadius, dir, CastBuffer, castDist, ~0, QueryTriggerInteraction.Ignore);

            float closest = maxDistance;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = CastBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (IsSelfCollider(hit.collider, cc.transform)) continue;

                float allowed = Mathf.Max(0f, hit.distance - skinBuffer);
                if (allowed < closest)
                {
                    closest = allowed;
                }
            }

            return closest;
        }

        /// <summary>
        /// Moves a CharacterController in safe sub-steps (with CapsuleCast pre-checks) so high-speed
        /// abilities (Stealth Blink, Boss Lunge, Stalker Leap, JumpPad) can never tunnel through walls or floors.
        /// Returns the CollisionFlags accumulated across all sub-steps.
        /// </summary>
        public static CollisionFlags MoveCharacterSwept(
            CharacterController cc,
            Vector3 totalDelta,
            float maxStepLength = 0.42f,
            bool stopOnHorizontalHit = false)
        {
            if (cc == null || !cc.enabled || totalDelta.sqrMagnitude < 0.0000001f)
                return CollisionFlags.None;

            float totalDist = totalDelta.magnitude;
            if (totalDist <= maxStepLength)
            {
                return cc.Move(totalDelta);
            }

            int steps = Mathf.Clamp(Mathf.CeilToInt(totalDist / Mathf.Max(0.15f, maxStepLength)), 1, 32);
            Vector3 stepDelta = totalDelta / steps;
            Vector3 dir = totalDelta / totalDist;
            float stepLen = totalDist / steps;

            CollisionFlags combinedFlags = CollisionFlags.None;
            for (int i = 0; i < steps; i++)
            {
                float safeDist = ComputeSweptMoveDistance(cc, dir, stepLen, 0.06f);
                if (safeDist < stepLen * 0.99f)
                {
                    if (safeDist > 0.002f)
                    {
                        combinedFlags |= cc.Move(dir * safeDist);
                    }
                    if (stopOnHorizontalHit)
                    {
                        // Still allow a tiny slide attempt if not strictly stopping
                        combinedFlags |= CollisionFlags.Sides;
                        break;
                    }
                    // Attempt remaining slide via CharacterController.Move
                    combinedFlags |= cc.Move(stepDelta);
                }
                else
                {
                    combinedFlags |= cc.Move(stepDelta);
                }

                if (stopOnHorizontalHit && (combinedFlags & CollisionFlags.Sides) != 0)
                {
                    break;
                }
            }

            return combinedFlags;
        }

        /// <summary>
        /// Probes ahead with a horizontal CapsuleCast and steers smoothly around walls, pillars,
        /// buildings, and ruins instead of walking endlessly into them.
        /// </summary>
        public static Vector3 ComputeObstacleAvoidanceDirection(
            CharacterController cc,
            Vector3 desiredDirXZ,
            Transform targetToIgnore = null,
            float probeDistance = 2.0f)
        {
            desiredDirXZ.y = 0f;
            if (cc == null || desiredDirXZ.sqrMagnitude < 0.0001f)
                return desiredDirXZ;

            Vector3 dir = desiredDirXZ.normalized;
            GetWorldCapsule(cc, out Vector3 p1, out Vector3 p2, out float radius, out _);

            // Lift bottom probe slightly above stepOffset so small floor seams/ramps don't trigger wall avoidance
            float lift = Mathf.Min(cc.stepOffset + 0.08f, Vector3.Distance(p1, p2) * 0.5f + 0.15f);
            Vector3 probeP1 = p1 + Vector3.up * lift;
            Vector3 probeP2 = Vector3.Max(p2, probeP1 + Vector3.up * 0.05f);
            float probeRadius = Mathf.Max(0.08f, radius * 0.88f);

            if (!IsPathBlocked(cc.transform, targetToIgnore, probeP1, probeP2, probeRadius, dir, probeDistance, out RaycastHit blockHit))
            {
                return dir;
            }

            // Try angled steering candidates (left/right 30, 60, 90 degrees) and wall-tangent slide
            float[] angles = { 32f, -32f, 64f, -64f, 92f, -92f };
            for (int i = 0; i < angles.Length; i++)
            {
                Vector3 candidate = Quaternion.Euler(0f, angles[i], 0f) * dir;
                if (!IsPathBlocked(cc.transform, targetToIgnore, probeP1, probeP2, probeRadius, candidate, probeDistance * 0.9f, out _))
                {
                    return candidate.normalized;
                }
            }

            // Fallback: slide along the hit wall normal
            Vector3 wallNormal = blockHit.normal;
            wallNormal.y = 0f;
            if (wallNormal.sqrMagnitude > 0.001f)
            {
                Vector3 slide = Vector3.ProjectOnPlane(dir, wallNormal.normalized);
                slide.y = 0f;
                if (slide.sqrMagnitude > 0.01f)
                {
                    return slide.normalized;
                }
            }

            return dir;
        }

        private static bool IsPathBlocked(
            Transform selfRoot,
            Transform targetToIgnore,
            Vector3 p1,
            Vector3 p2,
            float radius,
            Vector3 dir,
            float distance,
            out RaycastHit blockingHit)
        {
            blockingHit = default(RaycastHit);
            int count = Physics.CapsuleCastNonAlloc(
                p1, p2, radius, dir, CastBuffer, distance, ~0, QueryTriggerInteraction.Ignore);

            float closestDist = float.MaxValue;
            bool blocked = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = CastBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (IsSelfCollider(hit.collider, selfRoot)) continue;
                if (targetToIgnore != null && IsSelfCollider(hit.collider, targetToIgnore)) continue;

                // Ignore walkable floors / gentle slopes
                if (hit.normal.y > 0.62f) continue;

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    blockingHit = hit;
                    blocked = true;
                }
            }

            return blocked;
        }

        /// <summary>
        /// Checks whether there is solid ground ahead of an entity so enemies/bosses don't walk off floating island edges.
        /// </summary>
        public static bool HasGroundAhead(
            CharacterController cc,
            Vector3 moveDirXZ,
            float lookAheadDist = 1.6f,
            float maxDrop = 3.5f)
        {
            if (cc == null || moveDirXZ.sqrMagnitude < 0.0001f) return true;

            GetWorldCapsule(cc, out Vector3 p1, out _, out float radius, out _);
            Vector3 dir = new Vector3(moveDirXZ.x, 0f, moveDirXZ.z).normalized;
            Vector3 origin = p1 + dir * (radius + lookAheadDist) + Vector3.up * 1.2f;

            int count = Physics.RaycastNonAlloc(
                origin, Vector3.down, CastBuffer, maxDrop + 1.8f, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = CastBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (IsSelfCollider(hit.collider, cc.transform)) continue;
                if (hit.normal.y >= 0.45f) return true;
            }

            return false;
        }

        /// <summary>
        /// Computes a smooth horizontal separation push away from nearby entities (other stalkers,
        /// boss, and player) so entities never stack or clip inside one another.
        /// Caller should feed this push into CharacterController.Move so it respects walls & floors.
        /// </summary>
        public static Vector3 ComputeEntitySeparation(
            Transform self,
            float selfRadius,
            float maxPushSpeed = 3.5f)
        {
            if (self == null) return Vector3.zero;

            Vector3 center = self.position + Vector3.up * Mathf.Max(0.6f, selfRadius);
            float queryRadius = selfRadius + 1.8f;
            int count = Physics.OverlapSphereNonAlloc(
                center, queryRadius, OverlapBuffer, ~0, QueryTriggerInteraction.Ignore);

            Vector3 push = Vector3.zero;
            HashSet<Transform> visited = new HashSet<Transform>();

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null || col.isTrigger) continue;
                if (IsSelfCollider(col, self)) continue;

                Transform otherRoot = null;
                float otherRadius = 0.55f;

                PlayerController p = col.GetComponentInParent<PlayerController>();
                if (p != null)
                {
                    otherRoot = p.transform;
                    otherRadius = 0.46f;
                }
                else
                {
                    CrystalStalkerEnemy s = col.GetComponentInParent<CrystalStalkerEnemy>();
                    if (s != null && !s.isDead)
                    {
                        otherRoot = s.transform;
                        otherRadius = 0.58f;
                    }
                    else
                    {
                        CrystalBeastBoss b = col.GetComponentInParent<CrystalBeastBoss>();
                        if (b != null && !b.isDead)
                        {
                            otherRoot = b.transform;
                            otherRadius = 1.45f;
                        }
                    }
                }

                if (otherRoot == null || otherRoot == self || !visited.Add(otherRoot)) continue;

                Vector3 away = self.position - otherRoot.position;
                away.y = 0f;
                float dist = away.magnitude;
                float minDist = selfRadius + otherRadius;

                if (dist < minDist)
                {
                    if (dist < 0.001f)
                    {
                        // Deterministic tie-breaker so overlapping spawns separate cleanly
                        int id = self.GetInstanceID();
                        away = new Vector3(Mathf.Cos(id * 1.7f), 0f, Mathf.Sin(id * 1.7f));
                        dist = 0.001f;
                    }
                    float overlap = (minDist - dist) / Mathf.Max(0.2f, minDist);
                    push += (away / dist) * (overlap * maxPushSpeed);
                }
            }

            if (push.magnitude > maxPushSpeed)
            {
                push = push.normalized * maxPushSpeed;
            }

            return push;
        }

        /// <summary>
        /// Finds a safe, grounded position near desiredPos where an entity's capsule does not
        /// overlap any solid wall, pillar, building, or prop.
        /// </summary>
        public static Vector3 FindSafeGroundPosition(
            Vector3 desiredPos,
            float capsuleRadius,
            float capsuleHeight,
            Transform ignoreRoot = null,
            float maxSearchRadius = 6.0f)
        {
            if (TryEvaluateSafeSpot(desiredPos, capsuleRadius, capsuleHeight, ignoreRoot, out Vector3 direct))
            {
                return direct;
            }

            float[] radii = { 1.0f, 2.0f, 3.2f, 4.6f, maxSearchRadius };
            const int angleSteps = 10;
            for (int rIdx = 0; rIdx < radii.Length; rIdx++)
            {
                float r = radii[rIdx];
                if (r > maxSearchRadius + 0.01f) continue;

                for (int a = 0; a < angleSteps; a++)
                {
                    float ang = (a * (360f / angleSteps)) * Mathf.Deg2Rad;
                    Vector3 candidate = desiredPos + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                    if (TryEvaluateSafeSpot(candidate, capsuleRadius, capsuleHeight, ignoreRoot, out Vector3 safe))
                    {
                        return safe;
                    }
                }
            }

            // Fallback: at least snap onto ground if available
            if (TrySampleGroundY(desiredPos, ignoreRoot, out float fallbackY))
            {
                return new Vector3(desiredPos.x, fallbackY + 0.06f, desiredPos.z);
            }

            return desiredPos + Vector3.up * 0.1f;
        }

        private static bool TryEvaluateSafeSpot(
            Vector3 candidate,
            float capsuleRadius,
            float capsuleHeight,
            Transform ignoreRoot,
            out Vector3 safePos)
        {
            safePos = candidate;
            if (!TrySampleGroundY(candidate, ignoreRoot, out float groundY))
            {
                return false;
            }

            float r = Mathf.Max(0.15f, capsuleRadius * 0.90f);
            float h = Mathf.Max(r * 2f + 0.1f, capsuleHeight);
            float baseY = groundY + 0.08f;

            Vector3 p1 = new Vector3(candidate.x, baseY + r, candidate.z);
            Vector3 p2 = new Vector3(candidate.x, baseY + h - r, candidate.z);

            int count = Physics.OverlapCapsuleNonAlloc(
                p1, p2, r, OverlapBuffer, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null || col.isTrigger) continue;
                if (ignoreRoot != null && IsSelfCollider(col, ignoreRoot)) continue;

                // Any solid collider overlapping the spawn capsule invalidates this candidate
                return false;
            }

            safePos = new Vector3(candidate.x, groundY + 0.05f, candidate.z);
            return true;
        }

        public static bool TrySampleGroundY(Vector3 pos, Transform ignoreRoot, out float groundY)
        {
            groundY = pos.y;
            Vector3 origin = new Vector3(pos.x, pos.y + 6.0f, pos.z);
            int count = Physics.RaycastNonAlloc(
                origin, Vector3.down, CastBuffer, 26.0f, ~0, QueryTriggerInteraction.Ignore);

            float bestDelta = float.MaxValue;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = CastBuffer[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (ignoreRoot != null && IsSelfCollider(hit.collider, ignoreRoot)) continue;
                if (hit.normal.y < 0.45f) continue;

                // Prefer the walkable surface closest to pos.y (so we don't snap onto a roof far above)
                float delta = Mathf.Abs(hit.point.y - pos.y);
                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    groundY = hit.point.y;
                    found = true;
                }
            }

            return found;
        }

        public const string EnemyHitboxName = "EnemyHitbox";

        /// <summary>
        /// Adds (or refreshes) a dedicated non-blocking trigger bullet hitbox child on an enemy so the
        /// shootable volume matches the visible FBX model (full height, width, and forward weapon/tail
        /// reach) without changing the CharacterController used for movement. Dimensions are given in
        /// world units relative to the enemy root (pivot at the feet) and converted to local space so a
        /// scaled root (e.g. Crystal Stalker at 0.36) still gets the intended world size.
        /// The hitbox ignores collisions with its owner's CharacterController. It is disabled with the
        /// rest of the hierarchy on death (EnemyAnimationController.PlayDeathSequence).
        /// </summary>
        public static BoxCollider EnsureEnemyHitbox(Transform root, Vector3 worldMin, Vector3 worldMax)
        {
            if (root == null) return null;

            Transform existing = root.Find(EnemyHitboxName);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(EnemyHitboxName);
                go.transform.SetParent(root, false);
            }

            go.layer = root.gameObject.layer == 2 ? 0 : root.gameObject.layer;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            if (!go.activeSelf) go.SetActive(true);

            BoxCollider box = go.GetComponent<BoxCollider>();
            if (box == null) box = go.AddComponent<BoxCollider>();

            Vector3 ls = root.lossyScale;
            float sx = Mathf.Max(0.0001f, Mathf.Abs(ls.x));
            float sy = Mathf.Max(0.0001f, Mathf.Abs(ls.y));
            float sz = Mathf.Max(0.0001f, Mathf.Abs(ls.z));

            Vector3 size = worldMax - worldMin;
            Vector3 center = (worldMax + worldMin) * 0.5f;
            box.size = new Vector3(Mathf.Abs(size.x) / sx, Mathf.Abs(size.y) / sy, Mathf.Abs(size.z) / sz);
            box.center = new Vector3(center.x / sx, center.y / sy, center.z / sz);
            // Trigger so the generous weapon/head volume never physically blocks the player,
            // other enemies, or line-of-sight checks that use QueryTriggerInteraction.Ignore.
            // Weapon casts use QueryTriggerInteraction.Collide and accept this named hitbox.
            box.isTrigger = true;
            box.enabled = true;

            CharacterController cc = root.GetComponent<CharacterController>();
            if (cc != null)
            {
                Physics.IgnoreCollision(cc, box, true);
            }
            return box;
        }
    }
}
