using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter))]
public sealed class AdaptivePlaneBoundary : MonoBehaviour
{
    const string WestWallName = "Boundary West";
    const string EastWallName = "Boundary East";
    const string SouthWallName = "Boundary South";
    const string NorthWallName = "Boundary North";

    [SerializeField, Min(0.01f)]
    [Tooltip("World-space height of the invisible walls.")]
    float m_WallHeight = 3f;

    [SerializeField, Min(0.01f)]
    [Tooltip("World-space thickness of the invisible walls.")]
    float m_WallThickness = 0.2f;

    [SerializeField, Min(0f)]
    [Tooltip("Distance maintained between the player and the plane edge.")]
    float m_PlayerEdgePadding = 0.25f;

    [SerializeField]
    [Tooltip("Keeps the active XR player camera inside the plane boundaries.")]
    bool m_ClampPlayer = true;

    MeshFilter m_MeshFilter;
    bool m_RebuildRequested;

    void OnEnable()
    {
        if (!TryGetComponent<DesktopPlatform>(out _))
            gameObject.AddComponent<DesktopPlatform>();
        m_MeshFilter = GetComponent<MeshFilter>();
        RebuildWalls();
        if (!TryGetComponent<DesktopWallStatus>(out _))
            gameObject.AddComponent<DesktopWallStatus>();
        if (!TryGetComponent<ComputerHardwareEnclosure>(out _))
            gameObject.AddComponent<ComputerHardwareEnclosure>();
        Application.onBeforeRender += OnBeforeRender;
    }

    void OnDisable()
    {
        Application.onBeforeRender -= OnBeforeRender;
    }

    [BeforeRenderOrder(1000)]
    void OnBeforeRender()
    {
        if (Application.isPlaying && m_ClampPlayer)
            ClampPlayerToPlane();
    }

    void OnValidate()
    {
        m_RebuildRequested = true;
    }

    void Update()
    {
        if (transform.hasChanged || m_RebuildRequested)
        {
            m_MeshFilter = GetComponent<MeshFilter>();
            RebuildWalls();
            transform.hasChanged = false;
            m_RebuildRequested = false;
        }
    }

    void LateUpdate()
    {
        if (Application.isPlaying && m_ClampPlayer)
            ClampPlayerToPlane();
    }

    void RebuildWalls()
    {
        if (m_MeshFilter == null || m_MeshFilter.sharedMesh == null)
            return;

        var bounds = m_MeshFilter.sharedMesh.bounds;
        var scale = transform.lossyScale;
        var localThicknessX = m_WallThickness / Mathf.Max(Mathf.Abs(scale.x), 0.0001f);
        var localThicknessZ = m_WallThickness / Mathf.Max(Mathf.Abs(scale.z), 0.0001f);
        var localHeight = m_WallHeight / Mathf.Max(Mathf.Abs(scale.y), 0.0001f);
        var centerY = bounds.max.y + localHeight * 0.5f;

        ConfigureWall(
            WestWallName,
            new Vector3(bounds.min.x - localThicknessX * 0.5f, centerY, bounds.center.z),
            new Vector3(localThicknessX, localHeight, bounds.size.z + localThicknessZ * 2f));

        ConfigureWall(
            EastWallName,
            new Vector3(bounds.max.x + localThicknessX * 0.5f, centerY, bounds.center.z),
            new Vector3(localThicknessX, localHeight, bounds.size.z + localThicknessZ * 2f));

        ConfigureWall(
            SouthWallName,
            new Vector3(bounds.center.x, centerY, bounds.min.z - localThicknessZ * 0.5f),
            new Vector3(bounds.size.x, localHeight, localThicknessZ));

        ConfigureWall(
            NorthWallName,
            new Vector3(bounds.center.x, centerY, bounds.max.z + localThicknessZ * 0.5f),
            new Vector3(bounds.size.x, localHeight, localThicknessZ));
    }

    void ConfigureWall(string wallName, Vector3 localPosition, Vector3 localSize)
    {
        var wallTransform = transform.Find(wallName);
        if (wallTransform == null)
        {
            var wall = new GameObject(wallName);
            wallTransform = wall.transform;
            wallTransform.SetParent(transform, false);
        }

        wallTransform.SetLocalPositionAndRotation(localPosition, Quaternion.identity);
        wallTransform.localScale = Vector3.one;

        var wallCollider = wallTransform.GetComponent<BoxCollider>();
        if (wallCollider == null)
            wallCollider = wallTransform.gameObject.AddComponent<BoxCollider>();

        wallCollider.center = Vector3.zero;
        wallCollider.size = localSize;
        wallCollider.isTrigger = false;
    }

    void ClampPlayerToPlane()
    {
        var playerCamera = Camera.main;
        if (playerCamera == null || m_MeshFilter == null || m_MeshFilter.sharedMesh == null)
            return;

        var bounds = m_MeshFilter.sharedMesh.bounds;
        var scale = transform.lossyScale;
        var paddingX = m_PlayerEdgePadding / Mathf.Max(Mathf.Abs(scale.x), 0.0001f);
        var paddingZ = m_PlayerEdgePadding / Mathf.Max(Mathf.Abs(scale.z), 0.0001f);
        var playerLocalPosition = transform.InverseTransformPoint(playerCamera.transform.position);

        var minimumX = Mathf.Min(bounds.min.x + paddingX, bounds.center.x);
        var maximumX = Mathf.Max(bounds.max.x - paddingX, bounds.center.x);
        var minimumZ = Mathf.Min(bounds.min.z + paddingZ, bounds.center.z);
        var maximumZ = Mathf.Max(bounds.max.z - paddingZ, bounds.center.z);
        var clampedLocalPosition = playerLocalPosition;
        clampedLocalPosition.x = Mathf.Clamp(playerLocalPosition.x, minimumX, maximumX);
        clampedLocalPosition.z = Mathf.Clamp(playerLocalPosition.z, minimumZ, maximumZ);

        var correction = transform.TransformPoint(clampedLocalPosition) - playerCamera.transform.position;
        correction.y = 0f;

        if (correction.sqrMagnitude > 0.000001f)
            playerCamera.transform.root.position += correction;
    }
}
