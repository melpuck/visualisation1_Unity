using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Real-time audio analysis used by MatrixVisualizer (Visualization 1).
/// Each stem has its own SpectrumAnalyzer and one more (Is Main ticked) listens to the full mix.
///
/// Every frame it:
///  - takes the spectrum with an FFT (2048 points, Blackman-Harris window),
///  - splits it into 64 bands from 30 to 14000 Hz
///  - compresses each band with a square root and auto-levels it, so quiet and loud songs both give values from 0 to 1,
///  - smooths neighbouring bands, and lets values rise fast and fall slowly,
///  - measures onsets per band with spectral flux (how much a band's energy changed since the last frame),
///  - gives the bass level and a "kick" pulse on beats. This is used by the center object.
///
/// All values are normalised 0 to 1. The main analyser publishes its values as statics (for the centre object).
/// The stem analysers are read per instance (isMain should be unticked), so each circle only hears its own stem.
/// </summary>
public class SpectrumAnalyzer : MonoBehaviour
{
    public const int BandCount = 64;

    [Header("Audio")]
    public AudioSource audioSource;
    [Tooltip("Publish to the static values (bands, bass, kick...). Tick on exactly one analyser; untick on stem analysers.")]
    public bool isMain = true;
    [Tooltip("Analyse everything you hear (all AudioSources mixed) instead of one AudioSource. Use this on the main analyser when playing stems.")]
    public bool listenToWholeMix = false;
    [Tooltip("Ignore sound quieter than this, so a silent instrument stays still instead of its tiny reverb tail being amplified")]
    public float noiseFloor = 0.01f;
    [Tooltip("Stems only (Is Main unticked): anything quieter than this fraction of the stem's loudest moment counts as silence. " +
             "Stops a circle moving from faint leakage when its instrument isn't playing. Raise if it still moves, lower if it misses quiet parts.")]
    [Range(0f, 0.5f)] public float stemSilenceGate = 0.25f;
    [Tooltip("Learns the steady background noise in each frequency band and subtracts it, so only sound louder " +
             "than the background moves the visuals. 0 = off, 1 = subtract the measured noise, 2 = subtract twice as much.")]
    [Range(0f, 3f)] public float backgroundRemoval = 1.5f;
    [Tooltip("FFT size = 2^value. 11 = 2048 gives good bass detail")]
    [Range(9, 13)] public int fftSizePower = 11;
    public FFTWindow fftWindow = FFTWindow.BlackmanHarris;
    public float minFrequency = 30f;
    public float maxFrequency = 14000f;

    [Header("Response")]
    [Tooltip("How quickly values rise on a hit (1 = instant)")]
    [Range(0.05f, 1f)] public float attack = 0.6f;
    [Tooltip("How slowly values fall back after a hit (higher = smoother, floatier)")]
    [Range(0f, 0.99f)] public float release = 0.88f;
    [Tooltip("How quickly the auto-level forgets a loud peak (seconds)")]
    public float autoLevelTime = 6f;
    [Tooltip("Blend between auto-levelling each band separately (1) or the whole spectrum together (0)")]
    [Range(0f, 1f)] public float perBandLevelling = 0.5f;
    [Tooltip("Blur across neighbouring bands (0 = sharp, 3 = very smooth)")]
    [Range(0, 3)] public int bandSmoothing = 2;
    [Tooltip("Upper edge of the bass range in Hz")]
    public float bassCutoff = 150f;
    [Tooltip("How far above its recent average the bass must jump to count as a kick")]
    public float kickThreshold = 1.35f;
    [Tooltip("Boost or soften parts of the spectrum: left = lows, right = highs, 1 = unchanged. Draw it in the Inspector.")]
    public AnimationCurve balanceCurve = AnimationCurve.Linear(0f, 1f, 1f, 1f);
    [Tooltip("Gain on onsets (spectral flux). Higher = more sensitive to new notes and hits")]
    [FormerlySerializedAs("onsetGain")] public float onsetGain = 4f;
    [Tooltip("How fast an onset fades (per second)")]
    [FormerlySerializedAs("onsetFade")] public float onsetFade = 3f;

