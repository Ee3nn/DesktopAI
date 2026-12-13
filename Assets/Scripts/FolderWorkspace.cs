using UnityEngine;
using System.Collections.Generic;

public sealed class FolderWorkspace : MonoBehaviour
{
    [SerializeField]
    [Tooltip("Optional authored contents container. Subfolders and files move into a retained interior scene on entry; leaf folders use the 2D file UI.")]
    GameObject m_Contents;

    bool m_Revealed;
    readonly List<FolderDropTarget> m_Subfolders = new();

    public bool isRevealed => m_Revealed;
    public bool hasDetachedSubfolders => m_Subfolders.Exists(folder => folder != null);

    public IReadOnlyList<FolderDropTarget> GetSubfolders()
    {
        foreach (var folder in GetComponentsInChildren<FolderDropTarget>(true))
            if (folder.transform != transform &&
                FolderDropTarget.FindContainingFolder(folder.transform)?.transform == transform &&
                !m_Subfolders.Contains(folder))
                m_Subfolders.Add(folder);
        return m_Subfolders;
    }

    public void Reveal()
    {
        if (!TryGetComponent<FolderDropTarget>(out var folder))
        {
            Debug.LogError("A folder workspace requires a FolderDropTarget.", this);
            return;
        }
        if (!folder.hasSubfolders)
            return;

        var subfolders = GetSubfolders();
        var files = folder.GetStoredFilesSnapshot(out _);
        if (m_Contents != null)
            m_Contents.SetActive(true);

        foreach (var subfolder in subfolders)
            if (subfolder != folder && FolderDropTarget.FindContainingFolder(subfolder.transform) == folder)
                ActivatePath(subfolder.transform);

        var revealedIndex = 0;
        foreach (var file in files)
        {
            if (file.isStored)
            {
                var facing = folder.playerFacingRotation;
                var offset = new Vector3((revealedIndex % 3 - 1) * 0.8f,
                    file.storageHalfHeight + 0.1f, 1.6f + revealedIndex / 3 * 0.8f);
                file.RevealStoredFile(folder.transform.position + facing * offset);
                revealedIndex++;
            }
            else if (!file.isBeingStored && file.transform.IsChildOf(transform))
                ActivatePath(file.transform);
        }
        m_Revealed = true;
    }

    void ActivatePath(Transform item)
    {
        while (item != null && item != transform)
        {
            item.gameObject.SetActive(true);
            item = item.parent;
        }
    }
}
