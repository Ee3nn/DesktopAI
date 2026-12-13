using System;
using System.Collections.Generic;
using UnityEngine;

public static class DesktopFileLayout
{
    public const float FolderClearance = 3f;
    public const float FileClearance = 1.3f;

    public static Vector3 Position(Bounds floor, int index, IReadOnlyList<Vector3> folders,
        IReadOnlyList<Vector3> files, Vector3 spawn)
    {
        var bestScore = float.NegativeInfinity;
        var best = Vector3.zero;
        for (var x = floor.min.x + 1f; x <= floor.max.x - 1f; x += 1.65f)
            for (var z = floor.min.z + 1f; z <= floor.max.z - 1f; z += 1.65f)
            {
                var point = new Vector3(x, floor.max.y + 0.8f, z);
                if (HorizontalDistance(point, spawn) < 1.5f) continue;
                var clear = true;
                foreach (var folder in folders)
                    if (HorizontalDistance(point, folder) < FolderClearance) { clear = false; break; }
                if (!clear) continue;
                foreach (var file in files)
                    if (HorizontalDistance(point, file) < FileClearance) { clear = false; break; }
                if (!clear) continue;
                var score = Mathf.Repeat(Mathf.Sin(x * 12.9898f + z * 78.233f + (index + 1) * 37.719f) * 43758.5453f, 1f);
                if (score <= bestScore) continue;
                bestScore = score;
                best = point;
            }
        if (float.IsNegativeInfinity(bestScore))
            throw new InvalidOperationException("The desktop needs more floor space to scatter files with three meters of folder clearance.");
        return best;
    }

    static float HorizontalDistance(Vector3 a, Vector3 b) =>
        new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
