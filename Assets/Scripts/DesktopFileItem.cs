using UnityEngine;
using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit;
using Lattice;

[RequireComponent(typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable))]
public sealed class DesktopFileItem : MonoBehaviour
{
    static readonly HashSet<DesktopFileItem> ActiveFiles = new();

    [SerializeField]
    [Tooltip("Display name used to identify this file.")]
    string m_FileName = "New File";

    [SerializeField]
    [Tooltip("Color of the projected text displayed above this file.")]
    Color m_LabelTextColor = Color.white;

    [SerializeField]
    [Tooltip("File type displayed in folder windows. Any folder can store it.")]
    string m_FileType = "Red";

    [SerializeField]
    [Tooltip("Optional exact destination for level objectives. Other folders can still store the file.")]
    FolderDropTarget m_CorrectFolder;

    UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable m_GrabInteractable;
    Rigidbody m_Rigidbody;
    LatticeModifier m_SuctionModifier;
    bool m_IsBeingStored;
    Vector3 m_StorageWorldScale;
    bool m_WasKinematic;
    bool m_UsedGravity;
    bool m_GrabWasEnabled;
    Collider[] m_StorageColliders;
    bool[] m_ColliderStates;
    float m_SuctionResumeTime;
    RecycleBin m_RecycleBin;

    [SerializeField, HideInInspector]
    FolderDropTarget m_StoredFolder;

    public string fileName => m_FileName;
    internal void Rename(string stem)
    {
        m_FileName = stem;
        gameObject.name = $"{stem}.{m_FileType}";
    }
    public Color labelTextColor => m_LabelTextColor;
    public string fileType => m_FileType;
    public bool isBeingStored => m_IsBeingStored;
    public bool isGrabbed => m_GrabInteractable != null && m_GrabInteractable.isSelected;

    internal static int ActiveGrabbedCount()
    {
        var count = 0;
        foreach (var file in ActiveFiles)
            if (file != null && file.isActiveAndEnabled && file.isGrabbed)
                count++;
        return count;
    }
    public FolderDropTarget storedFolder => m_StoredFolder;
    public FolderDropTarget correctFolder => m_CorrectFolder;
    public bool isStored => m_StoredFolder != null && !gameObject.activeSelf;
    public bool isRecycled => m_RecycleBin != null;
    public bool canBeAttracted => !m_IsBeingStored && Time.time >= m_SuctionResumeTime;
    public float storageHalfHeight { get; private set; }
    internal event System.Action<DesktopFileItem> storageStarted;

    internal void NotifyStorageStarted() => storageStarted?.Invoke(this);

    void Awake()
    {
        m_GrabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        m_Rigidbody = GetComponent<Rigidbody>();
    }

    void OnEnable()
    {
        if (m_GrabInteractable == null)
            m_GrabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (transform.parent != null && transform.parent.GetComponentInParent<FolderDropTarget>() != null)
            m_GrabInteractable.retainTransformParent = false;

        if (!TryGetComponent<BlockWorldLabel>(out _))
            gameObject.AddComponent<BlockWorldLabel>();
        if (!TryGetComponent<DesktopInteractionOutline>(out _))
            gameObject.AddComponent<DesktopInteractionOutline>();

        ActiveFiles.Add(this);
        m_GrabInteractable.selectEntered.AddListener(OnSelectEntered);
        m_GrabInteractable.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        ActiveFiles.Remove(this);
        m_GrabInteractable.selectEntered.RemoveListener(OnSelectEntered);
        m_GrabInteractable.selectExited.RemoveListener(OnSelectExited);
        ClearSuctionLattice();
    }

    void OnDestroy()
    {
        ActiveFiles.Remove(this);
    }

    void FixedUpdate()
    {
        if (!LevelCompletionFlow.gameplayLocked && canBeAttracted)
        {
            if (!RecycleBin.TryAttractNearest(this))
                FolderDropTarget.TryAttractNearest(this, m_Rigidbody);
        }
    }

