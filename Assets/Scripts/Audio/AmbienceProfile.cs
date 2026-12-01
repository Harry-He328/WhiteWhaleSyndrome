using UnityEngine;

/// <summary>区域环境音配置：一段循环底噪，加上随机触发的点状音效。</summary>
[CreateAssetMenu(menuName = "White Whale/Ambience Profile")]
public sealed class AmbienceProfile : ScriptableObject
{
    [Header("声音")]
    public AudioDefinition loop;
    public AudioDefinition oneShots;

    [Header("点状音效节奏")]
    [Min(0f)] public float minInterval = 6f;
    [Min(0f)] public float maxInterval = 24f;
    [Tooltip("点状音效出现在区域中心的水平环形上。")]
    [Min(0f)] public float minRadius = 2f;
    [Min(0f)] public float maxRadius = 6f;
    public Vector2 heightRange = new Vector2(2f, 5f);
    [Min(1)] public int maxConcurrent = 2;

    [Header("距离")]
    [Tooltip("离得这么近时是满音量。")]
    [Min(0f)] public float fullVolumeRadius = 4f;
    [Tooltip("超过这个距离完全听不到。")]
    [Min(0f)] public float silentRadius = 9f;
}

