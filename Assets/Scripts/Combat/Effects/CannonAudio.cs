using UnityEngine;

/// <summary>开炮与命中的声音。只订阅 CannonFireEvents，声音参数来自 AudioDefinition 资产。</summary>
[DisallowMultipleComponent]
public sealed class CannonAudio : MonoBehaviour
{
    [Header("声音定义")]
    [SerializeField] private AudioDefinition fire;
    [SerializeField] private AudioDefinition impactWater;
    [SerializeField] private AudioDefinition impactWood;

    [Header("播放")]
    [SerializeField, Min(1)] private int voiceCount = 6;

    [Header("桌面映射")]
    [Tooltip("留空时自动查找场景里的 OceanTableDisplay。")]
    [SerializeField] private OceanTableDisplay display;

    private AudioSource[] voices;
    private int nextVoice;

    private void Awake()
    {
        voices = new AudioSource[Mathf.Max(1, voiceCount)];
        for (int i = 0; i < voices.Length; i++)
        {
            var voice = new GameObject("Voice " + (i + 1));
            voice.transform.SetParent(transform, false);
            AudioSource source = voice.AddComponent<AudioSource>();
            source.playOnAwake = false;
            voices[i] = source;
        }

        if (display == null) display = FindAnyObjectByType<OceanTableDisplay>();
    }

    private void OnEnable()
    {
        CannonFireEvents.Fired += OnFired;
        CannonFireEvents.Impacted += OnImpacted;
    }

    private void OnDisable()
    {
        CannonFireEvents.Fired -= OnFired;
        CannonFireEvents.Impacted -= OnImpacted;
    }

    private void OnFired(Cannon cannon, CannonProjectile projectile)
    {
        if (cannon == null) return;
        Play(fire, SoundPoint(cannon.transform.position));
    }

    private void OnImpacted(ProjectileImpact impact)
    {
        Play(impact.IsTabletop ? impactWater : impactWood, SoundPoint(impact.Point));
    }

    private void Play(AudioDefinition definition, Vector3 position)
    {
        if (definition == null || !definition.HasClip || voices == null || voices.Length == 0) return;

        AudioClip clip = definition.PickClip();
        if (clip == null) return;

        AudioSource source = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;

        definition.Apply(source);
        source.transform.position = position;
        source.clip = clip;
        source.volume = definition.volume;
        source.pitch = 1f + Random.Range(-definition.pitchJitter, definition.pitchJitter);
        source.Play();
    }

    // 海面在场景里很远，桌上的画面由 OceanTableDisplay 重绘，声音也放回桌子附近。
    private Vector3 SoundPoint(Vector3 worldPosition)
    {
        if (display == null || display.SourceRoot == null) return transform.position;
        return display.DisplayMatrix.MultiplyPoint3x4(worldPosition);
    }
}

