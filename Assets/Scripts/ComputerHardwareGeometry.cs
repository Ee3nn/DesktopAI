using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural 3D mesh builders and high-detail PBR/emissive textures for the dark PC hardware interior.
/// </summary>
internal static class ComputerHardwareGeometry
{
    internal sealed class MeshBuilder
    {
        readonly List<Vector3> m_Vertices = new(4096);
        readonly List<Vector3> m_Normals = new(4096);
        readonly List<Vector2> m_Uvs = new(4096);
        readonly List<Color32> m_Colors = new(4096);
        readonly List<int>[] m_Submeshes;

        public MeshBuilder(int submeshCount)
        {
            m_Submeshes = new List<int>[submeshCount];
            for (var i = 0; i < submeshCount; i++)
                m_Submeshes[i] = new List<int>(512);
        }

        public void AddQuad(int submesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 outwardNormal, Vector2 uvA, Vector2 uvB, Vector2 uvC, Vector2 uvD, Color32 color)
        {
            var n = outwardNormal.sqrMagnitude > 1e-6f ? outwardNormal.normalized : Vector3.Cross(b - a, c - a).normalized;
            var flip = Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f;
            var i = m_Vertices.Count;
            m_Vertices.Add(a);
            m_Vertices.Add(b);
            m_Vertices.Add(c);
            m_Vertices.Add(d);
            m_Normals.Add(n);
            m_Normals.Add(n);
            m_Normals.Add(n);
            m_Normals.Add(n);
            m_Uvs.Add(uvA);
            m_Uvs.Add(uvB);
            m_Uvs.Add(uvC);
            m_Uvs.Add(uvD);
            m_Colors.Add(color);
            m_Colors.Add(color);
            m_Colors.Add(color);
            m_Colors.Add(color);

            var tris = m_Submeshes[submesh];
            if (!flip)
            {
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            else
            {
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }
        }

        public void AddQuad(int submesh, Vector3 center, Vector3 right, Vector3 up,
            float width, float height, Vector3 outwardNormal,
            float uvTileX = 1f, float uvTileY = 1f, Color32? color = null)
        {
            var r = right * (width * 0.5f);
            var u = up * (height * 0.5f);
            var c32 = color ?? new Color32(255, 255, 255, 255);
            AddQuad(submesh,
                center - r - u, center - r + u, center + r + u, center + r - u,
                outwardNormal,
                new Vector2(0f, 0f), new Vector2(0f, uvTileY),
                new Vector2(uvTileX, uvTileY), new Vector2(uvTileX, 0f), c32);
        }

        public void AddBox(int submesh, Vector3 center, Vector3 size, Quaternion rotation,
            float uvPerMeter = 0.5f, Color32? color = null)
        {
            var r = rotation * Vector3.right;
            var u = rotation * Vector3.up;
            var f = rotation * Vector3.forward;
            var hx = size.x * 0.5f;
            var hy = size.y * 0.5f;
            var hz = size.z * 0.5f;
            var c32 = color ?? new Color32(255, 255, 255, 255);
            var tx = Mathf.Max(0.1f, size.x * uvPerMeter);
            var ty = Mathf.Max(0.1f, size.y * uvPerMeter);
            var tz = Mathf.Max(0.1f, size.z * uvPerMeter);

            AddQuad(submesh, center + f * hz, r, u, size.x, size.y, f, tx, ty, c32);
            AddQuad(submesh, center - f * hz, -r, u, size.x, size.y, -f, tx, ty, c32);
            AddQuad(submesh, center + r * hx, -f, u, size.z, size.y, r, tz, ty, c32);
            AddQuad(submesh, center - r * hx, f, u, size.z, size.y, -r, tz, ty, c32);
            AddQuad(submesh, center + u * hy, r, -f, size.x, size.z, u, tx, tz, c32);
            AddQuad(submesh, center - u * hy, r, f, size.x, size.z, -u, tx, tz, c32);
        }

        public void AddCylinder(int submesh, Vector3 baseCenter, Vector3 axis, float radius, float height,
            int segments = 14, bool capStart = false, bool capEnd = true, Color32? color = null)
        {
            var dir = axis.normalized;
            var refUp = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
            var tangent = Vector3.Cross(refUp, dir).normalized;
            var bitangent = Vector3.Cross(dir, tangent).normalized;
            var c32 = color ?? new Color32(255, 255, 255, 255);
            var topCenter = baseCenter + dir * height;

            for (var s = 0; s < segments; s++)
            {
                var a0 = s / (float)segments * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)segments * Mathf.PI * 2f;
                var n0 = tangent * Mathf.Cos(a0) + bitangent * Mathf.Sin(a0);
                var n1 = tangent * Mathf.Cos(a1) + bitangent * Mathf.Sin(a1);
                var nm = (n0 + n1).normalized;
                var b0 = baseCenter + n0 * radius;
                var b1 = baseCenter + n1 * radius;
                var t0 = topCenter + n0 * radius;
                var t1 = topCenter + n1 * radius;
                var u0 = s / (float)segments;
                var u1 = (s + 1) / (float)segments;
                AddQuad(submesh, b0, t0, t1, b1, nm,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f), c32);

                if (capEnd)
                    AddQuad(submesh, topCenter, t0, t1, topCenter, dir,
                        new Vector2(0.5f, 0.5f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(0.5f, 0.5f), c32);
                if (capStart)
                    AddQuad(submesh, baseCenter, b1, b0, baseCenter, -dir,
                        new Vector2(0.5f, 0.5f), new Vector2(u1, 0f), new Vector2(u0, 0f), new Vector2(0.5f, 0.5f), c32);
            }
        }

