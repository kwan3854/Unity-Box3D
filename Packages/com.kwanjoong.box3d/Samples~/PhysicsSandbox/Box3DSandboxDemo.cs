using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Box3D.Samples
{
    /// <summary>
    /// The view of <see cref="SandboxSimulation"/>. Click a body to kick it, or right-click anywhere for a blast. The
    /// running demo allocates nothing. Only the rebuild every 30 seconds does.
    /// </summary>
    public sealed class Box3DSandboxDemo : MonoBehaviour
    {
        private const int VoiceCount = 12;
        private static readonly Vector3 ProbeStart = new Vector3(0f, 7.6f, 0f);
        private const float ProbeRadius = 0.18f, ProbeRange = 9f;

        [SerializeField] private Camera _camera;
        [SerializeField] private Light _sun;
        [SerializeField, Tooltip("Lamp that turns red if the twin simulation ever differs by one bit.")]
        private Transform _twinLamp;
        [SerializeField, Tooltip("Optional. Defaults to the active render pipeline's default material.")]
        private Material _baseMaterial;
        [SerializeField, Range(0f, 1f)] private float _volume = 0.6f;

        private SandboxSimulation _live, _twin;
        private Box3DTransformSync _sync;
        private SandboxLook _look;
        private Transform _stage;
        private ulong _contactCursor;
        private readonly B3uContactEvent[] _contacts = new B3uContactEvent[64];
        private readonly B3uHit[] _probeHits = new B3uHit[4];
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly Transform[] _sparks = new Transform[VoiceCount];
        private Renderer[] _seams;
        private Transform _probe, _beam;
        private int _nextVoice;

        /// <summary>True until the two simulations differ in any byte of any pose or velocity.</summary>
        public bool TwinsMatch { get; private set; } = true;

        /// <summary>Welds broken in this run.</summary>
        public int BrokenSeams { get; private set; }

        private void OnEnable()
        {
            _look = new SandboxLook(_baseMaterial);
            if (_sun != null)
            {
                SandboxLook.Illuminate(_sun);
            }
            for (int i = 0; i < VoiceCount; i++)
            {
                var spark = _look.Create("Spark " + i, SandboxLook.Shape.Ball, SandboxLook.Tint.Accent, transform);
                spark.localScale = Vector3.zero;
                _sparks[i] = spark;
                _voices[i] = spark.gameObject.AddComponent<AudioSource>();
                _voices[i].playOnAwake = false;
                _voices[i].spatialBlend = 0.5f;
            }
            _probe = _look.Create("Probe", SandboxLook.Shape.Ball, SandboxLook.Tint.Ink, transform);
            _probe.localScale = Vector3.one * (2f * ProbeRadius);
            _beam = _look.Create("Beam", SandboxLook.Shape.Block, SandboxLook.Tint.Ink, transform);
            Restart();
        }

        private void OnDisable()
        {
            _live?.Dispose();
            _twin?.Dispose();
            _look.Dispose();
            foreach (Transform child in transform)
            {
                Destroy(child.gameObject);
            }
        }

        /// <summary>Rebuilds both simulations and the stage.</summary>
        public void Restart()
        {
            _live?.Dispose();
            _twin?.Dispose();
            if (_stage != null)
            {
                Destroy(_stage.gameObject);
            }
            _live = new SandboxSimulation();
            _twin = new SandboxSimulation();
            _sync = new Box3DTransformSync(_live.World);
            _contactCursor = 0;
            BrokenSeams = 0;
            TwinsMatch = true;

            _stage = new GameObject("Stage").transform;
            _stage.SetParent(transform, false);
            for (int i = 0; i < _live.Parts.Count; i++)
            {
                SandboxSimulation.Part part = _live.Parts[i];
                SandboxLook.Tint tint = part.IsBarrel ? SandboxLook.Tint.Accent : SandboxLook.TintOf(part.Surface, i);
                Transform view = _look.Create(part.Surface + " " + i,
                    part.IsBarrel ? SandboxLook.Shape.Barrel : SandboxLook.Shape.Block, tint, _stage);
                view.localScale = part.HalfSize * 2f;
                _sync.Bind(part.Body, view);
            }
            ReadOnlySpan<Box3DJointHandle> seams = _live.Seams;
            _seams = new Renderer[seams.Length];
            for (int i = 0; i < seams.Length; i++)
            {
                Transform seam = _look.Create("Seam " + i, SandboxLook.Shape.Block, SandboxLook.Tint.Ink, _stage);
                seam.localScale = new Vector3(0.07f, 0.17f, 2.06f);
                _seams[i] = seam.GetComponent<Renderer>();
            }
        }

        private void FixedUpdate()
        {
            if (_live.IsFinished)
            {
                Restart();
            }
            ReadOnlySpan<B3uBodyState> states = _live.Step(Time.fixedDeltaTime);
            TwinsMatch &= SameBytes(states, _twin.Step(Time.fixedDeltaTime));
            _sync.Capture(states);

            PlayImpacts();
            ShowSeamLoad();
            SweepProbe();
            BrokenSeams += _live.World.ReadBrokenJoints().Length;
        }

        private void Update()
        {
            _sync.Apply((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            float shrink = Mathf.Exp(-9f * Time.deltaTime);
            for (int i = 0; i < _sparks.Length; i++)
            {
                _sparks[i].localScale *= shrink;
            }
            if (_twinLamp != null)
            {
                _look.Paint(_twinLamp, TwinsMatch ? SandboxLook.Tint.Good : SandboxLook.Tint.Accent);
            }

            if (_camera != null && SandboxInput.TryGetPress(out Vector2 pointer, out bool blast))
            {
                Poke(_camera.ScreenPointToRay(pointer), blast);
            }
        }

        // One ray query. Whatever it finds is applied to both twins, so they keep matching.
        private void Poke(Ray ray, bool blast)
        {
            if (!_live.World.Raycast(ray.origin, ray.direction, 100f, out B3uHit hit))
            {
                return;
            }
            if (blast)
            {
                _live.Blast(hit.Point);
                _twin.Blast(hit.Point);
                return;
            }
            Vector3 velocity = (ray.direction + Vector3.up * 0.6f) * 6f;
            _live.Kick(hit.Body.Slot, velocity);
            _twin.Kick(hit.Body.Slot, velocity);
        }

        // Contacts carry both material tags and the approach speed. That is all an impact sound needs.
        private void PlayImpacts()
        {
            int count;
            while ((count = _live.World.ReadContacts(ref _contactCursor, _contacts)) > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    ref readonly B3uContactEvent contact = ref _contacts[i];
                    if (contact.Phase != Box3DContactPhase.Began || contact.NormalSpeed < 0.8f)
                    {
                        continue;
                    }
                    float strength = Mathf.Clamp01(contact.NormalSpeed / 7f);
                    int voice = _nextVoice = (_nextVoice + 1) % VoiceCount;
                    _sparks[voice].position = contact.Point;
                    _sparks[voice].localScale = Vector3.one * Mathf.Lerp(0.15f, 0.6f, strength);
                    // The harder surface has the higher tag and rings loudest.
                    int surface = Mathf.Max(contact.MaterialTagA, contact.MaterialTagB);
                    _voices[voice].clip = _look.ImpactOf((Surface)surface);
                    _voices[voice].volume = strength * strength * _volume;
                    _voices[voice].pitch = 0.85f + 0.05f * (contact.BodyB.Slot % 7);
                    _voices[voice].Play();
                }
            }
        }

        // Seams glow as they near their breaking force and disappear once they fail.
        private void ShowSeamLoad()
        {
            ReadOnlySpan<Box3DJointHandle> joints = _live.Seams;
            for (int i = 0; i < joints.Length; i++)
            {
                bool holds = _live.World.TryGetJointLoad(joints[i], out B3uJointLoad load);
                _seams[i].enabled = holds;
                if (holds)
                {
                    int plank = Mathf.Min(i, joints.Length - 2); // the last seam belongs to the plank on its left
                    _live.World.TryGetState(_live.Parts[4 + plank].Body, out B3uBodyState state);
                    Vector3 edge = Vector3.right * (i == plank ? -0.5f : 0.5f);
                    _seams[i].transform.SetPositionAndRotation(state.Pose.position + state.Pose.rotation * edge, state.Pose.rotation);
                    _look.Heat(_seams[i], load.Force.magnitude / SandboxSimulation.SeamStrength);
                }
            }
        }

        // A sphere patrols above the scene and is swept straight down. Hits arrive nearest first.
        private void SweepProbe()
        {
            Vector3 start = ProbeStart + Vector3.right * (Mathf.Sin(_live.StepCount * 0.008f) * 9f);
            int hits = _live.World.SweepAll(start, ProbeRadius, Vector3.down, ProbeRange, _probeHits);
            float distance = hits > 0 ? _probeHits[0].Fraction * ProbeRange : ProbeRange;
            _probe.position = start + Vector3.down * distance;
            _beam.position = start + Vector3.down * (distance * 0.5f);
            _beam.localScale = new Vector3(0.02f, distance, 0.02f);
        }

        // Handles name their own world, so skip them. Every other byte must agree.
        private static bool SameBytes(ReadOnlySpan<B3uBodyState> a, ReadOnlySpan<B3uBodyState> b)
        {
            bool same = a.Length == b.Length;
            for (int i = 0; same && i < a.Length; i++)
            {
                same = MemoryMarshal.AsBytes(a.Slice(i, 1)).Slice(sizeof(ulong))
                    .SequenceEqual(MemoryMarshal.AsBytes(b.Slice(i, 1)).Slice(sizeof(ulong)));
            }
            return same;
        }
    }
}
