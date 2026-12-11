using UnityEngine;

/// Starts all stems of a song and the original recording on the same audio sample,
/// using Unity's audio clock (PlayScheduled), so they cannot drift apart.
/// P pauses or resumes and R restarts the song.
public class StemPlayer : MonoBehaviour
{
    public AudioSource[] stems;
    public bool playOnStart = true;
    [Tooltip("Small delay so every stem can start at the same audio time")]
    public double startDelay = 0.2;

    void Start()
    {
        if (playOnStart) PlayFromStart();
    }

    void Update()
    {
        if (VisInput.Pressed(KeyCode.P)) AudioListener.pause = !AudioListener.pause;
        if (VisInput.Pressed(KeyCode.R)) PlayFromStart();
    }

    public void PlayFromStart()
    {
        AudioListener.pause = false;
        double startTime = AudioSettings.dspTime + startDelay;

        foreach (AudioSource stem in stems)
        {
            if (stem == null || stem.clip == null) continue;

            stem.Stop();
            stem.PlayScheduled(startTime);
        }
    }
}
