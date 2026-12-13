using System;
using System.Collections;
using System.Collections.Generic;
using Lattice;
using UnityEngine;
using UnityEngine.Serialization;


public sealed class FolderDropTarget : MonoBehaviour
{
    static readonly HashSet<FolderDropTarget> ActiveFolders = new();

    [SerializeField]
    [Tooltip("Display name shown above this folder.")]
    string m_FolderName = "Folder";

    [SerializeField, Tooltip("Start the displayed path at this folder instead of Desktop (e.g. This Computer).")]
    bool m_IsPathRoot;

    [SerializeField, Tooltip("Open the playable Desktop instead of storing files in this folder.")]
    bool m_DesktopShortcut;

    [SerializeField]
    [Tooltip("Color of the projected text displayed above this folder.")]
    Color m_LabelTextColor = Color.white;

    [SerializeField]
    [Tooltip("Suggested file type for this folder. All file types can be stored.")]
    string m_AcceptedFileType = "Red";

    [SerializeField, Min(0.01f)]
    [FormerlySerializedAs("m_CaptureRadius")]
    [Tooltip("Radius of the wide end of the hopper, aimed at the nearest grabbed file.")]
    float m_HopperMouthRadius = 1.25f;

    [SerializeField, Min(0.01f)]
    [Tooltip("Radius of the narrow end of the hopper at the folder.")]
    float m_HopperThroatRadius = 0.18f;

    [SerializeField, Min(0.01f)]
    [Tooltip("Distance the hopper extends toward the nearest grabbed file. It keeps its last heading after release.")]
    float m_HopperLength = 1.5f;

    [Header("Suction")]
    [SerializeField, Min(0f)]
    [Tooltip("Acceleration pulling matching files toward this folder, including while they are grabbed.")]
    float m_SuctionAcceleration = 18f;

    [SerializeField, Min(0.01f)]
    [Tooltip("Time taken to pull a captured file fully inside the folder.")]
    float m_SuctionDuration = 0.8f;

    [SerializeField]
    [Tooltip("Center offset in the hopper's local aiming space, in meters.")]
    Vector3 m_SuctionPointOffset;

    [SerializeField, Range(-180f, 180f)]
    [Tooltip("Rolls the suction lattice around its aiming direction.")]
    float m_SuctionRollDegrees;

    [Header("Suction Visuals")]
    [SerializeField, Range(0.05f, 1f)]
    [Tooltip("How narrow files become across the direction of travel.")]
    float m_LatticeNarrowing = 0.25f;

    [SerializeField, Range(1f, 3f)]
    [Tooltip("How much files stretch toward the folder while being captured.")]
    float m_LatticeStretch = 1.5f;

    [SerializeField]
    [Tooltip("Controls the file's movement toward the folder over the suction duration.")]
    AnimationCurve m_SuctionMotionCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [SerializeField]
    [Tooltip("Controls when narrowing and stretching reach full strength.")]
    AnimationCurve m_SuctionShapeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [SerializeField, Range(0f, 0.95f)]
    [Tooltip("Normalized point in the animation at which the file starts shrinking to nothing.")]
    float m_DisappearStart = 0.7f;

    [SerializeField, Range(-720f, 720f)]
    [Tooltip("Rotation around the suction direction during capture.")]
    float m_SuctionSpinDegrees;

    Lattice.Lattice m_SuctionLattice;
    Quaternion m_LastGrabbedRotation;
    bool m_HasGrabbedDirection;
    [SerializeField, HideInInspector]
    List<DesktopFileItem> m_StoredFiles = new();
    int m_ContentsVersion;

    public string folderName => m_FolderName;
    public bool isPathRoot => m_IsPathRoot;
    public bool isDesktopShortcut => m_DesktopShortcut;
    public Color labelTextColor => m_LabelTextColor;
    public string acceptedFileType => m_AcceptedFileType;
    public Vector3 suctionPoint => SuctionPoint;
    public Quaternion suctionRotation => SuctionRotation;
    public Quaternion playerFacingRotation => PlayerFacingRotation;
    public float hopperMouthRadius => m_HopperMouthRadius;
    public float hopperThroatRadius => m_HopperThroatRadius;
    public float hopperLength => m_HopperLength;
    public bool hasSubfolders
    {
        get
        {
            if (TryGetComponent<FolderWorkspace>(out var workspace) && workspace.hasDetachedSubfolders)
                return true;
            foreach (var folder in GetComponentsInChildren<FolderDropTarget>(true))
                if (folder != this)
                    return true;
            return false;
        }
    }
    public IReadOnlyList<DesktopFileItem> storedFiles
    {
        get
        {
            SyncStoredFiles();
            return m_StoredFiles;
        }
    }
    public int contentsVersion
    {
        get
        {
            SyncStoredFiles();
            return m_ContentsVersion;
        }
    }

