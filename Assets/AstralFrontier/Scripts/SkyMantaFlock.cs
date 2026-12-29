using System.Collections.Generic;
using UnityEngine;

namespace AstralFrontier
{
    /// <summary>
    /// Procedural stylized Alien Sky-Mantas gliding in graceful flocks between
    /// and above the floating islands with organic wing-flapping, banked turns,
    /// undulating tails, and luminous cyan/violet trails.
    /// </summary>
    public class SkyMantaFlock : MonoBehaviour
    {
        [Header("Flock Path Settings")]
        public Vector3 orbitCenter = Vector3.zero;
        public float orbitRadiusX = 48f;
        public float orbitRadiusZ = 38f;
        public float altitude = 24f;
        public float altitudeWave = 3.8f;
        public float orbitSpeed = 0.14f;
        public float figureEightBlend = 0.45f;
        public int flockSize = 4;
        public Color accentColor = new Color(0.22f, 0.92f, 1.0f, 1f);
        public float phaseOffset = 0f;

        private class MantaAgent
        {
            public Transform root;
            public Transform leftWing;
            public Transform rightWing;
            public Transform tail;
            public Vector3 formationOffset;
            public float pathLag;
            public float flapSpeed;
            public float flapPhase;
            public float flapAmplitude;
            public float scale;
            public Vector3 lastPos;
        }

        private readonly List<MantaAgent> _agents = new List<MantaAgent>();
        private float _time;

        private static Mesh _bodyMesh;
        private static Mesh _leftWingMesh;
        private static Mesh _rightWingMesh;
        private static Mesh _tailMesh;
        private static Material _trailMat;

        private Material _bodyMat;
        private Material _wingMat;

        public void InitializeFlock(
            Vector3 center,
            float radiusX,
            float radiusZ,
            float flyAltitude,
            float speed,
            float fig8,
            int count,
            Color color,
            float seedPhase)
        {
            orbitCenter = center;
            orbitRadiusX = Mathf.Max(18f, radiusX);
            orbitRadiusZ = Mathf.Max(18f, radiusZ);
            altitude = flyAltitude;
            orbitSpeed = speed;
            figureEightBlend = Mathf.Clamp01(fig8);
            flockSize = Mathf.Clamp(count, 2, 7);
            accentColor = color;
            phaseOffset = seedPhase;

            EnsureMeshes();
            CreateMaterials();
            SpawnAgents();
        }

        private void OnDestroy()
        {
            if (_bodyMat != null) Destroy(_bodyMat);
            if (_wingMat != null) Destroy(_wingMat);
        }

        private void CreateMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");

            Color darkShell = Color.Lerp(new Color(0.06f, 0.11f, 0.22f, 1f), accentColor, 0.22f);

            _bodyMat = new Material(litShader);
            _bodyMat.name = "SkyMantaBodyMat";
            if (_bodyMat.HasProperty("_BaseColor")) _bodyMat.SetColor("_BaseColor", darkShell);
            if (_bodyMat.HasProperty("_Color")) _bodyMat.SetColor("_Color", darkShell);
            if (_bodyMat.HasProperty("_Metallic")) _bodyMat.SetFloat("_Metallic", 0.35f);
            if (_bodyMat.HasProperty("_Smoothness")) _bodyMat.SetFloat("_Smoothness", 0.78f);
            _bodyMat.EnableKeyword("_EMISSION");
            if (_bodyMat.HasProperty("_EmissionColor")) _bodyMat.SetColor("_EmissionColor", accentColor * 0.9f);

            _wingMat = new Material(litShader);
            _wingMat.name = "SkyMantaWingMat";
            Color wingCol = Color.Lerp(new Color(0.10f, 0.22f, 0.36f, 1f), accentColor, 0.48f);
            if (_wingMat.HasProperty("_BaseColor")) _wingMat.SetColor("_BaseColor", wingCol);
            if (_wingMat.HasProperty("_Color")) _wingMat.SetColor("_Color", wingCol);
            if (_wingMat.HasProperty("_Metallic")) _wingMat.SetFloat("_Metallic", 0.15f);
            if (_wingMat.HasProperty("_Smoothness")) _wingMat.SetFloat("_Smoothness", 0.85f);
            _wingMat.EnableKeyword("_EMISSION");
            if (_wingMat.HasProperty("_EmissionColor")) _wingMat.SetColor("_EmissionColor", accentColor * 1.45f);
        }

