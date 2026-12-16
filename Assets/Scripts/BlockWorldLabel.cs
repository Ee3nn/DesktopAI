using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

[ExecuteAlways]
public sealed class BlockWorldLabel : MonoBehaviour
{
    const string LabelObjectName = "Projected Label";
    static readonly Vector2 CardSize = new(252f, 100f);

    [SerializeField, Min(0f)]
    [Tooltip("Additional space between the top of the block and its label.")]
    float m_HeightPadding = 0.2f;

    [SerializeField, Min(0.001f)]
    [Tooltip("Size of the projected text in world space.")]
    float m_CharacterSize = 0.025f;

    Transform m_LabelRoot;
    Canvas m_Canvas;
    Text m_Title;
    Renderer m_BlockRenderer;
    Renderer[] m_FolderVisualRenderers;
    Collider m_FolderCollider;
    bool m_IsBin;

    void OnEnable()
    {
        m_BlockRenderer = GetComponent<Renderer>();
        if (TryGetComponent<FolderDropTarget>(out _))
            m_FolderCollider = GetComponent<Collider>();
        m_IsBin = TryGetComponent<RecycleBin>(out _);
        var folderVisual = transform.Find("Folder Visual");
        m_FolderVisualRenderers = folderVisual != null
            ? folderVisual.GetComponentsInChildren<Renderer>()
            : m_IsBin ? GetComponentsInChildren<MeshRenderer>() : null;
        EnsureLabel();
        UpdateLabel();
        PositionLabel();
    }

    void OnDisable()
    {
        if (m_LabelRoot != null)
            m_LabelRoot.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        EnsureLabel();
        if (TryGetComponent<DesktopFileItem>(out var file) && file.isBeingStored)
        {
            SetVisible(false);
            return;
        }

        UpdateLabel();
        PositionLabel();
    }

    public void SetVisible(bool visible)
    {
        EnsureLabel();
        m_LabelRoot.gameObject.SetActive(visible);
    }

    void EnsureLabel()
    {
        if (m_Title != null)
            return;

        m_LabelRoot = transform.Find(LabelObjectName);
        if (m_LabelRoot == null)
        {
            m_LabelRoot = new GameObject(LabelObjectName).transform;
            m_LabelRoot.SetParent(transform, false);
        }

        // Existing scenes may still contain the original TextMesh label.
        if (m_LabelRoot.TryGetComponent<TextMesh>(out var legacyText))
        {
            legacyText.text = string.Empty;
            legacyText.GetComponent<MeshRenderer>().enabled = false;
        }

        var card = DesktopUiStyle.Rect(m_LabelRoot, "Label Card", Vector2.one * 0.5f,
            Vector2.one * 0.5f, Vector2.zero, CardSize);
        if (!card.TryGetComponent<Canvas>(out m_Canvas))
            m_Canvas = card.gameObject.AddComponent<Canvas>();
        m_Canvas.renderMode = RenderMode.WorldSpace;
        var background = DesktopUiStyle.Card(card, DesktopUiStyle.HoloGlass);
        foreach (var shadow in card.GetComponents<Shadow>())
            shadow.enabled = false;
        if (Application.isPlaying && (m_FolderCollider != null || m_IsBin))
        {
            background.raycastTarget = true;
            if (!card.TryGetComponent<TrackedDeviceGraphicRaycaster>(out var raycaster))
                raycaster = card.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            raycaster.checkFor3DOcclusion = true;
        }
        DesktopUiStyle.RoundedBorder(card, DesktopUiStyle.StatusBorder);
        var left = new Vector2(0f, 0.5f);
        DesktopUiStyle.Hairline(card, "Index", left, left, Vector2.zero, new Vector2(5f, 48f),
            m_IsBin ? DesktopUiStyle.Alert : m_FolderCollider != null ? DesktopUiStyle.Accent : DesktopUiStyle.HoloDim);

        DisableChild(card, "Type Badge");
        DisableChild(card, "Detail");
        m_Title = DesktopUiStyle.HeadingLabel(DesktopUiStyle.Rect(card, "Name",
            Vector2.one * 0.5f, Vector2.one * 0.5f, Vector2.zero,
            new Vector2(CardSize.x - 44f, 76f)), 34, Color.white, TextAnchor.MiddleCenter, false);
        DesktopUiStyle.TextShadow(m_Title.rectTransform);
    }

