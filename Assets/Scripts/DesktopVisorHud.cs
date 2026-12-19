using UnityEngine;
using UnityEngine.UI;

[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class DesktopVisorHud : MonoBehaviour
{
    public const string VisorCanvasName = "Agent Visor HUD Canvas";

    const float VisorDistance = 0.92f;
    const float VisorScale = 0.00064f;
    const float TokenBarWidth = 280f;

    DesktopGameHud m_Hud;
    FolderDesktopController m_Desktop;
    DesktopWaypoint m_Waypoint;
    Canvas m_Canvas;
    RectTransform m_Root;
    Image m_TokenBackdrop;
    Text m_TokenPercentText;
    Text m_TokenCountText;
    Image m_TokenFill;
    RectTransform m_TokenTip;
    int m_DisplayedTokens = -1;

    public Canvas canvas => m_Canvas;
    public float tokenBarFill => m_TokenFill != null ? m_TokenFill.fillAmount : 0f;
    public string displayedTokenPercent => m_TokenPercentText != null ? m_TokenPercentText.text : string.Empty;
    public Transform resolvedWaypointTarget => m_Waypoint != null ? m_Waypoint.target : null;

    internal void Bind(DesktopGameHud hud)
    {
        m_Hud = hud;
        m_Desktop = hud.GetComponent<FolderDesktopController>();
    }

    void OnEnable()
    {
        if (TryGetComponent<DesktopGameHud>(out var hud))
            Bind(hud);
        EnsureCanvas(Camera.main);
    }

    void OnDisable()
    {
        if (m_Waypoint != null)
            m_Waypoint.enabled = false;
        if (m_Canvas == null)
            return;
        m_Canvas.gameObject.SetActive(false);
        m_Canvas.transform.SetParent(null, false);
        if (Application.isPlaying)
            Destroy(m_Canvas.gameObject);
        else
            DestroyImmediate(m_Canvas.gameObject);
        m_Canvas = null;
    }

    void OnDestroy()
    {
        if (m_Waypoint != null)
            Destroy(m_Waypoint.gameObject);
    }

    internal void Refresh(Camera camera, bool dialogueVisible)
    {
        if (!isActiveAndEnabled || camera == null || m_Hud == null)
            return;
        if (Application.isPlaying)
        {
            if (m_Waypoint == null)
                m_Waypoint = DesktopWaypoint.Create(m_Hud);
            m_Waypoint.enabled = (!dialogueVisible || m_Hud.hasTutorialWaypoint) &&
                !m_Hud.hasActionMessage && !LevelCompletionFlow.gameplayLocked;
        }

        EnsureCanvas(camera);
        if (LevelCompletionFlow.gameplayLocked)
        {
            m_Canvas.enabled = false;
            return;
        }

        if (m_Root.parent != camera.transform)
            m_Root.SetParent(camera.transform, false);
        m_Canvas.worldCamera = camera;
        PlaceTokens(camera, camera.stereoEnabled, m_Desktop != null && m_Desktop.isOpen, dialogueVisible);
        UpdateTokens();
        m_Canvas.enabled = true;
    }

    void PlaceTokens(Camera camera, bool headset, bool windowOpen, bool dialogueVisible)
    {
        Vector3 target;
        if (headset)
        {
            // Keep the whole readout in binocular view, even when it ducks below a caption.
            var height = windowOpen ? -0.45f : dialogueVisible ? -0.43f : -0.30f;
            target = new Vector3(-0.30f, height, 1f) * DesktopGameHud.HeadsetHudDepth;
        }
        else
        {
            var viewportY = windowOpen ? 0.095f : dialogueVisible ? 0.125f : 0.20f;
            var left = camera.ViewportToWorldPoint(new Vector3(0.065f, viewportY, VisorDistance));
            target = camera.transform.InverseTransformPoint(left);
            target.x += m_Root.rect.width * VisorScale * 0.5f;
        }
        var current = m_Root.localPosition;
        if (Application.isPlaying && target.y > current.y && Mathf.Approximately(current.z, target.z))
            target.y = Mathf.Lerp(current.y, target.y, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        m_Root.localPosition = target;
        m_Root.localScale = Vector3.one * (headset ? DesktopGameHud.HeadsetHudDepth * 0.001f : VisorScale);
        m_TokenBackdrop.enabled = headset;
    }

    void UpdateTokens()
    {
        var tokens = m_Hud.tokens;
        if (m_DisplayedTokens == tokens)
            return;
        m_DisplayedTokens = tokens;
        var fraction = Mathf.Clamp01(tokens / (float)DesktopGameHud.TokenCapacity);
        m_TokenFill.fillAmount = fraction;
        m_TokenFill.color = DesktopUiStyle.TokenBarColor(fraction);
        m_TokenCountText.text = $"{tokens:N0}";
        m_TokenPercentText.text = Mathf.RoundToInt(fraction * 100f) + "%";
        m_TokenPercentText.color = fraction <= 0.25f ? DesktopUiStyle.Alert :
            fraction <= 0.5f ? DesktopUiStyle.Gold : DesktopUiStyle.HoloCyan;
        m_TokenTip.gameObject.SetActive(tokens > 0);
        m_TokenTip.anchoredPosition = new Vector2(TokenBarWidth * fraction, 0f);
    }

    void EnsureCanvas(Camera camera)
    {
        if (camera == null || (m_Canvas != null && m_TokenFill != null))
            return;

        var center = Vector2.one * 0.5f;
        m_Root = DesktopUiStyle.Rect(camera.transform, VisorCanvasName, center, center, Vector2.zero,
            new Vector2(TokenBarWidth + 32f, 74f));
        m_Root.gameObject.hideFlags = HideFlags.DontSave;
        m_Root.localPosition = new Vector3(-0.29f, -0.28f, VisorDistance);
        m_Root.localScale = Vector3.one * VisorScale;
        if (!m_Root.TryGetComponent(out m_Canvas))
            m_Canvas = m_Root.gameObject.AddComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        m_Canvas.worldCamera = camera;
        m_Canvas.sortingOrder = 190;

        var panel = DesktopUiStyle.Rect(m_Root, "Tokens Panel", center, center, Vector2.zero, m_Root.sizeDelta);
        m_TokenBackdrop = DesktopUiStyle.Card(panel, DesktopUiStyle.HoloGlass);
        var left = new Vector2(0f, 0.5f);
        var right = new Vector2(1f, 0.5f);
        m_TokenCountText = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(panel, "Count", left, left,
            new Vector2(16f, 11f), new Vector2(104f, 48f)), 36, Color.white, glow: false);
        var title = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(panel, "Title", left, left,
            new Vector2(120f, 10f), new Vector2(88f, 38f)), 26, DesktopUiStyle.HoloDim, TextAnchor.MiddleCenter, glow: false);
        title.text = "TOKENS";
        m_TokenPercentText = DesktopUiStyle.DisplayLabel(DesktopUiStyle.Rect(panel, "Percentage", right, right,
            new Vector2(-16f, 11f), new Vector2(84f, 48f)), 34, DesktopUiStyle.HoloCyan, TextAnchor.MiddleRight, glow: false);
        DesktopUiStyle.TextGlow(m_TokenCountText.rectTransform, 0.06f, 0.68f);
        DesktopUiStyle.TextGlow(m_TokenPercentText.rectTransform, 0.06f, 0.68f);

        var track = DesktopUiStyle.Rect(panel, "Bar Track", center, center,
            new Vector2(0f, -19f), new Vector2(TokenBarWidth, 10f));
        m_TokenFill = DesktopUiStyle.TokenBar(track, 10);
        m_TokenTip = DesktopUiStyle.Hairline(track, "Bar Tip", left, center, Vector2.zero,
            new Vector2(3f, 14f), Color.white).rectTransform;

        DesktopUiStyle.ApplyHudOverlay(m_Canvas);
        m_DisplayedTokens = -1;
    }
}