        private void SpawnAgents()
        {
            _agents.Clear();

            for (int i = 0; i < flockSize; i++)
            {
                GameObject mantaGo = new GameObject($"SkyManta_{i + 1}");
                mantaGo.transform.SetParent(transform, false);

                float scale = i == 0 ? Random.Range(1.25f, 1.55f) : Random.Range(0.85f, 1.25f);
                mantaGo.transform.localScale = Vector3.one * scale;

                // Body
                GameObject bodyGo = CreateMeshPart("Body", mantaGo.transform, _bodyMesh, _bodyMat);
                bodyGo.transform.localPosition = Vector3.zero;

                // Left & Right articulated wings
                GameObject leftWingGo = CreateMeshPart("LeftWing", mantaGo.transform, _leftWingMesh, _wingMat);
                leftWingGo.transform.localPosition = new Vector3(-0.35f, 0.02f, 0.05f);

                GameObject rightWingGo = CreateMeshPart("RightWing", mantaGo.transform, _rightWingMesh, _wingMat);
                rightWingGo.transform.localPosition = new Vector3(0.35f, 0.02f, 0.05f);

                // Tail ribbon
                GameObject tailGo = CreateMeshPart("TailRibbon", mantaGo.transform, _tailMesh, _wingMat);
                tailGo.transform.localPosition = new Vector3(0f, 0f, -1.35f);

                // Glowing TrailRenderer attached to tail tip
                GameObject trailAnchor = new GameObject("TrailAnchor");
                trailAnchor.transform.SetParent(tailGo.transform, false);
                trailAnchor.transform.localPosition = new Vector3(0f, 0f, -2.2f);
                TrailRenderer tr = trailAnchor.AddComponent<TrailRenderer>();
                tr.time = Random.Range(1.8f, 2.8f);
                tr.minVertexDistance = 0.45f;
                tr.startWidth = 0.24f * scale;
                tr.endWidth = 0.01f;
                tr.sharedMaterial = GetTrailMaterial();
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                tr.receiveShadows = false;

                Gradient grad = new Gradient();
                Color cMid = Color.Lerp(accentColor, new Color(0.55f, 0.35f, 1.0f, 1f), 0.35f);
                grad.SetKeys(
                    new[] {
                        new GradientColorKey(Color.Lerp(accentColor, Color.white, 0.3f), 0f),
                        new GradientColorKey(cMid, 0.55f),
                        new GradientColorKey(accentColor, 1f)
                    },
                    new[] {
                        new GradientAlphaKey(0.75f, 0f),
                        new GradientAlphaKey(0.32f, 0.55f),
                        new GradientAlphaKey(0f, 1f)
                    });
                tr.colorGradient = grad;

                // V-formation / staggered organic offset
                int side = (i % 2 == 0) ? 1 : -1;
                int rank = (i + 1) / 2;
                Vector3 formOffset = i == 0
                    ? Vector3.zero
                    : new Vector3(side * rank * 4.2f, Random.Range(-1.8f, 2.2f), -rank * 3.2f);

                MantaAgent agent = new MantaAgent
                {
                    root = mantaGo.transform,
                    leftWing = leftWingGo.transform,
                    rightWing = rightWingGo.transform,
                    tail = tailGo.transform,
                    formationOffset = formOffset,
                    pathLag = i * 0.11f,
                    flapSpeed = Random.Range(1.65f, 2.35f),
                    flapPhase = Random.Range(0f, Mathf.PI * 2f),
                    flapAmplitude = Random.Range(18f, 26f),
                    scale = scale
                };

                Vector3 startPos = EvaluatePath(phaseOffset - agent.pathLag) + formOffset;
                agent.root.position = startPos;
                agent.lastPos = startPos;
                _agents.Add(agent);
            }
        }