        /// <summary>
        /// Builds a realistic square-to-circle PC cooling fan shroud with chamfered outer frame,
        /// recessed circular bore wall, and rear stator cross-struts.
        /// </summary>
        public void AddFanHousing(int submesh, Vector3 center, Vector3 right, Vector3 up, Vector3 forward,
            float size, float depth, float boreRadius, int circleSegments = 24, Color32? color = null)
        {
            var c32 = color ?? new Color32(255, 255, 255, 255);
            var half = size * 0.5f;
            var frontZ = forward * (depth * 0.5f);
            var backZ = -forward * (depth * 0.5f);

            // Outer side perimeter of the square shroud.
            AddQuad(submesh, center + up * half, right, forward, size, depth, up, 1f, 0.3f, c32);
            AddQuad(submesh, center - up * half, right, -forward, size, depth, -up, 1f, 0.3f, c32);
            AddQuad(submesh, center + right * half, -up, forward, size, depth, right, 1f, 0.3f, c32);
            AddQuad(submesh, center - right * half, up, forward, size, depth, -right, 1f, 0.3f, c32);

            // Front face connecting the square perimeter seamlessly to the circular fan bore,
            // plus the inner cylindrical bore wall.
            for (var s = 0; s < circleSegments; s++)
            {
                var a0 = s / (float)circleSegments * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)circleSegments * Mathf.PI * 2f;
                var dir0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                var dir1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));

                var outer0 = ProjectToSquare(dir0, half);
                var outer1 = ProjectToSquare(dir1, half);
                var inner0 = dir0 * boreRadius;
                var inner1 = dir1 * boreRadius;

                var fo0 = center + right * outer0.x + up * outer0.y + frontZ;
                var fo1 = center + right * outer1.x + up * outer1.y + frontZ;
                var fi0 = center + right * inner0.x + up * inner0.y + frontZ;
                var fi1 = center + right * inner1.x + up * inner1.y + frontZ;
                var bi0 = center + right * inner0.x + up * inner0.y + backZ;
                var bi1 = center + right * inner1.x + up * inner1.y + backZ;

                // Front ring face.
                AddQuad(submesh, fi0, fo0, fo1, fi1, forward,
                    new Vector2(inner0.x / size + 0.5f, inner0.y / size + 0.5f),
                    new Vector2(outer0.x / size + 0.5f, outer0.y / size + 0.5f),
                    new Vector2(outer1.x / size + 0.5f, outer1.y / size + 0.5f),
                    new Vector2(inner1.x / size + 0.5f, inner1.y / size + 0.5f), c32);

