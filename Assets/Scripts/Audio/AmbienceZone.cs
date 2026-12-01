using UnityEngine;

/// <summary>
/// 按距离淡入的区域环境音：循环底噪跟随距离变化，点状音效按随机间隔在区域内触发。
/// 声音参数来自 AmbienceProfile 里的 AudioDefinition，音源都在 prefab 上。
/// </summary>
[DisallowMultipleComponent]
public sealed class AmbienceZone : MonoBehaviour
{
    [SerializeField] private AmbienceProfile profile;
    [SerializeField] private AudioSource loopSource;
    [SerializeField] private AudioSource[] oneShotSources;

    private AudioListener listener;
    private float nextOneShot;
    private int lastClip = -1;

    private bool HasOneShotClip => profile != null && profile.oneShots != null && profile.oneShots.HasClip;

    private void OnEnable()
    {
        if (profile == null) return;
        ScheduleNext();
        if (profile.loop == null || loopSource == null) return;

        profile.loop.Apply(loopSource);
        loopSource.clip = profile.loop.PickClip();
        loopSource.volume = 0f;
        if (loopSource.clip != null) loopSource.Play();
    }

    private void OnDisable()
    {
        if (loopSource != null) loopSource.Stop();
        if (oneShotSources == null) return;
        foreach (AudioSource source in oneShotSources)
            if (source != null) source.Stop();
    }

    private void Update()
    {
        if (profile == null) return;

        if (listener == null) listener = FindAnyObjectByType<AudioListener>();
        float distance = listener != null
            ? Vector3.Distance(listener.transform.position, transform.position)
            : 0f;
        float fade = Mathf.Clamp01(Mathf.InverseLerp(profile.silentRadius, profile.fullVolumeRadius, distance));

        if (loopSource != null && profile.loop != null)
        {
            loopSource.volume = profile.loop.volume * fade;
            loopSource.mute = fade <= 0.001f;
        }

        if (fade <= 0.05f || !HasOneShotClip) return;

        nextOneShot -= Time.deltaTime;
        if (nextOneShot <= 0f) PlayOneShot(fade);
    }

    private void PlayOneShot(float fade)
    {
        AudioSource source = FindFreeSource();
        if (source == null)
        {
            ScheduleNext();
            return;
        }

        AudioDefinition definition = profile.oneShots;
        AudioClip clip = definition.PickClip(lastClip);
        if (clip == null)
        {
            ScheduleNext();
            return;
        }

        lastClip = System.Array.IndexOf(definition.clips, clip);
        definition.Apply(source);

        Vector2 offset = Random.insideUnitCircle;
        if (offset.sqrMagnitude < 0.0001f) offset = Vector2.right;
        offset = offset.normalized * Random.Range(profile.minRadius, profile.maxRadius);

        source.transform.position = transform.position + new Vector3(
            offset.x, Random.Range(profile.heightRange.x, profile.heightRange.y), offset.y);
        source.clip = clip;
        source.volume = definition.volume * fade;
        source.pitch = 1f + Random.Range(-definition.pitchJitter, definition.pitchJitter);
        source.Play();

        ScheduleNext();
    }

    private AudioSource FindFreeSource()
    {
        if (oneShotSources == null) return null;

        int playing = 0;
        AudioSource free = null;
        foreach (AudioSource source in oneShotSources)
        {
            if (source == null) continue;
            if (source.isPlaying) playing++;
            else if (free == null) free = source;
        }

        return playing >= Mathf.Max(1, profile.maxConcurrent) ? null : free;
    }

    private void ScheduleNext()
    {
        nextOneShot = Random.Range(profile.minInterval, profile.maxInterval);
    }
}

