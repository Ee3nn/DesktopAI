using UnityEngine;

[DefaultExecutionOrder(-10)]
public sealed class UprightScreenFacing : MonoBehaviour
{
    void LateUpdate()
    {
        var camera = Camera.main;
        if (camera == null) return;

        // The screen is on the model's negative Z face.
        var back = transform.position - camera.transform.position;
        back.y = 0f;
        if (back.sqrMagnitude > 0.000001f)
            transform.rotation = Quaternion.LookRotation(back, Vector3.up);
    }
}
