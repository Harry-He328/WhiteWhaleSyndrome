using UnityEngine;

/// <summary>把累计拉力按设计曲线换算成 0 到 1 的拉环进度。</summary>
public static class PullResponse
{
    /// <summary>曲线终点时间就是满行程需要的拉力。</summary>
    public static float EndTime(AnimationCurve response)
    {
        return response != null && response.length > 1 ? response[response.length - 1].time : 1f;
    }

    public static float Evaluate(AnimationCurve response, float effort)
    {
        if (response == null || response.length < 2) return Mathf.Clamp01(effort);

        float end = EndTime(response);
        float startValue = response.Evaluate(0f);
        float range = response.Evaluate(end) - startValue;
        if (end <= 0f || range <= 0f) return Mathf.Clamp01(effort);

        return Mathf.Clamp01((response.Evaluate(Mathf.Clamp(effort, 0f, end)) - startValue) / range);
    }
}
