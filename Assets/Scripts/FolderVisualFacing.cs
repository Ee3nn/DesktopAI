using UnityEngine;

[ExecuteAlways]
[DefaultExecutionOrder(-10)]
public sealed class FolderVisualFacing : MonoBehaviour
{
    [SerializeField]
    Transform m_Visual;

    Vector3 m_ModelCenter;

    void OnEnable()
    {
        if (m_Visual == null)
        {
            Debug.LogError("Folder visual reference is missing.", this);
            return;
        }

        var bounds = new Bounds();
        var hasBounds = false;
        foreach (var filter in m_Visual.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.sharedMesh == null)
                continue;

            var meshBounds = filter.sharedMesh.bounds;
            var matrix = m_Visual.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            for (var corner = 0; corner < 8; corner++)
            {
                var point = meshBounds.center + Vector3.Scale(meshBounds.extents,
                    new Vector3((corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                point = matrix.MultiplyPoint3x4(point);
                if (!hasBounds)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(point);
            }
        }
        m_ModelCenter = bounds.center;
        LateUpdate();
    }

    void LateUpdate()
    {
        var camera = Camera.main;
        FaceDirection(camera != null ? camera.transform.position - transform.position : transform.forward);
    }

    void FaceDirection(Vector3 direction)
    {
        if (m_Visual == null)
            return;

        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.000001f)
            return;

        // Face local +Y toward the player, with the folder's longer Z axis horizontal.
        m_Visual.rotation = Quaternion.LookRotation(direction, Vector3.up) *
            Quaternion.Euler(0f, 0f, 270f) * Quaternion.Euler(90f, 0f, 0f);
        m_Visual.position = transform.position - m_Visual.TransformVector(m_ModelCenter);
    }
}