    void UpdateLabel()
    {
        m_LabelRoot.gameObject.SetActive(true);
        if (TryGetComponent<DesktopFileItem>(out var file))
        {
            var displayName = string.IsNullOrWhiteSpace(file.fileName) ? gameObject.name : file.fileName.Trim();
            var extension = string.IsNullOrWhiteSpace(file.fileType)
                ? string.Empty
                : file.fileType.Trim().TrimStart('.');
            m_Title.text = string.IsNullOrEmpty(extension) ? displayName : $"{displayName}.{extension}";
        }
        else if (TryGetComponent<FolderDropTarget>(out var folder))
        {
            m_Title.text = string.IsNullOrWhiteSpace(folder.folderName)
                ? gameObject.name
                : folder.folderName.Trim();
        }
        else if (TryGetComponent<RecycleBin>(out var bin))
        {
            m_Title.text = bin.recycledCount > 0 ? $"Trash Bin ({bin.recycledCount})" : "Trash Bin";
        }
        else
        {
            m_Title.text = gameObject.name;
        }

        m_Title.color = Color.white;
        var width = Mathf.Max(CardSize.x, Mathf.Min(700f, m_Title.preferredWidth + 44f));
        m_Title.rectTransform.sizeDelta = new Vector2(width - 44f, 76f);
        var height = Mathf.Max(CardSize.y, m_Title.preferredHeight + 24f);
        m_Title.rectTransform.sizeDelta = new Vector2(width - 44f, height - 24f);
        ((RectTransform)m_Canvas.transform).sizeDelta = new Vector2(width, height);
    }

    static void DisableChild(Transform parent, string childName)
    {
        var child = parent.Find(childName);
        if (child != null)
            child.gameObject.SetActive(false);
    }

    void PositionLabel()
    {
        var playerCamera = Camera.main;
        var scale = Mathf.Max(m_CharacterSize, 0.001f) * 0.072f;
        var top = m_BlockRenderer != null ? m_BlockRenderer.bounds.max.y : transform.position.y;
        if (m_FolderVisualRenderers != null && m_FolderVisualRenderers.Length > 0)
        {
            top = transform.position.y;
            foreach (var visualRenderer in m_FolderVisualRenderers)
            {
                if (visualRenderer != null)
                    top = Mathf.Max(top, visualRenderer.bounds.max.y);
            }
        }
        var position = new Vector3(transform.position.x,
            top + m_HeightPadding + ((RectTransform)m_Canvas.transform).rect.height * scale * 0.5f, transform.position.z);
        if (playerCamera != null && m_FolderCollider != null)
        {
            // Put the name above the near face so it is reachable wherever the folder body is.
            var towardPlayer = Vector3.ProjectOnPlane(playerCamera.transform.position - position, Vector3.up);
            var extents = m_FolderCollider.bounds.extents;
            position += Vector3.ClampMagnitude(towardPlayer, Mathf.Min(extents.x, extents.z));
        }
        m_LabelRoot.position = position;

        m_Canvas.worldCamera = playerCamera;
        if (playerCamera != null)
        {
            var direction = m_LabelRoot.position - playerCamera.transform.position;
            if (direction.sqrMagnitude > 0.0001f)
                m_LabelRoot.rotation = Quaternion.LookRotation(direction, playerCamera.transform.up);
        }
        m_LabelRoot.localScale = Vector3.one;
        var inherited = m_LabelRoot.lossyScale;
        m_LabelRoot.localScale = new Vector3(
            scale / Mathf.Max(Mathf.Abs(inherited.x), 0.0001f),
            scale / Mathf.Max(Mathf.Abs(inherited.y), 0.0001f),
            scale / Mathf.Max(Mathf.Abs(inherited.z), 0.0001f));
    }
}