        private GameObject CreateMeshPart(string partName, Transform parent, Mesh mesh, Material mat)
        {
            GameObject go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private void Update()
        {
            if (_agents.Count == 0) return;

            float dt = Time.deltaTime;
            _time += dt;

            for (int i = 0; i < _agents.Count; i++)
            {
                MantaAgent a = _agents[i];
                if (a.root == null) continue;

                float t = phaseOffset + _time * orbitSpeed - a.pathLag;
                Vector3 posNow = EvaluatePath(t);
                Vector3 posAhead = EvaluatePath(t + 0.04f);
                Vector3 posFarAhead = EvaluatePath(t + 0.14f);

                Vector3 forward = (posAhead - posNow).normalized;
                if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                if (right.sqrMagnitude < 0.001f) right = Vector3.right;

                // Apply formation offset in path-local space plus gentle organic bob
                float bob = Mathf.Sin(_time * 1.15f + a.flapPhase) * 0.65f;
                Vector3 targetPos = posNow
                    + right * a.formationOffset.x
                    + Vector3.up * (a.formationOffset.y + bob)
                    + forward * a.formationOffset.z;

                a.root.position = targetPos;

                // Compute smooth turn banking
                Vector3 futureForward = (posFarAhead - posAhead).normalized;
                float turnCross = Vector3.Cross(forward, futureForward).y;
                float bankAngle = Mathf.Clamp(-turnCross * 185f, -34f, 34f);

                Quaternion lookRot = Quaternion.LookRotation(forward, Vector3.up);
                a.root.rotation = Quaternion.Slerp(
                    a.root.rotation,
                    lookRot * Quaternion.Euler(0f, 0f, bankAngle),
                    Mathf.Clamp01(dt * 4.5f));

                // Graceful organic wing-flapping
                float flap = Mathf.Sin(_time * a.flapSpeed * Mathf.PI * 2f + a.flapPhase);
                float wingAngle = flap * a.flapAmplitude;
                a.leftWing.localRotation = Quaternion.Euler(0f, 0f, wingAngle);
                a.rightWing.localRotation = Quaternion.Euler(0f, 0f, -wingAngle);

                // Undulating tail ribbon
                float tailSway = Mathf.Sin(_time * a.flapSpeed * Mathf.PI * 2f + a.flapPhase - 0.85f) * 14f;
                float tailPitch = Mathf.Cos(_time * a.flapSpeed * Mathf.PI * 2f + a.flapPhase - 0.6f) * 8f;
                a.tail.localRotation = Quaternion.Euler(tailPitch, tailSway, 0f);

                a.lastPos = targetPos;
            }
        }

        private Vector3 EvaluatePath(float t)
        {
            // Blends wide ellipse with graceful Lissajous figure-8 weaving between islands
            float x = Mathf.Sin(t) * orbitRadiusX;
            float zEllipse = Mathf.Cos(t) * orbitRadiusZ;
            float zFig8 = Mathf.Sin(t * 2f) * orbitRadiusZ * 0.72f;
            float z = Mathf.Lerp(zEllipse, zFig8, figureEightBlend);
            float y = altitude + Mathf.Sin(t * 1.7f + 0.5f) * altitudeWave;
            return orbitCenter + new Vector3(x, y, z);
        }

        private static Material GetTrailMaterial()
        {
            if (_trailMat != null) return _trailMat;
            _trailMat = AstralVFX.GetAdditiveParticleMaterial();
            return _trailMat;
        }

        private static void EnsureMeshes()
        {
            if (_bodyMesh != null) return;
            _bodyMesh = BuildDiamondBodyMesh();
            _leftWingMesh = BuildWingMesh(-1f);
            _rightWingMesh = BuildWingMesh(1f);
            _tailMesh = BuildTailMesh();
        }

        private static Mesh BuildDiamondBodyMesh()
        {
            Mesh m = new Mesh { name = "SkyManta_Body" };
            Vector3[] verts =
            {
                new Vector3(0f, 0.04f, 1.85f),    // 0: nose
                new Vector3(-0.55f, 0f, 0.15f),   // 1: left shoulder
                new Vector3(0.55f, 0f, 0.15f),    // 2: right shoulder
                new Vector3(0f, 0.24f, 0.25f),    // 3: dorsal ridge
                new Vector3(0f, -0.14f, 0.20f),   // 4: ventral keel
                new Vector3(0f, 0.0f, -1.45f)     // 5: tail root
            };
            int[] tris =
            {
                // Top faces
                0, 3, 1,   0, 2, 3,
                1, 3, 5,   3, 2, 5,
                // Bottom faces
                0, 1, 4,   0, 4, 2,
                1, 5, 4,   4, 5, 2
            };
            m.vertices = verts;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildWingMesh(float sideSign)
        {
            Mesh m = new Mesh { name = sideSign < 0f ? "SkyManta_LeftWing" : "SkyManta_RightWing" };
            // Swept manta wing extending along X * sideSign
            Vector3[] verts =
            {
                new Vector3(0f, 0.06f, 0.85f),                // 0: root front
                new Vector3(0f, 0.02f, -0.85f),               // 1: root back
                new Vector3(sideSign * 1.45f, 0.05f, 0.35f),  // 2: mid leading
                new Vector3(sideSign * 1.25f, 0.0f, -0.60f),  // 3: mid trailing
                new Vector3(sideSign * 3.15f, 0.08f, -0.45f), // 4: swept wingtip
                new Vector3(0f, -0.05f, 0.10f)                // 5: root underside
            };

            List<int> tris = new List<int>();
            if (sideSign > 0f)
            {
                // Right wing top & double-sided underside
                AddDoubleSidedTri(tris, 0, 2, 1);
                AddDoubleSidedTri(tris, 2, 3, 1);
                AddDoubleSidedTri(tris, 2, 4, 3);
            }
            else
            {
                AddDoubleSidedTri(tris, 0, 1, 2);
                AddDoubleSidedTri(tris, 2, 1, 3);
                AddDoubleSidedTri(tris, 2, 3, 4);
            }

            m.vertices = verts;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildTailMesh()
        {
            Mesh m = new Mesh { name = "SkyManta_Tail" };
            Vector3[] verts =
            {
                new Vector3(-0.18f, 0.02f, 0f),
                new Vector3(0.18f, 0.02f, 0f),
                new Vector3(-0.08f, 0f, -1.25f),
                new Vector3(0.08f, 0f, -1.25f),
                new Vector3(0f, 0f, -2.55f)
            };
            List<int> tris = new List<int>();
            AddDoubleSidedTri(tris, 0, 1, 2);
            AddDoubleSidedTri(tris, 1, 3, 2);
            AddDoubleSidedTri(tris, 2, 3, 4);
            m.vertices = verts;
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static void AddDoubleSidedTri(List<int> tris, int a, int b, int c)
        {
            tris.Add(a); tris.Add(b); tris.Add(c);
            tris.Add(a); tris.Add(c); tris.Add(b);
        }
    }
}