    void OnSelectEntered(SelectEnterEventArgs args)
    {
        AssignStoredFolder(null);
        DesktopAudio.current?.Grab();
    }

    void OnSelectExited(SelectExitEventArgs args)
    {
        if (!LevelCompletionFlow.gameplayLocked && !args.isCanceled && isActiveAndEnabled && !m_IsBeingStored && !isGrabbed)
        {
            if (!RecycleBin.TryRecycleNearest(this) && !FolderDropTarget.TryStoreNearest(this))
                DesktopAudio.current?.Drop();
        }
    }

    public static DesktopFileItem FindNearestGrabbed(Vector3 position)
    {
        DesktopFileItem nearest = null;
        var nearestDistanceSquared = float.PositiveInfinity;
        foreach (var file in ActiveFiles)
        {
            if (file == null || !file.isGrabbed || file.isBeingStored)
                continue;

            var distanceSquared = (file.transform.position - position).sqrMagnitude;
            if (distanceSquared < nearestDistanceSquared)
            {
                nearest = file;
                nearestDistanceSquared = distanceSquared;
            }
        }

        return nearest;
    }

    public bool TryBeginStorage()
    {
        if (LevelCompletionFlow.gameplayLocked || !isActiveAndEnabled || m_IsBeingStored || isGrabbed)
            return false;

        m_IsBeingStored = true;
        CaptureStorageState();
        if (TryGetComponent<BlockWorldLabel>(out var label))
            label.SetVisible(false);
        m_GrabInteractable.enabled = false;
        foreach (var collider in m_StorageColliders)
            collider.enabled = false;
        if (m_Rigidbody != null)
        {
            if (!m_Rigidbody.isKinematic)
            {
                m_Rigidbody.linearVelocity = Vector3.zero;
                m_Rigidbody.angularVelocity = Vector3.zero;
            }
            m_Rigidbody.isKinematic = true;
            m_Rigidbody.useGravity = false;
        }
        return true;
    }

    void CaptureStorageState()
    {
        if (m_GrabInteractable == null)
            m_GrabInteractable = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (m_Rigidbody == null)
            m_Rigidbody = GetComponent<Rigidbody>();
        m_StorageWorldScale = transform.lossyScale;
        m_GrabWasEnabled = m_GrabInteractable.enabled;
        m_WasKinematic = m_Rigidbody != null && m_Rigidbody.isKinematic;
        m_UsedGravity = m_Rigidbody != null && m_Rigidbody.useGravity;
        m_StorageColliders = GetComponentsInChildren<Collider>(true);
        m_ColliderStates = new bool[m_StorageColliders.Length];
        storageHalfHeight = 0f;
        for (var index = 0; index < m_StorageColliders.Length; index++)
        {
            var collider = m_StorageColliders[index];
            m_ColliderStates[index] = collider.enabled;
            if (collider.enabled && !collider.isTrigger)
                storageHalfHeight = Mathf.Max(storageHalfHeight, collider.bounds.extents.magnitude);
        }
    }

    public void FinishEjection(Vector3 position, Quaternion rotation)
    {
        if (!m_IsBeingStored)
            throw new System.InvalidOperationException("Cannot eject a file that is not being stored.");

        RestoreAfterStorage(position, rotation);
        AssignStoredFolder(null);
    }

    internal bool BeginRecycling(RecycleBin bin)
    {
        if (!TryBeginStorage())
            return false;
        AssignStoredFolder(null);
        m_RecycleBin = bin;
        transform.SetParent(bin.transform, true);
        return true;
    }

    internal void RestoreRecycled(Vector3 position)
    {
        if (!isRecycled)
            throw new System.InvalidOperationException("Only a recycled file can be restored.");
        m_RecycleBin = null;
        FinishEjection(position, Quaternion.identity);
        gameObject.SetActive(true);
    }

