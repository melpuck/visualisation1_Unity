using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Visualization 1: a matrix visualization with four moving circles orbiting a shining sun in the center
/// designed in Blender. It works together with StemPlayer and SpectrumAnalyzer
/// and all three are set up in the Unity Inspector.
///
/// How it works:
///  - There is one circle per stem. From inner to outer: Vocals, Bass, Drums, Other.
///  - Each circle reads the SpectrumAnalyzer on its own stem, so it moves only with that instrument.
///    A circle with no stem uses its frequency range of the full mix (the main SpectrumAnalyzer).
///  - The SpectrumAnalyzer splits the spectrum into 64 bands from 30 to 14000 Hz (log-like spacing)
///    and the band values are normalised between 0 and 1.
///  - Each element of a circle moves with one frequency of its stem. The louder the sound the taller and brighter the shape.
///  - The drum circle reacts to onsets (spectral flux). The other circles follow the loudness.
///  - Each circle has its own colour, shape, surface and motion style (Flow, Pulse, Flutter, Sparkle).
///  - The centre object moves with the bass and the melody. Its glow (and an optional shine halo) follows the music.
///
/// Performance: the elements are not GameObjects. Each circle is drawn with one instanced draw call
/// (Graphics.RenderMeshInstanced) using Custom/InstancedGlowURP.
/// </summary>
public enum InstrumentMotion
{
    Flow,     // the sound moves like a wave around the circle
    Pulse,    // the whole circle moves up and down with the loudness of the sound
    Flutter,  // each element moves with its own frequency and with a soft ripple
    Sparkle   // random elements in the circle jump up and down quickly with the onsets
}

[System.Serializable]
public class InstrumentRing
{
    public string name = "Instrument";
    [Tooltip("Frequency range this circle listens to (Hz)")]
    public float lowHz = 200f, highHz = 2000f;
    [ColorUsage(false, true)] public Color color = Color.white;
    public PrimitiveType shape = PrimitiveType.Cube;
    [FormerlySerializedAs("elementSize")] public float elementSize = 0.16f;
    public float maxHeight = 1.2f;
    [Range(0f, 1f)] public float metallic = 0f;
    [Range(0f, 1f)] public float smoothness = 0.5f;
    [Tooltip("The SpectrumAnalyzer on this instrument's own stem. " +
             "Leave empty to use the frequency range of the full mix.")]
    public SpectrumAnalyzer stem;
    public InstrumentMotion motion = InstrumentMotion.Flow;
    [Tooltip("0 = follows the loudness, 1 = follows the onsets (spectral flux)")]
    [FormerlySerializedAs("onsetWeight")][Range(0f, 1f)] public float onsetWeight = 0.2f;
    [Tooltip("Makes this circle react more (or less). 1 = normal")]
    [Range(0.2f, 3f)] public float gain = 1f;

    public InstrumentRing() { }
    public InstrumentRing(string name, float lowHz, float highHz, Color color, PrimitiveType shape,
        float elementSize, float maxHeight, float metallic, float smoothness, InstrumentMotion motion, float onsetWeight)
    {
        this.name = name; this.lowHz = lowHz; this.highHz = highHz; this.color = color; this.shape = shape;
        this.elementSize = elementSize; this.maxHeight = maxHeight; this.metallic = metallic;
        this.smoothness = smoothness; this.motion = motion; this.onsetWeight = onsetWeight;
    }
}

public class MatrixVisualizer : MonoBehaviour
{
    [Header("Centre")]
    [Tooltip("The sun in the middle (from Blender). It keeps its own texture and only its glow moves with the music.")]
    public Transform centreObject;
    public float centreScale = 1.6f;
    public float centrePulse = 0.3f;
    [Tooltip("Frequency range the centre follows for the melody")]
    public Vector2 melodyRange = new Vector2(500f, 3400f);
    public float melodyPulse = 0.4f;
    [Tooltip("How bright the centre glow gets (only shows if its material has Emission on)")]
    public float centreGlow = 1.5f;
    [Tooltip("Optional: the sun's shine halo (a sphere using Custom/SunShineURP). Its glow moves with the music.")]
    public Renderer centreShine;
    public float shinePulse = 1.2f;