                // Inner cylindrical bore wall facing toward the fan center.
                var inward = -(right * (dir0.x + dir1.x) + up * (dir0.y + dir1.y)).normalized;
                AddQuad(submesh, bi0, fi0, fi1, bi1, inward,
                    new Vector2(s / (float)circleSegments, 0f),
                    new Vector2(s / (float)circleSegments, 1f),
                    new Vector2((s + 1) / (float)circleSegments, 1f),
                    new Vector2((s + 1) / (float)circleSegments, 0f), c32);
            }

            // Recessed dark back plate + 4 diagonal stator support bars behind the blades.
            AddQuad(submesh, center + backZ + forward * 0.02f, right, up, size * 0.96f, size * 0.96f, forward, 1f, 1f, c32);
            var rot = Quaternion.LookRotation(forward, up);
            for (var i = 0; i < 4; i++)
            {
                var strutRot = rot * Quaternion.Euler(0f, 0f, 45f + i * 90f);
                AddBox(submesh, center + backZ + forward * (depth * 0.18f),
                    new Vector3(boreRadius * 1.92f, size * 0.032f, depth * 0.14f), strutRot, 0.5f, c32);
            }
        }

        /// <summary>
        /// Builds a chamfered octagonal bracket (CPU retention housing / waterblock frame).
        /// </summary>
        public void AddOctagonFrame(int submesh, Vector3 center, Vector3 right, Vector3 up, Vector3 forward,
            float outerRadius, float innerRadius, float depth, Color32? color = null)
        {
            var c32 = color ?? new Color32(255, 255, 255, 255);
            var frontZ = forward * (depth * 0.5f);
            var backZ = -forward * (depth * 0.5f);

            for (var s = 0; s < 8; s++)
            {
                var a0 = (s + 0.5f) / 8f * Mathf.PI * 2f;
                var a1 = (s + 1.5f) / 8f * Mathf.PI * 2f;
                var d0 = right * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                var d1 = right * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                var mid = (d0 + d1).normalized;

                var fo0 = center + d0 * outerRadius + frontZ;
                var fo1 = center + d1 * outerRadius + frontZ;
                var fi0 = center + d0 * innerRadius + frontZ;
                var fi1 = center + d1 * innerRadius + frontZ;
                var bo0 = center + d0 * outerRadius + backZ;
                var bo1 = center + d1 * outerRadius + backZ;
                var bi0 = center + d0 * innerRadius + backZ;
                var bi1 = center + d1 * innerRadius + backZ;

                // Front chamfered face.
                AddQuad(submesh, fi0, fo0, fo1, fi1, forward,
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right, c32);
                // Outer wall.
                AddQuad(submesh, bo0, fo0, fo1, bo1, mid,
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right, c32);
                // Inner wall facing the CPU die.
                AddQuad(submesh, bi0, fi0, fi1, bi1, -mid,
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right, c32);
            }
        }

        /// <summary>
        /// Builds a smooth circular bezel ring (AIO CPU LCD cooler housing / shroud ring).
        /// </summary>
        public void AddCircularFrame(int submesh, Vector3 center, Vector3 right, Vector3 up, Vector3 forward,
            float outerRadius, float innerRadius, float depth, int segments = 32, Color32? color = null)
        {
            var c32 = color ?? new Color32(255, 255, 255, 255);
            var frontZ = forward * (depth * 0.5f);
            var backZ = -forward * (depth * 0.5f);

            for (var s = 0; s < segments; s++)
            {
                var a0 = s / (float)segments * Mathf.PI * 2f;
                var a1 = (s + 1) / (float)segments * Mathf.PI * 2f;
                var d0 = right * Mathf.Cos(a0) + up * Mathf.Sin(a0);
                var d1 = right * Mathf.Cos(a1) + up * Mathf.Sin(a1);
                var mid = (d0 + d1).normalized;

                var fo0 = center + d0 * outerRadius + frontZ;
                var fo1 = center + d1 * outerRadius + frontZ;
                var fi0 = center + d0 * innerRadius + frontZ;
                var fi1 = center + d1 * innerRadius + frontZ;
                var bo0 = center + d0 * outerRadius + backZ;
                var bo1 = center + d1 * outerRadius + backZ;
                var bi0 = center + d0 * innerRadius + backZ;
                var bi1 = center + d1 * innerRadius + backZ;

                var u0 = s / (float)segments;
                var u1 = (s + 1) / (float)segments;
                AddQuad(submesh, fi0, fo0, fo1, fi1, forward,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f), c32);
                AddQuad(submesh, bo0, fo0, fo1, bo1, mid,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f), c32);
                AddQuad(submesh, bi0, fi0, fi1, bi1, -mid,
                    new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f), c32);
            }
        }

        /// <summary>
        /// Extrudes a smooth 3D circular conduit/cable tube along a polyline using parallel-transport
        /// frames and continuous arc-length UVs so shader current pulses flow seamlessly around bends.
        /// </summary>
        public void AddTube(int submesh, IReadOnlyList<Vector3> points, float radius,
            int radialSegments, Color32 vertexColor)
        {
            if (points == null || points.Count < 2)
                return;

            var count = points.Count;
            var tangents = new Vector3[count];
            var normals = new Vector3[count];
            var binormals = new Vector3[count];
            var arcLength = new float[count];

            for (var i = 0; i < count; i++)
            {
                Vector3 tan;
                if (i == 0)
                    tan = (points[1] - points[0]).normalized;
                else if (i == count - 1)
                    tan = (points[i] - points[i - 1]).normalized;
                else
                    tan = ((points[i] - points[i - 1]).normalized + (points[i + 1] - points[i]).normalized).normalized;

                if (tan.sqrMagnitude < 1e-6f)
                    tan = i > 0 ? tangents[i - 1] : Vector3.forward;
                tangents[i] = tan;

                if (i == 0)
                {
                    var refVec = Mathf.Abs(Vector3.Dot(tan, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                    normals[0] = Vector3.Cross(refVec, tan).normalized;
                    binormals[0] = Vector3.Cross(tan, normals[0]).normalized;
                    arcLength[0] = 0f;
                }
                else
                {
                    arcLength[i] = arcLength[i - 1] + Vector3.Distance(points[i - 1], points[i]);
                    var rot = Quaternion.FromToRotation(tangents[i - 1], tan);
                    var n = (rot * normals[i - 1]);
                    n = (n - tan * Vector3.Dot(n, tan)).normalized;
                    if (n.sqrMagnitude < 1e-6f)
                        n = normals[i - 1];
                    normals[i] = n;
                    binormals[i] = Vector3.Cross(tan, n).normalized;
                }
            }

            for (var i = 0; i < count - 1; i++)
            {
                var p0 = points[i];
                var p1 = points[i + 1];
                var u0 = arcLength[i];
                var u1 = arcLength[i + 1];

                for (var s = 0; s < radialSegments; s++)
                {
                    var a0 = s / (float)radialSegments * Mathf.PI * 2f;
                    var a1 = (s + 1) / (float)radialSegments * Mathf.PI * 2f;
                    var ca0 = Mathf.Cos(a0);
                    var sa0 = Mathf.Sin(a0);
                    var ca1 = Mathf.Cos(a1);
                    var sa1 = Mathf.Sin(a1);

                    var r00 = normals[i] * ca0 + binormals[i] * sa0;
                    var r01 = normals[i] * ca1 + binormals[i] * sa1;
                    var r10 = normals[i + 1] * ca0 + binormals[i + 1] * sa0;
                    var r11 = normals[i + 1] * ca1 + binormals[i + 1] * sa1;

                    var v0 = p0 + r00 * radius;
                    var v1 = p1 + r10 * radius;
                    var v2 = p1 + r11 * radius;
                    var v3 = p0 + r01 * radius;
                    var nm = (r00 + r01 + r10 + r11).normalized;
                    var vCoord0 = s / (float)radialSegments;
                    var vCoord1 = (s + 1) / (float)radialSegments;

                    AddQuad(submesh, v0, v1, v2, v3, nm,
                        new Vector2(u0, vCoord0), new Vector2(u1, vCoord0),
                        new Vector2(u1, vCoord1), new Vector2(u0, vCoord1), vertexColor);
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            if (m_Vertices.Count > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.SetUVs(0, m_Uvs);
            mesh.SetColors(m_Colors);
            mesh.subMeshCount = m_Submeshes.Length;
            for (var i = 0; i < m_Submeshes.Length; i++)
                mesh.SetTriangles(m_Submeshes[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Vector2 ProjectToSquare(Vector2 unitDir, float halfSize)
        {
            var maxAbs = Mathf.Max(Mathf.Abs(unitDir.x), Mathf.Abs(unitDir.y));
            return maxAbs > 1e-5f ? unitDir * (halfSize / maxAbs) : Vector2.zero;
        }
    }

    /// <summary>
    /// Creates a reusable sculpted aerodynamic cooling fan rotor mesh centered on local origin,
    /// spinning around its local +Z axis.
    /// </summary>
    public static Mesh BuildFanRotorMesh(int bladeCount, float radius, float hubRadius, float thickness)
    {
        var builder = new MeshBuilder(1);

        // Brushed center motor hub facing +Z.
        builder.AddCylinder(0, new Vector3(0f, 0f, -thickness * 0.45f), Vector3.forward,
            hubRadius, thickness * 0.9f, 16, false, true);
        // Subtle hub front rim bevel ring.
        builder.AddCylinder(0, new Vector3(0f, 0f, thickness * 0.45f), Vector3.forward,
            hubRadius * 0.72f, thickness * 0.16f, 16, false, true);

        const int radialSteps = 4;
        var span = radius - hubRadius * 0.92f;
        var bladeHalfThick = thickness * 0.08f;

        for (var b = 0; b < bladeCount; b++)
        {
            var baseAngle = b / (float)bladeCount * Mathf.PI * 2f;

            for (var step = 0; step < radialSteps; step++)
            {
                var t0 = step / (float)radialSteps;
                var t1 = (step + 1) / (float)radialSteps;

                SampleBlade(baseAngle, hubRadius, span, thickness, t0, out var l0, out var tr0, out var n0);
                SampleBlade(baseAngle, hubRadius, span, thickness, t1, out var l1, out var tr1, out var n1);
                var faceN = (n0 + n1).normalized;
                var off = faceN * bladeHalfThick;

                // Front aerodynamic face (+Z side) and back face (-Z side).
                builder.AddQuad(0, l0 + off, l1 + off, tr1 + off, tr0 + off, faceN,
                    new Vector2(t0, 0f), new Vector2(t1, 0f), new Vector2(t1, 1f), new Vector2(t0, 1f),
                    new Color32(255, 255, 255, 255));
                builder.AddQuad(0, tr0 - off, tr1 - off, l1 - off, l0 - off, -faceN,
                    new Vector2(t0, 1f), new Vector2(t1, 1f), new Vector2(t1, 0f), new Vector2(t0, 0f),
                    new Color32(255, 255, 255, 255));

                // Leading and trailing edges so blades have real metallic depth from side angles.
                var leadDir = (l0 - tr0).normalized;
                builder.AddQuad(0, l0 - off, l1 - off, l1 + off, l0 + off, leadDir,
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up, new Color32(255, 255, 255, 255));
                builder.AddQuad(0, tr0 + off, tr1 + off, tr1 - off, tr0 - off, -leadDir,
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up, new Color32(255, 255, 255, 255));

                if (step == radialSteps - 1)
                {
                    var tipDir = (l1 + tr1).normalized;
                    builder.AddQuad(0, l1 - off, tr1 - off, tr1 + off, l1 + off, tipDir,
                        Vector2.zero, Vector2.right, Vector2.one, Vector2.up, new Color32(255, 255, 255, 255));
                }
            }
        }

        return builder.ToMesh($"Hardware Fan Rotor ({bladeCount} Blades)");
    }

    static void SampleBlade(float baseAngle, float hubRadius, float span, float thickness, float t,
        out Vector3 leading, out Vector3 trailing, out Vector3 faceNormal)
    {
        var r = hubRadius * 0.92f + span * t;
        // Swept curve typical of high-static-pressure GPU / radiator fans.
        var sweep = baseAngle + 0.42f * t * t;
        var radial = new Vector3(Mathf.Cos(sweep), Mathf.Sin(sweep), 0f);
        var tangent = new Vector3(-Mathf.Sin(sweep), Mathf.Cos(sweep), 0f);
        var chord = (0.28f + 0.34f * Mathf.Sin(t * Mathf.PI * 0.85f)) * (hubRadius + span) * 0.56f;
        var pitch = Mathf.Lerp(0.56f, 0.34f, t); // Steep near hub, flatter near tip.
        var halfChord = tangent * (Mathf.Cos(pitch) * chord * 0.5f) +
            Vector3.forward * (Mathf.Sin(pitch) * Mathf.Min(chord * 0.42f, thickness * 0.44f));

        var center = radial * r;
        leading = center + halfChord;
        trailing = center - halfChord;
        faceNormal = (Vector3.forward * Mathf.Cos(pitch) - tangent * Mathf.Sin(pitch)).normalized;
    }

    /// <summary>
    /// Converts sharp 90-degree motherboard conduit waypoints into smoothly filleted rigid bends.
    /// </summary>
    public static List<Vector3> BuildFilletedPath(Vector3[] waypoints, float bendRadius = 0.28f, int bendSegments = 5)
    {
        var result = new List<Vector3>(waypoints.Length * (bendSegments + 1));
        if (waypoints == null || waypoints.Length < 2)
            return result;

        result.Add(waypoints[0]);
        for (var i = 1; i < waypoints.Length - 1; i++)
        {
            var prev = waypoints[i - 1];
            var curr = waypoints[i];
            var next = waypoints[i + 1];
            var inVec = prev - curr;
            var outVec = next - curr;
            var inLen = inVec.magnitude;
            var outLen = outVec.magnitude;
            if (inLen < 1e-4f || outLen < 1e-4f)
                continue;

            var r = Mathf.Min(bendRadius, inLen * 0.42f, outLen * 0.42f);
            var pStart = curr + inVec.normalized * r;
            var pEnd = curr + outVec.normalized * r;

            for (var s = 0; s <= bendSegments; s++)
            {
                var t = s / (float)bendSegments;
                var inv = 1f - t;
                // Quadratic Bezier corner fillet gives clean, kinks-free rigid coolant tubing bends.
                result.Add(inv * inv * pStart + 2f * inv * t * curr + t * t * pEnd);
            }
        }
        result.Add(waypoints[waypoints.Length - 1]);
        return result;
    }

    /// <summary>
    /// Builds a realistic drooping U-shaped bundled patch cable between two server rack ports.
    /// </summary>
    public static List<Vector3> BuildCatenaryPath(Vector3 start, Vector3 end,
        float sag, Vector3 wallInward, float bulge, int segments = 12)
    {
        var result = new List<Vector3>(segments + 1);
        for (var i = 0; i <= segments; i++)
        {
            var t = i / (float)segments;
            var p = Vector3.Lerp(start, end, t);
            var arch = Mathf.Sin(t * Mathf.PI);
            p += Vector3.down * (sag * arch) + wallInward * (bulge * arch);
            result.Add(p);
        }
        return result;
    }

    /// <summary>
    /// Builds a smooth cubic Bezier curve for braided AIO liquid-cooler tubes and stealth PC power looms.
    /// </summary>
    public static List<Vector3> BuildBezierPath(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, int segments = 16)
    {
        var result = new List<Vector3>(segments + 1);
        for (var i = 0; i <= segments; i++)
        {
            var t = i / (float)segments;
            var u = 1f - t;
            var p = u * u * u * p0
                + 3f * u * u * t * p1
                + 3f * u * t * t * p2
                + t * t * t * p3;
            result.Add(p);
        }
        return result;
    }

    /// <summary>
    /// Procedural deep matte-black ATX motherboard PCB texture with micro fiberglass weave,
    /// etched charcoal circuit bus tracks, solder vias, and SMD resistor banks (Photo 1 style).
    /// </summary>
    public static Texture2D CreatePcbTexture(int size = 512)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Hardware Motherboard PCB",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            anisoLevel = 4
        };

        var pixels = new Color32[size * size];
        var baseDark = new Color(0.014f, 0.015f, 0.018f, 1f);
        var weaveLight = new Color(0.022f, 0.024f, 0.028f, 1f);
        var traceTone = new Color(0.046f, 0.050f, 0.058f, 1f);
        var padMetal = new Color(0.145f, 0.155f, 0.172f, 1f);
        var smdBody = new Color(0.008f, 0.009f, 0.011f, 1f);

        // Base matte obsidian fiberglass weave.
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var weave = ((x >> 2) + (y >> 2)) & 1;
                var micro = ((x & 3) == 0 || (y & 3) == 0) ? 0.85f : 1f;
                var c = Color.Lerp(baseDark, weaveLight, weave * 0.45f) * micro;
                pixels[y * size + x] = c;
            }
        }

        // Parallel horizontal & vertical etched motherboard bus traces with 45-degree jogs.
        var rng = new System.Random(4207);
        for (var bus = 0; bus < 24; bus++)
        {
            var horizontal = (bus & 1) == 0;
            var laneCount = 3 + rng.Next(4);
            var startPos = rng.Next(size);
            var jogAt = rng.Next(size / 4, size * 3 / 4);
            var jogDelta = rng.Next(2) == 0 ? 18 : -18;
            for (var lane = 0; lane < laneCount; lane++)
            {
                var offset = lane * 5;
                for (var step = 0; step < size; step++)
                {
                    var cross = startPos + offset + (step > jogAt ? jogDelta : 0);
                    if (step >= jogAt - 18 && step <= jogAt)
                        cross = startPos + offset + Mathf.RoundToInt(jogDelta * ((step - (jogAt - 18)) / 18f));

                    var px = horizontal ? step : ((cross % size + size) % size);
                    var py = horizontal ? ((cross % size + size) % size) : step;
                    pixels[py * size + px] = traceTone;
                    var nextIdx = ((py + 1) % size) * size + px;
                    pixels[nextIdx] = Color.Lerp(pixels[nextIdx], traceTone, 0.55f);
                }
            }
        }

        // Dense micro-SMD component grids & shiny solder via pads.
        for (var i = 0; i < 180; i++)
        {
            var cx = rng.Next(8, size - 8);
            var cy = rng.Next(8, size - 8);
            var w = rng.Next(2) == 0 ? 6 : 3;
            var h = w == 6 ? 3 : 6;
            for (var dy = -1; dy <= h; dy++)
            {
                for (var dx = -1; dx <= w; dx++)
                {
                    var px = (cx + dx + size) % size;
                    var py = (cy + dy + size) % size;
                    var isPad = dx == -1 || dx == w || dy == -1 || dy == h;
                    pixels[py * size + px] = isPad ? padMetal : smdBody;
                }
            }
        }

        // Circular solder vias.
        for (var i = 0; i < 220; i++)
        {
            var vx = rng.Next(4, size - 4);
            var vy = rng.Next(4, size - 4);
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var d2 = dx * dx + dy * dy;
                    if (d2 <= 4)
                        pixels[(vy + dy) * size + (vx + dx)] = d2 <= 1 ? smdBody : padMetal;
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(true, false);
        return tex;
    }

    /// <summary>
    /// Procedural dark brushed anodized aluminum texture for chassis columns and server rack frames.
    /// </summary>
    public static Texture2D CreateBrushedMetalTexture(int size = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Hardware Brushed Metal",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        var pixels = new Color32[size * size];
        var rng = new System.Random(1337);
        for (var y = 0; y < size; y++)
        {
            var rowStreak = 0.88f + (float)rng.NextDouble() * 0.24f;
            var seam = (y % 64 == 0) ? 0.55f : 1f;
            for (var x = 0; x < size; x++)
            {
                var grain = rowStreak * (0.94f + (float)rng.NextDouble() * 0.12f) * seam;
                var v = Mathf.Clamp01(0.76f * grain);
                pixels[y * size + x] = new Color(v * 0.96f, v * 0.98f, v, 1f);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(true, false);
        return tex;
    }

    /// <summary>
    /// Procedural 4-channel RGBA CPU circuit die map driving DesktopAI/HardwareCpuCore:
    /// R = crisp 45-degree radiating bus traces, G = normalized radial propagation distance,
    /// B = central processor core & ALU/cache blocks, A = soft optical halo around traces.
    /// </summary>
    public static Texture2D CreateCpuCircuitTexture(int size = 512)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = "Hardware CPU Circuit Map",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            anisoLevel = 4
        };

        var trace = new float[size * size];
        var coreAlu = new float[size * size];
        var distMap = new float[size * size];

        var half = size * 0.5f;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = (x - half) / half;
                var dy = (y - half) / half;
                distMap[y * size + x] = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
            }
        }

        void DrawSegment(float x0, float y0, float x1, float y1, float halfWidth)
        {
            var px0 = x0 * size;
            var py0 = y0 * size;
            var px1 = x1 * size;
            var py1 = y1 * size;
            var minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(px0, px1) - halfWidth - 2));
            var maxX = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(px0, px1) + halfWidth + 2));
            var minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(py0, py1) - halfWidth - 2));
            var maxY = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(py0, py1) + halfWidth + 2));
            var vx = px1 - px0;
            var vy = py1 - py0;
            var len2 = Mathf.Max(1e-4f, vx * vx + vy * vy);

            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var t = Mathf.Clamp01(((x - px0) * vx + (y - py0) * vy) / len2);
                    var cx = px0 + vx * t;
                    var cy = py0 + vy * t;
                    var d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    var alpha = Mathf.Clamp01(1f - (d - halfWidth) / 1.4f);
                    var idx = y * size + x;
                    if (alpha > trace[idx])
                        trace[idx] = alpha;
                }
            }
        }

        void DrawRect(float[] buffer, float xMin, float yMin, float xMax, float yMax, float val)
        {
            var ix0 = Mathf.Clamp(Mathf.RoundToInt(xMin * size), 0, size - 1);
            var ix1 = Mathf.Clamp(Mathf.RoundToInt(xMax * size), 0, size - 1);
            var iy0 = Mathf.Clamp(Mathf.RoundToInt(yMin * size), 0, size - 1);
            var iy1 = Mathf.Clamp(Mathf.RoundToInt(yMax * size), 0, size - 1);
            for (var y = iy0; y <= iy1; y++)
                for (var x = ix0; x <= ix1; x++)
                    buffer[y * size + x] = Mathf.Max(buffer[y * size + x], val);
        }

        void DrawSymPolyline(Vector2[] pts, float halfWidth)
        {
            // Mirror across all 4 quadrants AND 90-degree rotation for crisp symmetrical CPU routing.
            for (var qx = -1; qx <= 1; qx += 2)
            for (var qy = -1; qy <= 1; qy += 2)
            for (var swap = 0; swap < 2; swap++)
            {
                for (var i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i];
                    var b = pts[i + 1];
                    var ax = swap == 0 ? a.x * qx : a.y * qx;
                    var ay = swap == 0 ? a.y * qy : a.x * qy;
                    var bx = swap == 0 ? b.x * qx : b.y * qx;
                    var by = swap == 0 ? b.y * qy : b.x * qy;
                    DrawSegment(0.5f + ax, 0.5f + ay, 0.5f + bx, 0.5f + by, halfWidth);
                }
            }
        }

        // Symmetrical 45-degree radiating CPU bus pathways (Photo 1 inspired circuit web).
        DrawSymPolyline(new[] { new Vector2(0.02f, 0.08f), new Vector2(0.02f, 0.24f), new Vector2(0.07f, 0.29f), new Vector2(0.07f, 0.45f) }, 2.1f);
        DrawSymPolyline(new[] { new Vector2(0.05f, 0.08f), new Vector2(0.05f, 0.19f), new Vector2(0.15f, 0.29f), new Vector2(0.15f, 0.45f) }, 1.9f);
        DrawSymPolyline(new[] { new Vector2(0.08f, 0.08f), new Vector2(0.14f, 0.14f), new Vector2(0.24f, 0.24f), new Vector2(0.24f, 0.45f) }, 1.8f);
        DrawSymPolyline(new[] { new Vector2(0.08f, 0.05f), new Vector2(0.18f, 0.05f), new Vector2(0.32f, 0.19f), new Vector2(0.32f, 0.45f) }, 1.7f);
        DrawSymPolyline(new[] { new Vector2(0.08f, 0.02f), new Vector2(0.26f, 0.02f), new Vector2(0.39f, 0.15f), new Vector2(0.39f, 0.38f), new Vector2(0.45f, 0.44f) }, 1.5f);
        // Secondary fine branching interconnects.
        DrawSymPolyline(new[] { new Vector2(0.15f, 0.29f), new Vector2(0.20f, 0.34f), new Vector2(0.20f, 0.45f) }, 1.2f);
        DrawSymPolyline(new[] { new Vector2(0.24f, 0.24f), new Vector2(0.36f, 0.24f), new Vector2(0.45f, 0.33f) }, 1.2f);
        DrawSymPolyline(new[] { new Vector2(0.12f, 0.12f), new Vector2(0.12f, 0.20f), new Vector2(0.04f, 0.28f), new Vector2(0.04f, 0.45f) }, 1.1f);

        // Central quantum-processor core die emblem (layered geometric chip square + micro-core grid).
        DrawRect(coreAlu, 0.43f, 0.43f, 0.57f, 0.57f, 0.42f);
        DrawRect(coreAlu, 0.455f, 0.455f, 0.545f, 0.545f, 0.95f);
        // Carve crisp dark channel inside the central core so it looks like a real multi-core AI processor.
        for (var y = Mathf.RoundToInt(0.472f * size); y <= Mathf.RoundToInt(0.528f * size); y++)
            for (var x = Mathf.RoundToInt(0.472f * size); x <= Mathf.RoundToInt(0.528f * size); x++)
            {
                var cx = Mathf.Abs(x - half) / size;
                var cy = Mathf.Abs(y - half) / size;
                if ((cx < 0.005f || cy < 0.005f) || (cx > 0.019f && cy > 0.019f))
                    coreAlu[y * size + x] = 0.12f;
            }
        // Central core frame border.
        DrawSegment(0.42f, 0.42f, 0.58f, 0.42f, 2.2f);
        DrawSegment(0.58f, 0.42f, 0.58f, 0.58f, 2.2f);
        DrawSegment(0.58f, 0.58f, 0.42f, 0.58f, 2.2f);
        DrawSegment(0.42f, 0.58f, 0.42f, 0.42f, 2.2f);

        // Outer ALU / L2 cache register blocks in the 4 corners that flicker independently in the shader.
        var aluCoords = new[]
        {
            new Vector2(0.28f, 0.35f), new Vector2(0.35f, 0.28f),
            new Vector2(0.11f, 0.37f), new Vector2(0.37f, 0.11f),
            new Vector2(0.20f, 0.16f), new Vector2(0.16f, 0.20f)
        };
        foreach (var p in aluCoords)
        {
            for (var qx = -1; qx <= 1; qx += 2)
            for (var qy = -1; qy <= 1; qy += 2)
            {
                var cx = 0.5f + p.x * qx;
                var cy = 0.5f + p.y * qy;
                DrawRect(coreAlu, cx - 0.014f, cy - 0.014f, cx + 0.014f, cy + 0.014f, 0.88f);
            }
        }

        // Fast separable box-blur halo channel (A) around traces and ALU pads for bloom-free glow.
        var haloTemp = new float[size * size];
        var halo = new float[size * size];
        const int blurRadius = 6;
        for (var y = 0; y < size; y++)
        {
            var row = y * size;
            for (var x = 0; x < size; x++)
            {
                var sum = 0f;
                for (var k = -blurRadius; k <= blurRadius; k++)
                {
                    var sx = Mathf.Clamp(x + k, 0, size - 1);
                    sum += Mathf.Max(trace[row + sx], coreAlu[row + sx] * 0.8f);
                }
                haloTemp[row + x] = sum / (blurRadius * 2 + 1);
            }
        }
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var sum = 0f;
                for (var k = -blurRadius; k <= blurRadius; k++)
                {
                    var sy = Mathf.Clamp(y + k, 0, size - 1);
                    sum += haloTemp[sy * size + x];
                }
                halo[y * size + x] = Mathf.Clamp01(sum / (blurRadius * 2 + 1) * 1.45f);
            }
        }

        var pixels = new Color32[size * size];
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = new Color(trace[i], distMap[i], coreAlu[i], halo[i]);

        tex.SetPixels32(pixels);
        tex.Apply(true, false);
        return tex;
    }
}
