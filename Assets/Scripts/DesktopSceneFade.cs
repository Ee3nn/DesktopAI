using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public sealed class DesktopSceneFade : MonoBehaviour
{
    Canvas m_Canvas;
    Image m_Cover;
    Material m_Material;

    internal bool covered => m_Cover.color.a >= 1f;

    internal static DesktopSceneFade For(Camera camera)
    {
        var fade = camera.GetComponentInChildren<DesktopSceneFade>(true);
        if (fade != null)
            return fade;
        var obj = new GameObject("Scene Fade", typeof(RectTransform), typeof(Canvas), typeof(Image));
        var rect = (RectTransform)obj.transform;
        rect.SetParent(camera.transform, false);
        var distance = Mathf.Max(0.5f, camera.nearClipPlane + 0.1f);
        rect.localPosition = Vector3.forward * distance;
        // Overscan both eyes, including asymmetric XR frusta.
        rect.sizeDelta = Vector2.one * (distance * 16f);
        fade = obj.AddComponent<DesktopSceneFade>();
        fade.m_Canvas = obj.GetComponent<Canvas>();
        fade.m_Canvas.renderMode = RenderMode.WorldSpace;
        fade.m_Canvas.worldCamera = camera;
        fade.m_Canvas.sortingOrder = short.MaxValue;
        fade.m_Cover = obj.GetComponent<Image>();
        fade.m_Cover.color = Color.clear;
        DesktopUiStyle.ApplyHudOverlay(fade.m_Canvas);
        fade.m_Material = new Material(fade.m_Cover.material)
        {
            name = "Scene Fade Overlay", hideFlags = HideFlags.HideAndDontSave, renderQueue = 4999
        };
        fade.m_Cover.material = fade.m_Material;
        fade.m_Canvas.enabled = false;
        return fade;
    }

    internal IEnumerator Cover() => Fade(1f, 0.28f);
    internal IEnumerator Reveal() => Fade(0f, 0.34f);

    internal static void RevealLoadedScene()
    {
        var fade = For(Camera.main);
        fade.m_Cover.color = Color.black;
        fade.StartCoroutine(fade.Reveal());
    }

    IEnumerator Fade(float target, float duration)
    {
        var start = m_Cover.color.a;
        if (start == target)
            yield break;
        m_Canvas.enabled = true;
        var elapsed = 0f;
        while (elapsed < duration)
        {
            // A long scene activation frame must not consume the whole reveal.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            m_Cover.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(start, target, elapsed / duration));
            yield return null;
        }
        m_Canvas.enabled = target > 0f;
    }

    void OnDestroy()
    {
        if (m_Material != null)
            Destroy(m_Material);
    }
}
