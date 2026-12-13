using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RecycleBin : MonoBehaviour
{
    static readonly HashSet<RecycleBin> ActiveBins = new();
    readonly List<DesktopFileItem> m_Files = new();
    int m_ContentsVersion;

    public int recycledCount => m_Files.Count;
    public int contentsVersion => m_ContentsVersion;

    public DesktopFileItem[] GetRecycledFilesSnapshot(out int version)
    {
        for (var i = m_Files.Count - 1; i >= 0; i--)
        {
            if (m_Files[i] == null || !m_Files[i].isRecycled)
            {
                m_Files.RemoveAt(i);
                m_ContentsVersion++;
            }
        }
        version = m_ContentsVersion;
        return m_Files.ToArray();
    }

    public bool Contains(DesktopFileItem file) => file != null && m_Files.Contains(file);

    void OnEnable()
    {
        if (!TryGetComponent<BlockWorldLabel>(out _))
            gameObject.AddComponent<BlockWorldLabel>();
        if (!TryGetComponent<DesktopInteractionOutline>(out _))
            gameObject.AddComponent<DesktopInteractionOutline>();
        ActiveBins.Add(this);
    }

    void OnDisable() => ActiveBins.Remove(this);

    public bool ContainsDropPoint(Vector3 position)
    {
        var local = transform.InverseTransformPoint(position);
        if (local.y < 0.1f || local.y > 1.02f) return false;
        var halfWidth = Mathf.Lerp(0.215f, 0.3f, Mathf.InverseLerp(0.1f, 0.76f, local.y));
        return Mathf.Abs(local.x) <= halfWidth && Mathf.Abs(local.z) <= halfWidth;
    }

    public static bool TryRecycleNearest(DesktopFileItem file)
    {
        if (file == null || !file.isActiveAndEnabled || file.isGrabbed || file.isBeingStored ||
            !file.canBeAttracted)
            return false;
        RecycleBin nearest = null;
        var distance = float.PositiveInfinity;
        foreach (var bin in ActiveBins)
        {
            if (bin == null || bin.gameObject.scene != file.gameObject.scene ||
                !bin.ContainsDropPoint(file.transform.position))
                continue;
            var candidate = (bin.transform.position - file.transform.position).sqrMagnitude;
            if (candidate < distance) { nearest = bin; distance = candidate; }
        }
        return nearest != null && nearest.Recycle(file);
    }

    internal bool Recycle(DesktopFileItem file)
    {
        if (!file.RecycleInto(this)) return false;
        if (!m_Files.Contains(file))
            m_Files.Add(file);
        m_ContentsVersion++;
        file.NotifyStorageStarted();
        return true;
    }

    internal bool ExtractRecycled(DesktopFileItem file, Vector3 position)
    {
        if (!isActiveAndEnabled || file == null || !file.isRecycled || !m_Files.Remove(file))
            return false;
        m_ContentsVersion++;
        file.RestoreRecycled(position);
        return true;
    }
}