    // ---- outputs (0..1) ----
    public static float[] bands = new float[BandCount];
    public static float bass, kick;
    // Onsets per band (spectral flux, 0..1): jumps when a new note or hit starts, then fades.
    // Sustained notes score low here, while drum hits score high.
    public static float[] onsets = new float[BandCount];
    static float s_mainMinHz = 30f, s_mainMaxHz = 14000f;

    float[] _spectrum;
    float[] _rawLevels = new float[BandCount];
    float[] _levels = new float[BandCount];
    float[] _bandPeak = new float[BandCount];
    int[] _binStart = new int[BandCount];
    int[] _binEnd = new int[BandCount];
    float[] _bandCentreHz = new float[BandCount];
    float _globalPeak = 1e-4f;
    float _songPeak = 1e-4f;   // loudest this song has been recently 
    float _bassAverage;
    float[] _previousLevels = new float[BandCount];
    float[] _noiseLevels = new float[BandCount];
    // ---- per-instance outputs used for stems ----
    readonly float[] _bands = new float[BandCount];
    readonly float[] _onsets = new float[BandCount];
    float _kick;

    void Reset() => audioSource = GetComponent<AudioSource>();

    void Start()
    {
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        // Stems: always listen to the AudioSource on this same object. If a stem object was made by
        // duplicating another, its Audio Source field still points at the original's track, so every
        // circle would hear the same stem.
        if (!isMain)
        {
            var own = GetComponent<AudioSource>();
            if (own != null && audioSource != own)
            {
                Debug.LogWarning("SpectrumAnalyzer on '" + name + "' was listening to '" +
                                 (audioSource != null ? audioSource.name : "nothing") + "'. Switched it to its own Audio Source.", this);
                audioSource = own;
            }
        }
        _spectrum = new float[1 << fftSizePower];

        // Band edges in Hz, spaced on a log scale so each band covers the same musical interval.
        int fftSize = _spectrum.Length;
        if (isMain) { s_mainMinHz = minFrequency; s_mainMaxHz = maxFrequency; }
        float nyquist = AudioSettings.outputSampleRate * 0.5f;
        for (int band = 0; band < BandCount; band++)
        {
            float lowEdgeHz = minFrequency * Mathf.Pow(maxFrequency / minFrequency, (float)band / BandCount);
            float highEdgeHz = minFrequency * Mathf.Pow(maxFrequency / minFrequency, (float)(band + 1) / BandCount);
            // Which FFT bins belong to this band.
            _binStart[band] = Mathf.Clamp(Mathf.FloorToInt(lowEdgeHz / nyquist * fftSize), 0, fftSize - 1);
            _binEnd[band] = Mathf.Clamp(Mathf.Max(_binStart[band] + 1, Mathf.CeilToInt(highEdgeHz / nyquist * fftSize)), 1, fftSize);
            _bandCentreHz[band] = Mathf.Sqrt(lowEdgeHz * highEdgeHz);
            _bandPeak[band] = 1e-4f;
        }
    }

