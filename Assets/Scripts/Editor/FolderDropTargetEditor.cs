using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FolderDropTarget))]
public sealed class FolderDropTargetEditor : Editor
{
    SerializedProperty m_SuctionPointOffset;
    SerializedProperty m_SuctionRollDegrees;
    SerializedProperty m_HopperMouthRadius;
    SerializedProperty m_HopperThroatRadius;
    SerializedProperty m_HopperLength;

    void OnEnable()
    {
        m_SuctionPointOffset = serializedObject.FindProperty("m_SuctionPointOffset");
        m_SuctionRollDegrees = serializedObject.FindProperty("m_SuctionRollDegrees");
        m_HopperMouthRadius = serializedObject.FindProperty("m_HopperMouthRadius");
        m_HopperThroatRadius = serializedObject.FindProperty("m_HopperThroatRadius");
        m_HopperLength = serializedObject.FindProperty("m_HopperLength");
    }

    void OnSceneGUI()
    {
        var folder = (FolderDropTarget)target;
        serializedObject.Update();

        var facingRotation = folder.playerFacingRotation;
        var suctionRotation = folder.suctionRotation;
        var suctionPoint = folder.suctionPoint;
        var handleSize = HandleUtility.GetHandleSize(suctionPoint);

        EditorGUI.BeginChangeCheck();
        var newPoint = Handles.PositionHandle(suctionPoint, suctionRotation);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(folder, "Move Suction Lattice");
            m_SuctionPointOffset.vector3Value =
                Quaternion.Inverse(suctionRotation) * (newPoint - folder.transform.position);
            suctionPoint = newPoint;
        }

        EditorGUI.BeginChangeCheck();
        var newRotation = Handles.Disc(
            suctionRotation,
            suctionPoint,
            suctionRotation * Vector3.forward,
            handleSize,
            false,
            EditorSnapSettings.rotate);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(folder, "Rotate Suction Lattice");
            var relativeRotation = Quaternion.Inverse(facingRotation) * newRotation;
            m_SuctionRollDegrees.floatValue = NormalizeAngle(relativeRotation.eulerAngles.z);
        }

        EditorGUI.BeginChangeCheck();
        var newThroatRadius = Handles.RadiusHandle(
            suctionRotation,
            suctionPoint,
            m_HopperThroatRadius.floatValue);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(folder, "Resize Hopper Throat");
            m_HopperThroatRadius.floatValue = Mathf.Max(0.01f, newThroatRadius);
        }

        var mouthPoint = suctionPoint + suctionRotation * Vector3.forward * m_HopperLength.floatValue;
        EditorGUI.BeginChangeCheck();
        var newLength = Handles.ScaleSlider(
            m_HopperLength.floatValue,
            suctionPoint,
            suctionRotation * Vector3.forward,
            suctionRotation,
            handleSize,
            0.05f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(folder, "Resize Hopper Length");
            m_HopperLength.floatValue = Mathf.Max(0.01f, newLength);
            mouthPoint = suctionPoint + suctionRotation * Vector3.forward * m_HopperLength.floatValue;
        }

        EditorGUI.BeginChangeCheck();
        var newMouthRadius = Handles.RadiusHandle(
            suctionRotation,
            mouthPoint,
            m_HopperMouthRadius.floatValue);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(folder, "Resize Hopper Mouth");
            m_HopperMouthRadius.floatValue = Mathf.Max(0.01f, newMouthRadius);
        }

        serializedObject.ApplyModifiedProperties();
    }

    static float NormalizeAngle(float angle)
    {
        return angle > 180f ? angle - 360f : angle;
    }
}