    [Header("Instrument circles")]
    [Tooltip("Inner to outer: Vocals, Bass, Drums, Other. Right-click the header > Use 4-stem preset to fill these in.")]
    public InstrumentRing[] instruments;
    public float instrumentInnerRadius = 4.4f;
    public float instrumentSpacing = 1.1f;
    [Tooltip("Elements per unit of circumference. Lower this if the frame rate drops")]
    [FormerlySerializedAs("elementDensity")] public float elementDensity = 3.5f;
    [Tooltip("Circles slowly turn, alternating direction (degrees per second)")]
    public float ringTurnSpeed = 3f;
    [Range(0f, 1f)] public float dimLevel = 0.12f;
    [Tooltip("Tick to give every circle the same motion style (below) instead of each circle's own Motion")]
    public bool sameMotionForAll = false;
    public InstrumentMotion motionForAll = InstrumentMotion.Flow;
    [Tooltip("Height of the Flutter motion compared to the circle's Max Height")]
    [Range(0.1f, 1.5f)] public float flutterHeight = 0.7f;
    [Tooltip("Height of the Sparkle jumps compared to the circle's Max Height")]
    [Range(0.1f, 1.5f)] public float sparkleHeight = 0.75f;
    [Tooltip("Press M in Play mode to switch every circle to the next motion style")]
    public bool allowMotionKey = true;

    [Header("4-stem preset colours")]
    [Tooltip("Colours the 4-stem preset uses. Change them, then right-click the header > Use 4-stem preset.")]
    [ColorUsage(false, true)] public Color presetVocalsColor = new Color(0.75f, 0.45f, 1f) * 1.8f;
    [ColorUsage(false, true)] public Color presetBassColor = new Color(0.85f, 0.15f, 0.3f) * 1.3f;
    [ColorUsage(false, true)] public Color presetDrumsColor = new Color(1f, 0.55f, 0.2f) * 1.4f;
    [ColorUsage(false, true)] public Color presetOtherColor = new Color(0.3f, 0.9f, 0.6f) * 1.2f;

    [Header("Motion")]
    public float spinSpeed = 4f;
    [Tooltip("Drag Custom/InstancedGlowURP here so it is included in builds. Leave empty in the Editor and it is found by name.")]
    public Shader instancedShader;

    // ---- runtime ----
    /// Many copies of one mesh drawn in a single instanced call, each with its own position and colour.
    class InstancedBatch
    {
        public const int Max = 1023;
        public Mesh mesh;
        public Material material;
        public int count;
        public Vector3[] pos;
        public Quaternion[] rot;
        public Matrix4x4[] matrices;
        public Vector4[] colors;
        public Vector4[] emissions;
        public MaterialPropertyBlock mpb = new MaterialPropertyBlock();

        public InstancedBatch(Mesh mesh, Material material, int count)
        {
            this.mesh = mesh; this.material = material;
            this.count = Mathf.Min(count, Max);
            pos = new Vector3[this.count];
            rot = new Quaternion[this.count];
            matrices = new Matrix4x4[this.count];
            colors = new Vector4[this.count];
            emissions = new Vector4[this.count];
        }

        public void Set(int i, Matrix4x4 parent, Vector3 scale, float lift, Color baseColor, Color emission)
        {
            Vector3 p = pos[i]; p.y += lift;
            matrices[i] = parent * Matrix4x4.TRS(p, rot[i], scale);
            colors[i] = baseColor;
            emissions[i] = emission;
        }

        public void Draw(int layer)
        {
            mpb.SetVectorArray(ID_InstColor, colors);
            mpb.SetVectorArray(ID_InstEmission, emissions);
            var rp = new RenderParams(material)
            {
                matProps = mpb,
                layer = layer,
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = false,
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 10000f)
            };
            Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, count);
        }
    }

    class RingRuntime
    {
        public Transform pivot;
        public InstancedBatch batch;
        public float[] frequencies;
        public float[] sparkleLevel;           // Sparkle: how high each element is jumping right now
        public float[] waveHistory;            // Flow: the last values of the circle, used for the wave
        public int waveHead;
        public float stepAccumulator;
        public float meshHeight;
        public Material ownedMaterial;
    }
    RingRuntime[] _rings;
    Transform _spinner;
    Renderer _centreRenderer;
    Vector3 _centreBaseScale;
    float _bass, _melody;
    MaterialPropertyBlock _mpb, _shineMpb;
    readonly System.Collections.Generic.Dictionary<PrimitiveType, Mesh> _meshes =
        new System.Collections.Generic.Dictionary<PrimitiveType, Mesh>();

    static readonly int ID_BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int ID_Color = Shader.PropertyToID("_Color");
    static readonly int ID_EmissionColor = Shader.PropertyToID("_EmissionColor");
    static readonly int ID_Glow = Shader.PropertyToID("_Glow");
    static readonly int ID_InstColor = Shader.PropertyToID("_InstColor");
    static readonly int ID_InstEmission = Shader.PropertyToID("_InstEmission");

    void Start()
    {
        _mpb = new MaterialPropertyBlock();

        if (instancedShader == null) instancedShader = Shader.Find("Custom/InstancedGlowURP");
        if (instancedShader == null)
        {
            Debug.LogError("MatrixVisualizer: copy InstancedGlowURP.shader into Assets (or drag it into Instanced Shader).");
            enabled = false;
            return;
        }

        _spinner = new GameObject("Spinner").transform;
        _spinner.SetParent(transform, false);

        if (centreObject != null)
        {
            _centreBaseScale = Vector3.one * centreScale;
            _centreRenderer = centreObject.GetComponentInChildren<Renderer>();
        }
        if (instruments == null || instruments.Length == 0) UseFourStemPreset();
        BuildInstrumentRings();
    }

    /// Right-click the MatrixVisualizer header > "Use 4-stem preset". Sets up the four circles
    /// and links each one to its stem SpectrumAnalyzer by GameObject name.
    [ContextMenu("Use 4-stem preset (Vocals, Bass, Drums, Other)")]
    void UseFourStemPreset()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Use 4-stem preset");
