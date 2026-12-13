using UnityEngine;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class SubtitleGazeFollow : MonoBehaviour
{
    const float k_MinSmoothTime = 0.01f;
    const float k_MaxDeltaTime = 0.1f;

    [Header("Placement")]
    [SerializeField] float m_Distance = 0.7f;
    [SerializeField] float m_ViewportY = 0.3f;
    [SerializeField] float m_BaseScaleAtReference = 0.001f;
    [SerializeField] float m_ReferenceDistance = 1.2f;

    [Header("Smooth Delayed Follow")]
    [SerializeField] float m_RotationSmoothTime = 0.20f;
    [SerializeField] float m_PositionSmoothTime = 0.08f;
    [SerializeField] float m_MaxLagAngle = 55f;
    [SerializeField] float m_MaxPositionLag = 0.15f;
    [SerializeField] float m_TeleportSnapDistance = 2.0f;

    bool m_Initialized;
    Vector3 m_CurrentHeadPosition;
    Vector3 m_PositionVelocity;
    Quaternion m_CurrentRotation = Quaternion.identity;
    Vector3 m_AngularVelocity;
    Vector3 m_WorldPosition;
    Quaternion m_WorldRotation = Quaternion.identity;
    float m_CurrentLagAngleDegrees;

    public bool isInitialized => m_Initialized;
    public float distance => m_Distance;
    public float viewportY => m_ViewportY;
    public float rotationSmoothTime => m_RotationSmoothTime;
    public float currentLagAngleDegrees => m_CurrentLagAngleDegrees;

    void OnEnable()
    {
        Application.onBeforeRender += HandleBeforeRender;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= HandleBeforeRender;
    }

    public void Configure(float distance, float viewportY, float rotationSmoothTime = 0.20f, float positionSmoothTime = 0.08f)
    {
        m_Distance = Mathf.Max(0.25f, distance);
        m_ViewportY = Mathf.Clamp(viewportY, 0.05f, 0.95f);
        m_RotationSmoothTime = Mathf.Max(k_MinSmoothTime, rotationSmoothTime);
        m_PositionSmoothTime = Mathf.Max(k_MinSmoothTime, positionSmoothTime);
    }

    public void ResetFollow()
    {
        m_Initialized = false;
        m_PositionVelocity = Vector3.zero;
        m_AngularVelocity = Vector3.zero;
        m_CurrentLagAngleDegrees = 0f;
    }

    public void SnapToTarget(Camera camera)
    {
        if (camera == null)
            return;

        m_CurrentHeadPosition = camera.transform.position;
        m_CurrentRotation = ComputeTargetRotation(camera);
        m_PositionVelocity = Vector3.zero;
        m_AngularVelocity = Vector3.zero;
        m_CurrentLagAngleDegrees = 0f;
        m_Initialized = true;

        ApplyPose(camera);
    }

    public void Follow(Camera camera, float deltaTime)
    {
        if (camera == null)
            return;

        if (!Application.isPlaying || !m_Initialized)
        {
            SnapToTarget(camera);
            return;
        }

        var dt = Mathf.Clamp(deltaTime, 0f, k_MaxDeltaTime);
        if (dt <= 0f)
        {
            ApplyPose(camera);
            return;
        }

        var targetHeadPosition = camera.transform.position;
        var headDelta = targetHeadPosition - m_CurrentHeadPosition;
        if (headDelta.sqrMagnitude > m_TeleportSnapDistance * m_TeleportSnapDistance)
        {
            m_CurrentHeadPosition = targetHeadPosition;
            m_PositionVelocity = Vector3.zero;
        }
        else
        {
            m_CurrentHeadPosition = Vector3.SmoothDamp(
                m_CurrentHeadPosition,
                targetHeadPosition,
                ref m_PositionVelocity,
                Mathf.Max(k_MinSmoothTime, m_PositionSmoothTime),
                Mathf.Infinity,
                dt);

            var lag = m_CurrentHeadPosition - targetHeadPosition;
            if (m_MaxPositionLag > 0f && lag.sqrMagnitude > m_MaxPositionLag * m_MaxPositionLag)
                m_CurrentHeadPosition = targetHeadPosition + lag.normalized * m_MaxPositionLag;
        }

        var targetRotation = ComputeTargetRotation(camera);
        StepRotation(targetRotation, dt);
        m_CurrentLagAngleDegrees = Quaternion.Angle(m_CurrentRotation, targetRotation);

        ApplyPose(camera);
    }

    void StepRotation(Quaternion targetRotation, float dt)
    {
        // Relative rotation from current orientation to target orientation in world space.
        var delta = targetRotation * Quaternion.Inverse(m_CurrentRotation);
        if (delta.w < 0f)
            delta = new Quaternion(-delta.x, -delta.y, -delta.z, -delta.w);

        delta.ToAngleAxis(out var angleDeg, out var axis);
        if (angleDeg > 180f)
            angleDeg -= 360f;

        var angleRad = angleDeg * Mathf.Deg2Rad;
        var maxLagRad = m_MaxLagAngle * Mathf.Deg2Rad;
        if (maxLagRad > 0.01f && angleRad > maxLagRad)
            angleRad = maxLagRad;

        var error = angleRad > 0.0001f && axis.sqrMagnitude > 0.0001f
            ? axis.normalized * angleRad
            : Vector3.zero;

        // Critically-damped 2nd-order angular spring gives physical turn delay and zero-overshoot convergence.
        var omega = 2f / Mathf.Max(k_MinSmoothTime, m_RotationSmoothTime);
        var x = -error;
        var v = m_AngularVelocity;
        var exp = Mathf.Exp(-omega * dt);
        var temp = (v + omega * x) * dt;
        var nextVelocity = (v - omega * temp) * exp;
        var nextX = (x + temp) * exp;

        var nextMag = nextX.magnitude;
        if (maxLagRad > 0.01f && nextMag > maxLagRad)
        {
            nextX *= maxLagRad / nextMag;
            nextMag = maxLagRad;
        }

        if (nextMag < 0.0001f)
        {
            m_CurrentRotation = targetRotation;
            if (nextVelocity.sqrMagnitude < 0.0001f)
                nextVelocity = Vector3.zero;
        }
        else
        {
            var offsetRotation = Quaternion.AngleAxis(nextMag * Mathf.Rad2Deg, nextX / nextMag);
            m_CurrentRotation = Quaternion.Normalize(offsetRotation * targetRotation);
        }

        m_AngularVelocity = nextVelocity;
    }

    void ApplyPose(Camera camera)
    {
        var worldAnchor = camera.ViewportToWorldPoint(new Vector3(0.5f, m_ViewportY, m_Distance));
        var localOffset = Quaternion.Inverse(camera.transform.rotation) * (worldAnchor - camera.transform.position);

        m_WorldPosition = m_CurrentHeadPosition + m_CurrentRotation * localOffset;
        m_WorldRotation = m_CurrentRotation;

        transform.SetPositionAndRotation(m_WorldPosition, m_WorldRotation);
        var scale = m_BaseScaleAtReference * (m_Distance / Mathf.Max(0.01f, m_ReferenceDistance));
        transform.localScale = Vector3.one * scale;
    }

    [BeforeRenderOrder(100)]
    void HandleBeforeRender()
    {
        if (!Application.isPlaying || !m_Initialized)
            return;

        // Re-apply world pose after VR TrackedPoseDriver pre-render head updates so parenting under
        // Main Camera never introduces rigid-attachment jitter.
        transform.SetPositionAndRotation(m_WorldPosition, m_WorldRotation);
    }

    static Quaternion ComputeTargetRotation(Camera camera)
    {
        var forward = camera.transform.forward;
        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;
        else
            forward.Normalize();

        // Keep subtitles level with the world horizon, smoothly blending to camera-up near zenith/nadir.
        var absVertical = Mathf.Abs(Vector3.Dot(forward, Vector3.up));
        var upBlend = Mathf.InverseLerp(0.88f, 0.99f, absVertical);
        var desiredUp = Vector3.Lerp(Vector3.up, camera.transform.up, upBlend);
        if (desiredUp.sqrMagnitude < 0.0001f)
            desiredUp = camera.transform.up;

        return Quaternion.LookRotation(forward, desiredUp.normalized);
    }
}
