using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RecycleBin : MonoBehaviour
{
    const float RimHeight = 0.805f;
    const float IntakeTop = RimHeight + 1.25f;
    const float IntakeHalfWidth = 0.30f;
    const float SuctionDuration = 0.55f;
    static readonly HashSet<RecycleBin> ActiveBins = new();
    readonly List<DesktopFileItem> m_Files = new();
    Lattice.Lattice m_Lattice;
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

    void OnDisable()
    {
        ActiveBins.Remove(this);
        StopAllCoroutines();
        foreach (var file in m_Files)
            if (file != null && file.isRecycled && file.gameObject.activeSelf)
                file.gameObject.SetActive(false);
    }

    public bool ContainsDropPoint(Vector3 position)
    {
        var local = transform.InverseTransformPoint(position);
        return local.y >= RimHeight && local.y <= IntakeTop &&
            Mathf.Abs(local.x) <= IntakeHalfWidth && Mathf.Abs(local.z) <= IntakeHalfWidth;
    }

    public static bool TryRecycleNearest(DesktopFileItem file) =>
        file != null && !file.isGrabbed && TryAttractNearest(file);

    internal static bool TryAttractNearest(DesktopFileItem file)
    {
        if (LevelCompletionFlow.gameplayLocked || file == null || !file.isActiveAndEnabled ||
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
        if (nearest == null)
            return false;
        if (nearest.m_Lattice == null)
        {
            nearest.m_Lattice = DesktopFileItem.PrepareSuctionLattice(nearest.transform, null, 0.25f);
            var lattice = nearest.m_Lattice.transform;
            lattice.localPosition = Vector3.up * (IntakeTop * 0.5f);
            lattice.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            lattice.localScale = new Vector3(1f, 1f, IntakeTop);
        }
        // A held icon can deform over the opening, but its pose belongs to the hand until release.
        file.ApplySuctionLattice(nearest.m_Lattice);
        return file.isGrabbed || nearest.Store(file, animate: true);
    }

    // Chapter setup and failed extraction rollbacks are not player drops.
    internal bool Recycle(DesktopFileItem file) => Store(file, animate: false);

    bool Store(DesktopFileItem file, bool animate)
    {
        if (!file.BeginRecycling(this)) return false;
        if (!m_Files.Contains(file))
            m_Files.Add(file);
        m_ContentsVersion++;
        if (animate)
        {
            DesktopAudio.current?.Recycle();
            StartCoroutine(PullIntoBin(file));
        }
        else
            file.gameObject.SetActive(false);
        file.NotifyStorageStarted();
        return true;
    }

    IEnumerator PullIntoBin(DesktopFileItem file)
    {
        var item = file.transform;
        var from = item.localPosition;
        var rotation = item.localRotation;
        var scale = item.localScale;
        for (var elapsed = 0f; elapsed < SuctionDuration; elapsed += Time.deltaTime)
        {
            // The trash window can restore a file even while it is falling.
            if (file == null || !file.isRecycled || item.parent != transform)
                yield break;
            var t = Mathf.SmoothStep(0f, 1f, elapsed / SuctionDuration);
            item.localPosition = Vector3.Lerp(from, Vector3.up * 0.24f, t);
            item.localRotation = Quaternion.AngleAxis(t * 105f, Vector3.up) * rotation;
            var width = Mathf.Lerp(1f, 0.28f, t);
            var stretch = 1f + 0.45f * Mathf.Sin(t * Mathf.PI);
            item.localScale = Vector3.Scale(scale, new Vector3(width, stretch, width)) *
                (1f - Mathf.InverseLerp(0.62f, 1f, t));
            yield return null;
        }
        if (file != null && file.isRecycled && item.parent == transform)
            file.gameObject.SetActive(false);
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
