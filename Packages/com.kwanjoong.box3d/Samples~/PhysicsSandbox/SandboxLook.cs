using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Box3D.Samples
{
    /// <summary>
    /// Meshes, colours, light levels and impact sounds made in code, so the sample ships no assets and looks alike in
    /// the built-in pipeline and URP. Nothing here is needed to use Box3D.
    /// </summary>
    internal sealed class SandboxLook : IDisposable
    {
        public enum Shape { Block, Ball, Barrel }
        public enum Tint { Paper, Ink, Slate, Wood, WoodLight, Accent, AccentDark, Good }

        private static readonly Color[] Palette =
        {
            Hex(0xEDEAE3), Hex(0x23272D), Hex(0x59616B), Hex(0xC08A55), Hex(0xD9B283), Hex(0xE0401F), Hex(0x8E1F0C), Hex(0x3F9A62)
        };

        private const int SampleRate = 44100;
        private readonly List<Object> _owned = new List<Object>();
        private readonly Mesh[] _meshes = new Mesh[3];
        private readonly Material[] _materials = new Material[Palette.Length];
        private AudioClip[] _impacts;
        private Light _sun;
        private bool _lit;
        private float _intensity;
        private AmbientMode _ambient;
        private Color _sky, _equator, _ground;
        private readonly MaterialPropertyBlock _heat = new MaterialPropertyBlock();
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), LegacyColor = Shader.PropertyToID("_Color");

        public void Initialize(Material baseMaterial)
        {
            GameObject cube = null, ball = null;
            try
            {
                cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _meshes[(int)Shape.Block] = cube.GetComponent<MeshFilter>().sharedMesh;
                _meshes[(int)Shape.Ball] = ball.GetComponent<MeshFilter>().sharedMesh;
                _meshes[(int)Shape.Barrel] = Own(BarrelMesh());
                if (baseMaterial == null && GraphicsSettings.currentRenderPipeline != null)
                {
                    baseMaterial = GraphicsSettings.currentRenderPipeline.defaultMaterial;
                }
                if (baseMaterial == null)
                {
                    baseMaterial = cube.GetComponent<Renderer>().sharedMaterial;
                }
            }
            finally
            {
                Object.Destroy(cube);
                Object.Destroy(ball);
            }

            for (int i = 0; i < _materials.Length; i++)
            {
                Material material = Own(new Material(baseMaterial) { name = ((Tint)i).ToString(), color = Palette[i] });
                material.SetFloat("_Glossiness", 0.15f); // built-in
                material.SetFloat("_Smoothness", 0.15f); // URP and HDRP
                _materials[i] = material;
            }
            _impacts = new[]
            {
                Impact("Ground", 0.18f, 0.7f, 95f, 160f),
                Impact("Stone", 0.16f, 0.5f, 210f, 640f, 1150f),
                Impact("Wood", 0.22f, 0.25f, 190f, 430f, 780f),
                Impact("Metal", 0.7f, 0.08f, 412f, 1130f, 2210f, 3640f)
            };
        }

        public static Tint TintOf(Surface surface, int index) => surface switch
        {
            Surface.Ground => Tint.Paper,
            Surface.Stone => Tint.Slate,
            _ => index % 2 == 0 ? Tint.Wood : Tint.WoodLight
        };

        public AudioClip ImpactOf(Surface surface) => _impacts[(int)surface];

        public Transform Create(string name, Shape shape, Tint tint, Transform parent)
        {
            var view = new GameObject(name);
            view.transform.SetParent(parent, false);
            view.AddComponent<MeshFilter>().sharedMesh = _meshes[(int)shape];
            var renderer = view.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = shape == Shape.Barrel
                ? new[] { _materials[(int)tint], _materials[(int)Tint.AccentDark] }
                : new[] { _materials[(int)tint] };
            return view.transform;
        }

        public void Paint(Renderer view, Tint tint) => view.sharedMaterial = _materials[(int)tint];

        /// <summary>Ink at rest, accent at the breaking point.</summary>
        public void Heat(Renderer view, float amount)
        {
            Color color = Color.Lerp(Palette[(int)Tint.Ink], Palette[(int)Tint.Accent], amount);
            _heat.SetColor(BaseColor, color);
            _heat.SetColor(LegacyColor, color);
            view.SetPropertyBlock(_heat);
        }

        /// <summary>Light levels tuned for paper-white ground. The numbers a scene stores would only suit one project setup.</summary>
        public void Illuminate(Light sun)
        {
            _sun = sun;
            _intensity = sun.intensity;
            _ambient = RenderSettings.ambientMode;
            _sky = RenderSettings.ambientSkyColor;
            _equator = RenderSettings.ambientEquatorColor;
            _ground = RenderSettings.ambientGroundColor;
            _lit = true;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            bool scriptable = GraphicsSettings.currentRenderPipeline != null;
            float normalization = 1f;
#if UNITY_7000_0_OR_NEWER
            if (scriptable)
            {
                normalization = Mathf.PI; // Unity 7's URP divides diffuse light by pi, earlier versions do not
            }
#endif
            // URP reads the intensity as linear, but GraphicsSettings.lightsUseLinearIntensity only says so after its first frame.
            float intensity = (linear ? 0.8f : 0.7f) * normalization;
            sun.intensity = linear && !scriptable ? Mathf.LinearToGammaSpace(intensity) : intensity;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            float level = linear ? Mathf.LinearToGammaSpace(0.285f * normalization) : 0.44f * normalization;
            RenderSettings.ambientSkyColor = new Color(level, level * 1.02f, level * 1.08f);
            RenderSettings.ambientEquatorColor = new Color(level * 0.95f, level * 0.93f, level * 0.92f);
            RenderSettings.ambientGroundColor = new Color(level * 0.7f, level * 0.66f, level * 0.62f);
        }

        public void Dispose()
        {
            if (_lit)
            {
                if (_sun != null)
                {
                    _sun.intensity = _intensity;
                }
                RenderSettings.ambientMode = _ambient;
                RenderSettings.ambientSkyColor = _sky;
                RenderSettings.ambientEquatorColor = _equator;
                RenderSettings.ambientGroundColor = _ground;
                _lit = false;
            }
            foreach (Object owned in _owned)
            {
                Object.Destroy(owned);
            }
        }

        private T Own<T>(T asset) where T : Object
        {
            _owned.Add(asset);
            return asset;
        }

        // Unit cylinder with the 12 flat sides of Box3D's cylinder hull. The second submesh alternates so spin is visible.
        private static Mesh BarrelMesh()
        {
            const int sides = 12;
            var vertices = new List<Vector3>();
            var light = new List<int>();
            var dark = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a = i * 2f * Mathf.PI / sides, b = (i + 1) * 2f * Mathf.PI / sides;
                Vector3 from = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.5f, to = new Vector3(Mathf.Cos(b), 0f, Mathf.Sin(b)) * 0.5f;
                Vector3 up = Vector3.up * 0.5f;
                List<int> side = i % 6 == 0 ? dark : light, cap = i % 6 < 3 ? light : dark;
                Face(side, from - up, from + up, to + up, to - up);
                Face(cap, up, to + up, from + up);
                Face(cap, -up, from - up, to - up);
            }
            var mesh = new Mesh { name = "Barrel", subMeshCount = 2 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(light, 0);
            mesh.SetTriangles(dark, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            void Face(List<int> triangles, params Vector3[] corners)
            {
                for (int i = 2; i < corners.Length; i++)
                {
                    triangles.Add(vertices.Count);
                    triangles.Add(vertices.Count + i - 1);
                    triangles.Add(vertices.Count + i);
                }
                vertices.AddRange(corners);
            }
        }

        // A struck object is a few decaying sine modes and a click of noise.
        private AudioClip Impact(string name, float seconds, float noise, params float[] modes)
        {
            var random = new System.Random(name.Length);
            var samples = new float[(int)(seconds * 1.5f * SampleRate)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)SampleRate, sum = 0f;
                for (int m = 0; m < modes.Length; m++)
                {
                    sum += Mathf.Sin(2f * Mathf.PI * modes[m] * t) * Mathf.Exp(-t * 6f * (m + 1) / seconds) / (m + 1);
                }
                float click = (float)(random.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 220f) * noise;
                samples[i] = Mathf.Clamp((sum * 0.55f + click) * Mathf.Min(1f, t * 2000f), -1f, 1f);
            }
            AudioClip clip = Own(AudioClip.Create(name, samples.Length, 1, SampleRate, false));
            clip.SetData(samples, 0);
            return clip;
        }

        private static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    }
}
