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
        readonly List<Vector3> m_Uvs = new(4096);
        readonly List<Color32> m_Colors = new(4096);
        readonly List<int>[] m_Submeshes;

        public MeshBuilder(int submeshCount)
        {
            m_Submeshes = new List<int>[submeshCount];
            for (var i = 0; i < submeshCount; i++)
                m_Submeshes[i] = new List<int>(512);
        }

        public void AddQuad(int submesh, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 outwardNormal, Vector3 uvA, Vector3 uvB, Vector3 uvC, Vector3 uvD,
            Color32 color, Color32? endColor = null)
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
            m_Colors.Add(endColor ?? color);
            m_Colors.Add(endColor ?? color);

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

        public void AddLightStrip(int submesh, Vector3 start, Vector3 end, Vector3 normal, float width,
            Color32 startColor, Color32 endColor)
        {
            // Leave room on each side of the emitter for the optical falloff.
            var across = Vector3.Cross(normal, end - start).normalized * (width * 3f);
            AddQuad(submesh, start - across, start + across, end + across, end - across, normal,
                Vector2.zero, Vector2.up, Vector2.one, Vector2.right, startColor, endColor);
        }

        public void AddRogInlay(int submesh, Vector3 center, Vector3 right, Vector3 up, Vector3 normal,
            float width, Color32 from, Color32 to)
        {
            // The same wing and eye facets fit the hub caps and the larger I/O shields.
            Vector3 Point((float x, float y) p) => center + (right * (p.x - 15f) + up * (11f - p.y)) * (width / 30f);
            void Facet((float x, float y) a, (float x, float y) b, (float x, float y) c, (float x, float y) d)
            {
                var core = Vector2.one * 0.5f;
                AddQuad(submesh, Point(a), Point(b), Point(c), Point(d), normal, core, core, core, core,
                    Color32.Lerp(from, to, (a.x + b.x) / 60f), Color32.Lerp(from, to, (c.x + d.x) / 60f));
            }

            var softLeft = from;
            var softRight = to;
            softLeft.a /= 10;
            softRight.a /= 10;
            AddLightStrip(submesh, Point((6, 15)), Point((26, 4)), normal, width * 0.15f, softLeft, softRight);
            Facet((0, 11), (3, 15), (6.3f, 16.4f), (6, 14));
            Facet((4, 11), (6, 14), (8, 13), (7, 12));
            Facet((6, 14), (7, 22), (9, 15), (8, 13));
            Facet((8, 13), (9, 15), (17, 7), (15, 5));
            Facet((15, 5), (17, 7), (30, 0), (22, 1));
            Facet((10, 17), (13, 17), (20, 11), (18, 10));
            Facet((18, 10), (20, 11), (28, 6), (30, 3));
            Facet((10, 17), (15, 20), (22, 20), (21, 17));
            Facet((21, 17), (22, 20), (27, 9), (23, 14));
            Facet((19, 13), (23, 14), (27, 9), (27, 9));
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

        public void AddSocketRim(int metal, int lip, Vector3 center, Vector3 right, Vector3 up,
            Vector3 forward, Vector2[] profile, float scale)
        {
            // Clockwise profiles preserve the keyed corners of each connector, including the inside of the shell.
            var front = forward * 0.10f;
            Vector3 Outer(Vector2 p) => center + (right * p.x + up * p.y) * scale;
            Vector3 Inner(Vector2 p) => center + (right * (p.x * 0.91f) + up * (p.y * 0.80f)) * scale;
            for (var i = 0; i < profile.Length; i++)
            {
                var a = profile[i];
                var b = profile[(i + 1) % profile.Length];
                var oa = Outer(a);
                var ob = Outer(b);
                var ia = Inner(a);
                var ib = Inner(b);
                var side = Vector3.Cross(ob - oa, forward).normalized;
                AddQuad(metal, oa, ob, ob + front, oa + front, side,
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Color.white);
                AddQuad(metal, ia, ib, ib + front, ia + front, -side,
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Color.white);
                AddQuad(lip, oa + front, ob + front, ib + front, ia + front, forward,
                    Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Color.white);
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
        /// frames. UV.x measures metres for the braid; UV.z runs once from 0 to 1 along the whole tube.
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

            var length = arcLength[count - 1];
            if (length <= 0f)
                throw new System.ArgumentException("A cable path must have nonzero length.", nameof(points));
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
                        new Vector3(u0, vCoord0, u0 / length), new Vector3(u1, vCoord0, u1 / length),
                        new Vector3(u1, vCoord1, u1 / length), new Vector3(u0, vCoord1, u0 / length), vertexColor);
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

        const int radialSteps = 7;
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
                var off0 = n0 * bladeHalfThick;
                var off1 = n1 * bladeHalfThick;

                // Front aerodynamic face (+Z side) and back face (-Z side).
                builder.AddQuad(0, l0 + off0, l1 + off1, tr1 + off1, tr0 + off0, faceN,
                    new Vector2(t0, 0f), new Vector2(t1, 0f), new Vector2(t1, 1f), new Vector2(t0, 1f),
                    new Color32(255, 255, 255, 255));
                builder.AddQuad(0, tr0 - off0, tr1 - off1, l1 - off1, l0 - off0, -faceN,
                    new Vector2(t0, 1f), new Vector2(t1, 1f), new Vector2(t1, 0f), new Vector2(t0, 0f),
                    new Color32(255, 255, 255, 255));

                // Leading and trailing edges so blades have real metallic depth from side angles.
                var leadDir = (l0 - tr0).normalized;
                builder.AddQuad(0, l0 - off0, l1 - off1, l1 + off1, l0 + off0, leadDir,
                    Vector2.zero, Vector2.right, Vector2.right, Vector2.zero, new Color32(255, 255, 255, 255));
                builder.AddQuad(0, tr0 + off0, tr1 + off1, tr1 - off1, tr0 - off0, -leadDir,
                    Vector2.up, Vector2.one, Vector2.one, Vector2.up, new Color32(255, 255, 255, 255));

                if (step == radialSteps - 1)
                {
                    var tipDir = (l1 + tr1).normalized;
                    builder.AddQuad(0, l1 - off1, tr1 - off1, tr1 + off1, l1 + off1, tipDir,
                        Vector2.right, Vector2.one, Vector2.one, Vector2.right, new Color32(255, 255, 255, 255));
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
        var sweep = baseAngle + 0.64f * t * t;
        var radial = new Vector3(Mathf.Cos(sweep), Mathf.Sin(sweep), 0f);
        var tangent = new Vector3(-Mathf.Sin(sweep), Mathf.Cos(sweep), 0f);
        var chord = r * (0.51f + 0.19f * Mathf.Sin(t * Mathf.PI));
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
        var baseDark = new Color(0.108f, 0.13f, 0.155f);
        var weaveLight = new Color(0.15f, 0.17f, 0.20f);
        var traceTone = new Color(0.21f, 0.255f, 0.29f);
        var padMetal = new Color(0.42f, 0.48f, 0.54f);
        var smdBody = new Color(0.036f, 0.042f, 0.054f);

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

    public static Texture2D CreateBladeLightTexture()
    {
        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
        {
            name = "Fan Blade Edge Light",
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };

        // Blade UVs run hub-to-tip and leading-to-trailing edge, so the light rotates with the vane.
        var pixels = new Color32[size * size];
        var edge = new Color(0.22f, 0.68f, 1f);
        for (var y = 0; y < size; y++)
        {
            var v = y / (size - 1f);
            for (var x = 0; x < size; x++)
            {
                var u = x / (size - 1f);
                var distance = Mathf.Min(Mathf.Min(v, 1f - v), (1f - u) * 2f);
                var face = Color.Lerp(new Color(0.009f, 0.018f, 0.06f), new Color(0.018f, 0.095f, 0.18f),
                    u * (1f - 0.5f * v));
                pixels[y * size + x] = Color.Lerp(face, edge, Mathf.Exp(-distance * 30f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(true, true);
        return tex;
    }
}