    public DesktopFileItem[] GetStoredFilesSnapshot(out int version)
    {
        SyncStoredFiles();
        version = m_ContentsVersion;
        return m_StoredFiles.ToArray();
    }

    void OnEnable()
    {
        if (!TryGetComponent<BlockWorldLabel>(out _))
            gameObject.AddComponent<BlockWorldLabel>();
        if (!TryGetComponent<DesktopInteractionOutline>(out _))
            gameObject.AddComponent<DesktopInteractionOutline>();

        if (Application.isPlaying)
            EnsureSuctionLattice();
        m_ContentsVersion++;
        SyncStoredFiles();
        if (!m_DesktopShortcut)
            ActiveFolders.Add(this);
    }

    void OnDisable()
    {
        ActiveFolders.Remove(this);
        m_HasGrabbedDirection = false;
    }

    void LateUpdate()
    {
        UpdateAim();
        EnsureSuctionLattice();
    }

    void UpdateAim(DesktopFileItem releasedFile = null)
    {
        var target = DesktopFileItem.FindNearestGrabbed(transform.position);
        if (releasedFile != null && (target == null ||
            (releasedFile.transform.position - transform.position).sqrMagnitude <
            (target.transform.position - transform.position).sqrMagnitude))
            target = releasedFile;

        if (target == null)
            return;

        var direction = target.transform.position - transform.position;
        if (direction.sqrMagnitude <= 0.000001f)
            return;

        var aimUp = Mathf.Abs(Vector3.Dot(direction.normalized, Vector3.up)) > 0.99f
            ? Vector3.forward
            : Vector3.up;
        m_LastGrabbedRotation = Quaternion.LookRotation(direction, aimUp);
        m_HasGrabbedDirection = true;
    }

    void OnDrawGizmos()
    {
        var previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(SuctionPoint, SuctionRotation, Vector3.one);
        Gizmos.color = new Color(0.1f, 0.5f, 1f, 1f);
        DrawWireHopper();
        Gizmos.matrix = previousMatrix;
    }

    public static bool TryStoreNearest(DesktopFileItem file)
    {
        if (LevelCompletionFlow.gameplayLocked || file == null || !file.isActiveAndEnabled || file.isGrabbed || file.isBeingStored)
            return false;

        FolderDropTarget nearestFolder = null;
        var nearestDistanceSquared = float.PositiveInfinity;

        foreach (var folder in ActiveFolders)
        {
            // XRI has removed the selecting hand by the time the release event arrives.
            folder.UpdateAim(file);

            var distanceSquared = (folder.SuctionPoint - file.transform.position).sqrMagnitude;
            if (folder.ContainsInSuctionVolume(file.transform.position) &&
                distanceSquared < nearestDistanceSquared)
            {
                nearestFolder = folder;
                nearestDistanceSquared = distanceSquared;
            }
        }

        if (nearestFolder == null)
            return false;

        nearestFolder.Store(file);
        return true;
    }

    public static bool TryAttractNearest(DesktopFileItem file, Rigidbody body)
    {
        if (LevelCompletionFlow.gameplayLocked || file == null || body == null || !file.canBeAttracted)
            return false;

        FolderDropTarget nearestFolder = null;
        var nearestDistanceSquared = float.PositiveInfinity;

        foreach (var folder in ActiveFolders)
        {
            folder.UpdateAim();

            var distanceSquared = (folder.SuctionPoint - body.worldCenterOfMass).sqrMagnitude;
            if (folder.ContainsInSuctionVolume(body.worldCenterOfMass) &&
                distanceSquared < nearestDistanceSquared)
            {
                nearestFolder = folder;
                nearestDistanceSquared = distanceSquared;
            }
        }

        if (nearestFolder == null)
        {
            file.ClearSuctionLattice();
            return false;
        }

        nearestFolder.Attract(file, body, Mathf.Sqrt(nearestDistanceSquared));
        return true;
    }

