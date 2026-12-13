using UnityEngine;

internal sealed class FirstOrderDelay
{
    const float MovementThreshold = 0.15f;
    readonly Vector3 m_StartPosition;
    readonly float m_Delay;
    float? m_PlayAt;

    public FirstOrderDelay(Vector3 startPosition, float delay)
    {
        m_StartPosition = startPosition;
        m_Delay = delay;
    }

    public bool HasElapsed(Vector3 headPosition)
    {
        if (!m_PlayAt.HasValue)
        {
            var displacement = headPosition - m_StartPosition;
            displacement.y = 0f;
            if (displacement.sqrMagnitude >= MovementThreshold * MovementThreshold)
                m_PlayAt = Time.unscaledTime + m_Delay;
            return false;
        }
        return Time.unscaledTime >= m_PlayAt.Value;
    }
}