    internal void RevealStoredFile(Vector3 position)
    {
        if (!isStored)
            throw new System.InvalidOperationException("Only a stored file can be revealed from a folder.");

        // Files authored inactive in a scene have not gone through the suction animation.
        if (m_StorageColliders == null)
            CaptureStorageState();
        RestoreAfterStorage(position, Quaternion.identity);
        gameObject.SetActive(true);
    }

    void RestoreAfterStorage(Vector3 position, Quaternion rotation)
    {
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(position, rotation);
        transform.localScale = m_StorageWorldScale;
        ClearSuctionLattice();
        for (var index = 0; index < m_StorageColliders.Length; index++)
            if (m_StorageColliders[index] != null)
                m_StorageColliders[index].enabled = m_ColliderStates[index];
        if (m_Rigidbody != null)
        {
            // Teleport physics too, so interpolation cannot render the previous stored pose.
            m_Rigidbody.position = position;
            m_Rigidbody.rotation = rotation;
            m_Rigidbody.isKinematic = m_WasKinematic;
            m_Rigidbody.useGravity = m_UsedGravity;
            if (!m_WasKinematic)
            {
                m_Rigidbody.linearVelocity = Vector3.zero;
                m_Rigidbody.angularVelocity = Vector3.zero;
            }
        }
        m_IsBeingStored = false;
        m_SuctionResumeTime = Time.time + 1f;
        m_GrabInteractable.enabled = m_GrabWasEnabled;
        if (TryGetComponent<BlockWorldLabel>(out var label))
            label.SetVisible(true);
    }

    public void AssignStoredFolder(FolderDropTarget folder)
    {
        if (m_StoredFolder != null && m_StoredFolder != folder)
            m_StoredFolder.RemoveStoredFile(this);

        m_StoredFolder = folder;
        if (folder != null)
            folder.AddStoredFile(this);
    }

    public void SuspendSuction()
    {
        m_SuctionResumeTime = Time.time + 1f;
    }

    internal static Lattice.Lattice PrepareSuctionLattice(Transform owner, Lattice.Lattice lattice, float narrowing)
    {
        if (lattice == null)
        {
            var child = owner.Find("Suction Lattice");
            if (child == null)
            {
                child = new GameObject("Suction Lattice").transform;
                child.SetParent(owner, false);
            }
            if (!child.TryGetComponent(out lattice))
            {
                lattice = child.gameObject.AddComponent<Lattice.Lattice>();
                lattice.Setup(2, 2, 2);
            }
        }
        for (var z = 0; z < 2; z++)
        for (var y = 0; y < 2; y++)
        for (var x = 0; x < 2; x++)
        {
            var coordinates = new Vector3Int(x, y, z);
            var point = lattice.GetHandleBasePosition(coordinates);
            var width = z == 0 ? narrowing : 1f;
            lattice.SetHandlePosition(coordinates, new Vector3(point.x * width, point.y * width, point.z));
        }
        return lattice;
    }

    public void ApplySuctionLattice(Lattice.Lattice lattice)
    {
        if (m_SuctionModifier == null)
        {
            m_SuctionModifier = gameObject.AddComponent<LatticeModifier>();
            m_SuctionModifier.enabled = false;
        }

        var latticeItem = m_SuctionModifier.Lattices[0];
        if (latticeItem.Lattice == lattice && m_SuctionModifier.enabled)
            return;

        latticeItem.Lattice = lattice;
        latticeItem.Interpolation = InterpolationMethod.LinearSmooth;
        latticeItem.Global = false;
        latticeItem.Mask.Vertex.Type = LatticeMask.VertexSettings.MaskType.Constant;
        latticeItem.Mask.Vertex.Multiplier = 1f;
        m_SuctionModifier.Lattices[0] = latticeItem;
        m_SuctionModifier.enabled = true;
        m_SuctionModifier.RequestUpdate();
    }

    public void ClearSuctionLattice()
    {
        if (m_SuctionModifier != null)
            m_SuctionModifier.enabled = false;
    }
}