    Quaternion PlayerFacingRotation
    {
        get
        {
            // Keep the last held heading after release, so the drop volume cannot jump away.
            if (m_HasGrabbedDirection)
                return m_LastGrabbedRotation;

            var playerCamera = Camera.main;
            if (playerCamera == null)
                return transform.rotation;

            var directionToPlayer = playerCamera.transform.position - transform.position;
            if (directionToPlayer.sqrMagnitude <= 0.000001f)
                return transform.rotation;

            var up = playerCamera.transform.up;
            if (Vector3.Cross(directionToPlayer, up).sqrMagnitude <= 0.000001f)
                up = transform.up;

            return Quaternion.LookRotation(directionToPlayer.normalized, up);
        }
    }

    Quaternion SuctionRotation =>
        PlayerFacingRotation * Quaternion.AngleAxis(m_SuctionRollDegrees, Vector3.forward);

    Vector3 SuctionPoint =>
        transform.position + SuctionRotation * m_SuctionPointOffset;

    bool ContainsInSuctionVolume(Vector3 worldPosition)
    {
        var localPosition = Quaternion.Inverse(SuctionRotation) * (worldPosition - SuctionPoint);
        if (localPosition.z < 0f || localPosition.z > m_HopperLength)
            return false;

        var normalizedDepth = localPosition.z / Mathf.Max(m_HopperLength, 0.01f);
        var radius = Mathf.Lerp(m_HopperThroatRadius, m_HopperMouthRadius, normalizedDepth);
        return new Vector2(localPosition.x, localPosition.y).sqrMagnitude <= radius * radius;
    }

    void Attract(DesktopFileItem file, Rigidbody body, float distance)
    {
        EnsureSuctionLattice();
        file.ApplySuctionLattice(m_SuctionLattice);

        if (distance <= 0.0001f || body.isKinematic)
            return;

        var direction = (SuctionPoint - body.worldCenterOfMass) / distance;
        var strength = 1f - Mathf.Clamp01(distance / Mathf.Max(m_HopperLength, 0.01f));
        body.AddForce(direction * m_SuctionAcceleration * Mathf.Lerp(0.35f, 1f, strength), ForceMode.Acceleration);
    }

    void Store(DesktopFileItem file)
    {
        if (!file.TryBeginStorage())
            return;

        file.AssignStoredFolder(this);

        EnsureSuctionLattice();
        file.ApplySuctionLattice(m_SuctionLattice);

        var grabInteractable = file.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        grabInteractable.enabled = false;

        if (file.TryGetComponent<Rigidbody>(out var body))
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.useGravity = false;
            body.isKinematic = true;
        }

        foreach (var fileCollider in file.GetComponentsInChildren<Collider>())
            fileCollider.enabled = false;