    void Update()
    {
        if (_spectrum == null) return;

        if (listenToWholeMix)
            AudioListener.GetSpectrumData(_spectrum, 0, fftWindow);
        else if (audioSource != null && audioSource.isPlaying)
            audioSource.GetSpectrumData(_spectrum, 0, fftWindow);
        else
            System.Array.Clear(_spectrum, 0, _spectrum.Length);

        float dt = Time.deltaTime;
        float levelDecay = Mathf.Exp(-dt / Mathf.Max(0.1f, autoLevelTime));
        float frameMax = 0f;

        // 1. Raw band levels from the FFT bins, compressed with a square root.
        for (int band = 0; band < BandCount; band++)
        {
            float binSum = 0f, binMax = 0f;
            for (int i = _binStart[band]; i < _binEnd[band]; i++) { binSum += _spectrum[i]; binMax = Mathf.Max(binMax, _spectrum[i]); }
            float average = binSum / (_binEnd[band] - _binStart[band]);
            // Mix of the average and the loudest bin, then square root so quiet sounds still show.
            float level = Mathf.Sqrt(Mathf.Lerp(average, binMax, 0.5f));

            // Background noise: follows the quietest level of each band drops down fast, goes up again slowly.
            if (backgroundRemoval > 0f)
            {
                _noiseLevels[band] = level < _noiseLevels[band] ? Mathf.Lerp(_noiseLevels[band], level, 1f - Mathf.Exp(-dt * 8f))
                                          : _noiseLevels[band] + (level - _noiseLevels[band]) * (1f - Mathf.Exp(-dt * 0.05f));
                level = Mathf.Max(0f, level - _noiseLevels[band] * backgroundRemoval);
            }
            _rawLevels[band] = level;
            frameMax = Mathf.Max(frameMax, level);

            _bandPeak[band] = Mathf.Max(level, _bandPeak[band] * levelDecay, 1e-4f);
        }
        _globalPeak = Mathf.Max(frameMax, _globalPeak * levelDecay, 1e-4f);
        _songPeak = Mathf.Max(frameMax, _songPeak * Mathf.Exp(-dt / 60f), 1e-4f);
        // Stems: when the instrument is resting, treat leftover leakage as silence instead of amplifying it.
        bool silent = !isMain && frameMax < _songPeak * stemSilenceGate;

        // 2. Auto-level (normalise) each band to 0..1.
        for (int band = 0; band < BandCount; band++)
        {
            float reference = Mathf.Max(Mathf.Lerp(_globalPeak, _bandPeak[band], perBandLevelling), noiseFloor);
            // Stems: never make quiet parts as tall as the loudest parts of the song.
            if (!isMain) reference = Mathf.Max(reference, _songPeak * 0.3f);
            float normalized = Mathf.Clamp01(_rawLevels[band] / reference);
            normalized = Mathf.Clamp01(normalized * (balanceCurve != null && balanceCurve.length > 0 ? balanceCurve.Evaluate((float)band / (BandCount - 1)) : 1f));
            // Smoothstep curve: quiet values stay calm and loud values stand out more.
            _levels[band] = silent ? 0f : normalized * normalized * (3f - 2f * normalized);
        }

        // 3. Smooth neighbouring bands so the shape flows.
        for (int pass = 0; pass < bandSmoothing; pass++)
        {
            for (int band = 0; band < BandCount; band++)
            {
                float left = _levels[Mathf.Max(0, band - 1)], right = _levels[Mathf.Min(BandCount - 1, band + 1)];
                _rawLevels[band] = (left + 2f * _levels[band] + right) * 0.25f;
            }
            System.Array.Copy(_rawLevels, _levels, BandCount);
        }

        // 3b. Onsets (spectral flux): how much each band jumped since the last frame.
        float onsetDecay = dt * onsetFade;
        for (int band = 0; band < BandCount; band++)
        {
            float onset = Mathf.Max(0f, _levels[band] - _previousLevels[band]) * onsetGain;
            _previousLevels[band] = _levels[band];
            _onsets[band] = Mathf.Max(Mathf.Clamp01(onset), _onsets[band] - onsetDecay);
        }

        // 4. Values rise fast (attack) and fall slowly (release).
        // "dt * 60f" keeps the speed the same no matter the frame rate.
        float releaseLerp = 1f - Mathf.Pow(release, dt * 60f);
        float attackLerp = 1f - Mathf.Pow(1f - attack, dt * 60f);
        float bassSum = 0;
        int bassBandCount = 0;
        for (int band = 0; band < BandCount; band++)
        {
            float target = _levels[band];
            _bands[band] = Mathf.Lerp(_bands[band], target, target > _bands[band] ? attackLerp : releaseLerp);

            if (_bandCentreHz[band] < bassCutoff) { bassSum += _bands[band]; bassBandCount++; }
        }

        float bassLevel = bassBandCount > 0 ? bassSum / bassBandCount : 0f;

        // 5. Kick: the bass jumps well above its recent average.
        _bassAverage = Mathf.Lerp(_bassAverage, bassLevel, 1f - Mathf.Exp(-dt * 3f));
        if (bassLevel > _bassAverage * kickThreshold && bassLevel > 0.25f)
            _kick = 1f;
        else
            _kick = Mathf.Max(0f, _kick - dt * 4f);

        if (isMain)
        {
            System.Array.Copy(_bands, bands, BandCount);
            System.Array.Copy(_onsets, onsets, BandCount);
            bass = bassLevel; kick = _kick;
        }
    }

