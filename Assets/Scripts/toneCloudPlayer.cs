using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class toneCloudPlayer : MonoBehaviour
{
    [Header("Cloud Settings")]
    public float toneGain = 0.06f;
    public float toneFadeIn = 0.03f;
    public float toneDuration = 0.2f;
    public float baseFrequency = 440f;
    public float pulseRate = 3f;     // steady 440 Hz tones per second
    public float randomRate = 8f;    // scattered tones per second
    public float minOctaveOffset = 0.3f;
    public float maxOctaveOffset = 1.5f;

    private AudioSource audioSource;
    private AudioClip cloudClip;
    private float[] samples;
    private int sampleRate;
    private bool pausedWithGame;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
    }

    /// <summary>Play the inter-round tones, including the last tone's fade.</summary>
    public void playToneCloud(float duration)
    {
        stopCloud();
        if (!isActiveAndEnabled || duration <= 0f || toneDuration <= 0f) return;

        int rate = AudioSettings.outputSampleRate;
        if (rate <= 0) rate = 44100;
        int sampleCount = Mathf.CeilToInt((duration + toneDuration) * rate);

        // WebGL does not run OnAudioFilterRead. Fill a complete, non-streaming
        // clip instead, using the same square waves and envelopes on all platforms.
        if (cloudClip == null || sampleRate != rate || samples.Length != sampleCount)
        {
            if (cloudClip != null) Destroy(cloudClip);
            sampleRate = rate;
            samples = new float[sampleCount];
            cloudClip = AudioClip.Create("Tone cloud", sampleCount, 1, sampleRate, false);
        }
        else
        {
            System.Array.Clear(samples, 0, samples.Length);
        }

        if (pulseRate > 0f)
            for (int index = 0; index < Mathf.CeilToInt(duration * pulseRate); index++)
                addTone(baseFrequency, index / (double)pulseRate);

        if (randomRate > 0f)
            for (int index = 0; index < Mathf.CeilToInt(duration * randomRate); index++)
            {
                float sign = Random.value < 0.5f ? -1f : 1f;
                float octave = minOctaveOffset + Random.value * (maxOctaveOffset - minOctaveOffset);
                addTone(baseFrequency * Mathf.Pow(2f, sign * octave), index / (double)randomRate);
            }

        // WebGL requires replacing the whole clip, starting at offset zero.
        if (!cloudClip.SetData(samples, 0))
        {
            Debug.LogError("Tone cloud audio could not be prepared.", this);
            return;
        }
        audioSource.clip = cloudClip;
        audioSource.Play();
        pauseWithGame();
    }

    private void addTone(float frequency, double startTime)
    {
        double dt = 1.0 / sampleRate;
        double phase = 0;
        float fadeIn = Mathf.Clamp(toneFadeIn, 0f, toneDuration);
        int firstSample = (int)System.Math.Ceiling(startTime * sampleRate);
        int endSample = System.Math.Min(samples.Length, (int)System.Math.Ceiling((startTime + toneDuration) * sampleRate));

        for (int i = firstSample; i < endSample; i++)
        {
            double elapsed = i * dt - startTime;
            float envelope = elapsed < fadeIn ? (float)(elapsed / fadeIn) :
                (float)((toneDuration - elapsed) / System.Math.Max(dt, toneDuration - fadeIn));

            phase += frequency * dt;
            phase -= System.Math.Floor(phase);
            float wave = phase < 0.5 ? 1f : -1f;
            samples[i] += wave * Mathf.Clamp01(envelope) * toneGain;
        }
    }

    private void Update()
    {
        pauseWithGame();
    }

    private void pauseWithGame()
    {
        // Settings pauses gameplay time. Account overlays can also pause this
        // source directly; only resume a pause that this component started.
        if (Time.timeScale <= 0f && audioSource.isPlaying)
        {
            audioSource.Pause();
            pausedWithGame = true;
        }
        else if (Time.timeScale > 0f && pausedWithGame)
        {
            audioSource.UnPause();
            pausedWithGame = false;
        }
    }

    public void stopCloud()
    {
        if (audioSource != null) audioSource.Stop();
        pausedWithGame = false;
    }

    private void OnDisable()
    {
        stopCloud();
    }

    private void OnDestroy()
    {
        if (cloudClip != null) Destroy(cloudClip);
    }
}