        file.NotifyStorageStarted();
        StartCoroutine(StoreRoutine(file));
    }

    internal void AddStoredFile(DesktopFileItem file)
    {
        if (!m_StoredFiles.Contains(file))
        {
            m_StoredFiles.Add(file);
            m_ContentsVersion++;
        }
    }

    internal void RemoveStoredFile(DesktopFileItem file)
    {
        if (m_StoredFiles.Remove(file))
            m_ContentsVersion++;
    }

    void SyncStoredFiles()
    {
        for (var index = m_StoredFiles.Count - 1; index >= 0; index--)
        {
            var file = m_StoredFiles[index];
            if (!OwnsFile(file))
            {
                m_StoredFiles.RemoveAt(index);
                m_ContentsVersion++;
            }
        }

        foreach (var file in GetComponentsInChildren<DesktopFileItem>(true))
        {
            if (OwnsFile(file))
                AddStoredFile(file);
        }
    }

    bool OwnsFile(DesktopFileItem file)
    {
        // Explicit ownership starts before suction reparents and deactivates the file.
        return file != null && (file.storedFolder != null
            ? file.storedFolder == this
            : FindContainingFolder(file.transform) == this);
    }

    internal static FolderDropTarget FindContainingFolder(Transform item)
    {
        var current = item.parent;
        while (current != null)
        {
            if (current.TryGetComponent<FolderDropTarget>(out var folder))
                return folder;
            current = current.parent;
        }

        return null;
    }

    IEnumerator StoreRoutine(DesktopFileItem file)
    {
        var fileTransform = file.transform;
        var startPosition = fileTransform.position;
        var startRotation = fileTransform.rotation;
        var startScale = fileTransform.localScale;
        var duration = Mathf.Max(m_SuctionDuration, 0.01f);
        var elapsed = 0f;

        while (elapsed < duration)
        {
            if (file == null)
                yield break;
            elapsed += Time.deltaTime;
            var normalizedTime = Mathf.Clamp01(elapsed / duration);
            ApplyStoragePose(fileTransform, startPosition, startRotation, startScale, normalizedTime);
            yield return null;
        }

        if (file == null)
            yield break;

        fileTransform.SetParent(transform, true);
        fileTransform.position = SuctionPoint;
        file.gameObject.SetActive(false);
    }

    void ApplyStoragePose(Transform file, Vector3 outsidePosition, Quaternion outsideRotation,
        Vector3 outsideScale, float time)
    {
        var movement = EvaluateCurve(m_SuctionMotionCurve, time);
        var shape = EvaluateCurve(m_SuctionShapeCurve, time);
        var width = Mathf.Lerp(1f, m_LatticeNarrowing, shape);
        var length = Mathf.Lerp(1f, m_LatticeStretch, shape);
        var visibility = time <= m_DisappearStart
            ? 1f
            : 1f - Mathf.InverseLerp(m_DisappearStart, 1f, time);
        file.position = Vector3.LerpUnclamped(outsidePosition, SuctionPoint, movement);
        file.rotation = Quaternion.Slerp(outsideRotation,
            SuctionRotation * Quaternion.Euler(0f, 180f, 0f), movement) *
            Quaternion.AngleAxis(m_SuctionSpinDegrees * movement, Vector3.forward);
        file.localScale = Vector3.Scale(outsideScale, new Vector3(width, width, length)) * visibility;
    }

    void EnsureSuctionLattice()
    {
        if (m_SuctionLattice == null)
        {
            var latticeTransform = transform.Find("Suction Lattice");
            if (latticeTransform == null)
            {
                latticeTransform = new GameObject("Suction Lattice").transform;
                latticeTransform.SetParent(transform, false);
            }

            m_SuctionLattice = latticeTransform.GetComponent<Lattice.Lattice>();
            if (m_SuctionLattice == null)
            {
                m_SuctionLattice = latticeTransform.gameObject.AddComponent<Lattice.Lattice>();
                m_SuctionLattice.Setup(2, 2, 2);
            }
        }

        var latticeObject = m_SuctionLattice.transform;
        latticeObject.SetPositionAndRotation(
            SuctionPoint + SuctionRotation * Vector3.forward * (m_HopperLength * 0.5f),
            SuctionRotation);
        var scale = transform.lossyScale;
        latticeObject.localScale = new Vector3(
            m_HopperMouthRadius * 2f / Mathf.Max(Mathf.Abs(scale.x), 0.0001f),
            m_HopperMouthRadius * 2f / Mathf.Max(Mathf.Abs(scale.y), 0.0001f),
            m_HopperLength / Mathf.Max(Mathf.Abs(scale.z), 0.0001f));

        for (var z = 0; z < 2; z++)
        {
            for (var y = 0; y < 2; y++)
            {
                for (var x = 0; x < 2; x++)
                {
                    var coordinates = new Vector3Int(x, y, z);
                    var basePosition = m_SuctionLattice.GetHandleBasePosition(coordinates);
                    var narrowing = z == 0 ? m_LatticeNarrowing : 1f;
                    var deformedPosition = new Vector3(
                        basePosition.x * narrowing,
                        basePosition.y * narrowing,
                        basePosition.z);
                    m_SuctionLattice.SetHandlePosition(coordinates, deformedPosition);
                }
            }
        }
    }

    void DrawWireHopper()
    {
        const int segments = 24;
        for (var index = 0; index < segments; index++)
        {
            var angle = index * Mathf.PI * 2f / segments;
            var nextAngle = (index + 1) * Mathf.PI * 2f / segments;
            var throat = new Vector3(
                Mathf.Cos(angle) * m_HopperThroatRadius,
                Mathf.Sin(angle) * m_HopperThroatRadius,
                0f);
            var nextThroat = new Vector3(
                Mathf.Cos(nextAngle) * m_HopperThroatRadius,
                Mathf.Sin(nextAngle) * m_HopperThroatRadius,
                0f);
            var mouth = new Vector3(
                Mathf.Cos(angle) * m_HopperMouthRadius,
                Mathf.Sin(angle) * m_HopperMouthRadius,
                m_HopperLength);
            var nextMouth = new Vector3(
                Mathf.Cos(nextAngle) * m_HopperMouthRadius,
                Mathf.Sin(nextAngle) * m_HopperMouthRadius,
                m_HopperLength);

            Gizmos.DrawLine(throat, nextThroat);
            Gizmos.DrawLine(mouth, nextMouth);
            if (index % 3 == 0)
                Gizmos.DrawLine(throat, mouth);
        }
    }

    static float EvaluateCurve(AnimationCurve curve, float time)
    {
        return curve == null ? time : curve.Evaluate(time);
    }
}
