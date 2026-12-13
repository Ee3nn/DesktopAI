using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

[RequireComponent(typeof(XRDeviceSimulator))]
public sealed class XRSimulatorGroundMovement : MonoBehaviour
{
    const float DeviceTranslationSpeed = 0.2f;

    [SerializeField, Min(0f)]
    [Tooltip("Horizontal player movement speed in meters per second.")]
    float m_PlayerMovementSpeed = 1f;

    void Awake()
    {
        ApplySettings();
    }

    void OnValidate()
    {
        ApplySettings();
    }

    void ApplySettings()
    {
        var simulator = GetComponent<XRDeviceSimulator>();
        simulator.keyboardXTranslateSpeed = DeviceTranslationSpeed;
        simulator.keyboardYTranslateSpeed = 0f;
        simulator.keyboardZTranslateSpeed = DeviceTranslationSpeed;
        simulator.keyboardBodyTranslateMultiplier = m_PlayerMovementSpeed / DeviceTranslationSpeed;
    }
}