    // ---- per-instance lookups for stems ----
    // Turns a frequency in Hz into a band number (with decimals, so it can be between two bands).
    float BandIndex(float hz)
    {
        float t = Mathf.Log(Mathf.Max(hz, 1f) / minFrequency) / Mathf.Log(maxFrequency / minFrequency);
        return Mathf.Clamp(t * BandCount - 0.5f, 0f, BandCount - 1);
    }

    /// This analyser's loudness (0..1) at a frequency in Hz.
    public float LevelAt(float hz) => Interpolate(_bands, BandIndex(hz));
    /// This analyser's onset strength (0..1) at a frequency in Hz.
    public float OnsetAt(float hz) => Interpolate(_onsets, BandIndex(hz));
    /// This analyser's average loudness across a range.
    public float LevelIn(float lowHz, float highHz) => Average(_bands, BandIndex(lowHz), BandIndex(highHz));
    /// This analyser's average onset strength across a range.
    public float OnsetIn(float lowHz, float highHz) => Average(_onsets, BandIndex(lowHz), BandIndex(highHz));

    static float MixBandIndex(float hz)
    {
        float t = Mathf.Log(Mathf.Max(hz, 1f) / s_mainMinHz) / Mathf.Log(s_mainMaxHz / s_mainMinHz);
        return Mathf.Clamp(t * BandCount - 0.5f, 0f, BandCount - 1);
    }

    // Reads a value between two bands, so the result changes smoothly.
    static float Interpolate(float[] values, float index)
    {
        int lower = (int)index;
        int upper = Mathf.Min(lower + 1, BandCount - 1);
        return Mathf.Lerp(values[lower], values[upper], index - lower);
    }

    /// Full mix: loudness (0..1) at a frequency in Hz.
    public static float MixLevelAt(float hz) => Interpolate(bands, MixBandIndex(hz));

    /// Full mix: onset strength (0..1) at a frequency in Hz.
    public static float MixOnsetAt(float hz) => Interpolate(onsets, MixBandIndex(hz));

    /// Full mix: average loudness (0..1) across a frequency range in Hz.
    public static float MixLevelIn(float lowHz, float highHz) => MixAverage(bands, lowHz, highHz);

    /// Full mix: average onset strength (0..1) across a frequency range in Hz.
    public static float MixOnsetIn(float lowHz, float highHz) => MixAverage(onsets, lowHz, highHz);

    static float MixAverage(float[] values, float lowHz, float highHz) =>
        Average(values, MixBandIndex(lowHz), MixBandIndex(highHz));

    static float Average(float[] values, float fromIndex, float toIndex)
    {
        int first = Mathf.FloorToInt(fromIndex);
        int last = Mathf.CeilToInt(toIndex);
        float binSum = 0f;
        for (int i = first; i <= last; i++) binSum += values[i];
        return binSum / (last - first + 1);
    }
}