#endif
        // One circle per stem, inner to outer: Vocals, Bass, Drums, Other.
        // The drum circle mostly follows onsets (high onsetWeight), the others mostly follow loudness.
        instruments = new[]
        {
            new InstrumentRing("Vocals", 200f, 2500f, presetVocalsColor,
                PrimitiveType.Sphere, 0.22f, 1.7f, 0f, 0.8f, InstrumentMotion.Flow, 0.15f) { gain = 1.5f },
            new InstrumentRing("Bass", 40f, 400f, presetBassColor,
                PrimitiveType.Capsule, 0.22f, 1.4f, 0f, 0.75f, InstrumentMotion.Flow, 0.15f),
            new InstrumentRing("Drums", 40f, 14000f, presetDrumsColor,
                PrimitiveType.Cylinder, 0.2f, 1.2f, 0.8f, 0.6f, InstrumentMotion.Flow, 0.85f),
            new InstrumentRing("Other", 100f, 8000f, presetOtherColor,
                PrimitiveType.Cube, 0.14f, 1.2f, 0.2f, 0.6f, InstrumentMotion.Flow, 0.3f),
        };
        instrumentSpacing = 1.1f;

        string[] stemFor = { "vocal", "bass", "drum", "other" };
        var analysers = FindObjectsByType<SpectrumAnalyzer>(FindObjectsInactive.Include);
        for (int i = 0; i < instruments.Length; i++)
            foreach (var a in analysers)
                if (!a.isMain && a.name.ToLowerInvariant().Contains(stemFor[i])) { instruments[i].stem = a; break; }
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    Mesh MeshFor(PrimitiveType type)
    {
        if (_meshes.TryGetValue(type, out Mesh m)) return m;
        GameObject tmp = GameObject.CreatePrimitive(type);
        m = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);
        _meshes[type] = m;
        return m;
    }

    Material MakeInstancedMaterial(float metallic, float smoothness)
    {
        var mat = new Material(instancedShader) { enableInstancing = true };
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        return mat;
    }

    void BuildInstrumentRings()
    {
        _rings = new RingRuntime[instruments.Length];

        for (int ringIndex = 0; ringIndex < instruments.Length; ringIndex++)
        {
            InstrumentRing inst = instruments[ringIndex];
            var ring = new RingRuntime();
            ring.pivot = new GameObject("Ring_" + inst.name).transform;
            ring.pivot.SetParent(_spinner, false);

            ring.ownedMaterial = MakeInstancedMaterial(inst.metallic, inst.smoothness);

            // Unity's capsule and cylinder meshes are 2 units tall, the other shapes are 1.
            ring.meshHeight = (inst.shape == PrimitiveType.Capsule || inst.shape == PrimitiveType.Cylinder) ? 2f : 1f;

            float radius = instrumentInnerRadius + ringIndex * instrumentSpacing;
            int count = Mathf.Clamp(Mathf.RoundToInt(2f * Mathf.PI * radius * elementDensity), 12, InstancedBatch.Max);
            ring.batch = new InstancedBatch(MeshFor(inst.shape), ring.ownedMaterial, count);
            ring.frequencies = new float[count];
            ring.sparkleLevel = new float[count];
            ring.waveHistory = new float[count / 2 + 1];

            for (int k = 0; k < count; k++)
            {
                float t = (float)k / count;
                Quaternion rot = Quaternion.Euler(0, 360f * t, 0);
                ring.batch.pos[k] = rot * Vector3.forward * radius;
                ring.batch.rot[k] = rot;

                // Give each element one frequency of the circle's range, on a log (musical) scale.
                // The range is mirrored round the circle so there is no seam.
                ring.frequencies[k] = inst.lowHz * Mathf.Pow(inst.highHz / inst.lowHz, Mirror(t));
            }
            _rings[ringIndex] = ring;
        }
    }

    void Update()
    {
        if (_rings == null) return;
        float dt = Time.deltaTime;

        if (allowMotionKey && VisInput.Pressed(KeyCode.M))
        {
            if (sameMotionForAll) motionForAll = (InstrumentMotion)(((int)motionForAll + 1) % 4);
            sameMotionForAll = true;
        }

        _spinner.Rotate(0, spinSpeed * dt, 0, Space.Self);
        _bass = Mathf.Lerp(_bass, SpectrumAnalyzer.bass, 1f - Mathf.Exp(-dt * 14f));

        UpdateInstrumentRings(dt);
        UpdateCentre(SpectrumAnalyzer.kick);
    }

    // Mirror the circle so low frequencies sit at the front and back, highs at the sides: no seam.
    static float Mirror(float t01) => 1f - Mathf.Abs(Mathf.Repeat(t01, 1f) * 2f - 1f);

    // Tones down very bright (HDR) colours so the base colour of the elements stays normal.
    static Color LimitBrightness(Color c) => c.maxColorComponent > 1f ? c / c.maxColorComponent : c;

    // Moves every element of every circle with the music.
    // The numbers in this function (for example 0.5f, 0.7f, 2.5f) were tuned by eye to make the motion look good.
    void UpdateInstrumentRings(float dt)
    {
        float time = Time.time;

        for (int ringIndex = 0; ringIndex < _rings.Length; ringIndex++)
        {
            InstrumentRing inst = instruments[ringIndex];
            RingRuntime ring = _rings[ringIndex];
            int count = ring.batch.count;

            ring.pivot.Rotate(0, ringTurnSpeed * (ringIndex % 2 == 0 ? 1f : -1f) * dt, 0, Space.Self);
            Matrix4x4 parentMatrix = ring.pivot.localToWorldMatrix;
            Color ringBase = LimitBrightness(inst.color) * 0.6f;

            // Loudness level and onsets (spectral flux values) of the whole circle, mixed by onsetWeight.
            SpectrumAnalyzer stem = inst.stem;
            float ringLoudness = stem != null ? stem.LevelIn(inst.lowHz, inst.highHz) : SpectrumAnalyzer.MixLevelIn(inst.lowHz, inst.highHz);
            float ringOnset = stem != null ? stem.OnsetIn(inst.lowHz, inst.highHz) : SpectrumAnalyzer.MixOnsetIn(inst.lowHz, inst.highHz);
            float gainFactor = inst.gain > 0f ? inst.gain : 1f;
            ringLoudness = Mathf.Clamp01(ringLoudness * gainFactor);
            ringOnset = Mathf.Clamp01(ringOnset * gainFactor);
            float ringValue = Mathf.Lerp(ringLoudness, ringOnset, inst.onsetWeight);

            InstrumentMotion motion = sameMotionForAll ? motionForAll : inst.motion;
            if (motion == InstrumentMotion.Flow)
            {
                // New sound enters at the front and moves like a wave around the circle in both ways.
                ring.stepAccumulator += dt * 50f;
                int steps = Mathf.Min((int)ring.stepAccumulator, ring.waveHistory.Length);
                ring.stepAccumulator -= steps;
                for (int st = 0; st < steps; st++)
                {
                    ring.waveHead = (ring.waveHead + 1) % ring.waveHistory.Length;
                    ring.waveHistory[ring.waveHead] = ringValue;
                }
            }

            for (int k = 0; k < count; k++)
            {
                // Loudness and onsets at this element's own frequency.
                float frequency = ring.frequencies[k];
                float elementLoudness = Mathf.Clamp01((stem != null ? stem.LevelAt(frequency) : SpectrumAnalyzer.MixLevelAt(frequency)) * gainFactor);
                float elementOnset = Mathf.Clamp01((stem != null ? stem.OnsetAt(frequency) : SpectrumAnalyzer.MixOnsetAt(frequency)) * gainFactor);
                float elementValue = Mathf.Lerp(elementLoudness, elementOnset, inst.onsetWeight);
                float value;
                float lift = 0f;

                switch (motion)
                {
                    case InstrumentMotion.Flow:
                        {
                            // Flow: each element shows the value from distanceFromFront steps ago, so the sound travels around the circle.
                            int distanceFromFront = k <= count / 2 ? k : count - k;
                            int historyLength = ring.waveHistory.Length;
                            value = elementValue * 0.5f + ring.waveHistory[(ring.waveHead - distanceFromFront + historyLength) % historyLength] * 0.7f;
                            break;
                        }
                    case InstrumentMotion.Pulse:
                        // Pulse: The whole circle moves up and down together with the loudness.
                        value = ringValue * (0.75f + 0.25f * elementValue);
                        break;
                    case InstrumentMotion.Flutter:
                        {
                            // Flutter: Each element follows its own frequency, with a soft ripple and a gentle float up and down.
                            float shaped = Mathf.Sqrt(Mathf.Clamp01(elementValue));
                            float ripple = 0.8f + 0.2f * Mathf.Sin(time * 10f - k * 0.45f);
                            value = shaped * ripple * flutterHeight;
                            lift = Mathf.Sin(time * 4f + k * 0.35f) * 0.1f * shaped;
                            break;
                        }
                    default:
                        { // Sparkle: random elements and their neighbours jump up and down based on the onsets
                            ring.sparkleLevel[k] = Mathf.Max(0f, ring.sparkleLevel[k] - dt * 2.5f);
                            if (Random.value < elementOnset * Mathf.Clamp01(elementLoudness * 2f) * dt * 20f)
                            {
                                float peak = Random.Range(0.6f, 1f);
                                ring.sparkleLevel[k] = Mathf.Max(ring.sparkleLevel[k], peak);
                                int leftNeighbour = (k - 1 + count) % count, rightNeighbour = (k + 1) % count;
                                ring.sparkleLevel[leftNeighbour] = Mathf.Max(ring.sparkleLevel[leftNeighbour], peak * 0.5f);
                                ring.sparkleLevel[rightNeighbour] = Mathf.Max(ring.sparkleLevel[rightNeighbour], peak * 0.5f);
                            }
                            float flash = ring.sparkleLevel[k] * ring.sparkleLevel[k] * (3f - 2f * ring.sparkleLevel[k]);
                            value = Mathf.Max(elementLoudness * 0.35f, flash) * sparkleHeight;
                            break;
                        }
                }
                value = Mathf.Clamp01(value);

                // Louder sound makes the shape taller and brighter.
                float size = inst.elementSize;
                float h = size + value * inst.maxHeight;
                ring.batch.Set(k, parentMatrix, new Vector3(size, h / ring.meshHeight, size), lift,
                             ringBase, inst.color * Mathf.Lerp(dimLevel, 1f, value));
            }
            ring.batch.Draw(gameObject.layer);
        }
    }

    void UpdateCentre(float kick)
    {
        if (centreObject == null) return;

        // Melody: rises fast, falls gently.
        float melody = SpectrumAnalyzer.MixLevelIn(melodyRange.x, melodyRange.y);
        _melody = Mathf.Lerp(_melody, melody, 1f - Mathf.Exp(-Time.deltaTime * (melody > _melody ? 20f : 6f)));

        // The centre object grows and shrinks with the bass and the melody.
        centreObject.localScale = _centreBaseScale * (1f + _bass * centrePulse + _melody * melodyPulse + kick * 0.1f);

        if (centreShine != null)
        {
            _shineMpb ??= new MaterialPropertyBlock();
            _shineMpb.SetFloat(ID_Glow, 0.7f + (_bass * 0.8f + _melody * 0.6f + kick * 0.3f) * shinePulse);
            centreShine.SetPropertyBlock(_shineMpb);
        }

        // The sun keeps its own texture and only its glow follows the bass and the melody.
        if (_centreRenderer != null)
            SetColor(_centreRenderer, Color.white * centreGlow * (0.6f + _melody * 1.2f + _bass * 0.6f), Color.white);
    }

    void SetColor(Renderer r, Color emission, Color baseColor)
    {
        baseColor.a = 1f;
        _mpb.SetColor(ID_BaseColor, baseColor);
        _mpb.SetColor(ID_Color, baseColor);
        _mpb.SetColor(ID_EmissionColor, emission);
        r.SetPropertyBlock(_mpb);
    }

    void OnDestroy()
    {
        if (_rings != null)
            foreach (var ring in _rings)
                if (ring != null && ring.ownedMaterial != null) Destroy(ring.ownedMaterial);
    }
}

