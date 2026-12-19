using System;
using System.Collections.Generic;
using UnityEngine;

public static class DesktopFileLayout
{
    public const float FolderClearance = 3f;
    public const float FileClearance = 1.3f;

    // FNV-1a over the logical address, independent of the process and runtime-created scene names.
    static uint LayoutSeed(string scene, string path)
    {
        var seed = 2166136261u;
        foreach (var character in scene + "\0" + path)
            seed = unchecked((seed ^ character) * 16777619u);
        return seed;
    }

    static float Sample(ref uint seed)
    {
        seed = unchecked(seed * 1664525u + 1013904223u);
        return (seed >> 8) / 16777216f;
    }

    internal static Vector3 DesktopFolderPosition(string scene, string path, Bounds floor,
        Vector3 authored, IReadOnlyList<Vector3> obstacles)
    {
        var seed = LayoutSeed(scene, path);
        for (var i = 0; i < 24; i++)
        {
            var point = new Vector3(floor.center.x + (Sample(ref seed) - 0.5f) * floor.size.x * 0.28f,
                authored.y, floor.max.z - 1.5f - Sample(ref seed) * floor.size.z * 0.2f);
            var clear = true;
            foreach (var obstacle in obstacles)
                if (HorizontalDistance(point, obstacle) < FolderClearance) { clear = false; break; }
            if (clear) return point;
        }
        Debug.LogWarning($"No clear desktop slot for {path} in {scene}. Keeping the authored position.");
        return authored;
    }

    internal static Vector3[] FolderPositions(string scene, string path, Bounds floor, Vector3 spawn,
        Vector3 exit, int count)
    {
        const float margin = 1.5f;
        const float step = 0.4f;
        var seed = LayoutSeed(scene, path);
        var side = Sample(ref seed) < 0.5f ? -1f : 1f;
        var startX = floor.min.x + margin + Sample(ref seed) * step;
        var startZ = spawn.z + 3f + Sample(ref seed) * step;
        var positions = new Vector3[count];
        for (var slot = 0; slot < count; slot++)
        {
            var bestScore = float.NegativeInfinity;
            for (var x = startX; x <= floor.max.x - margin; x += step)
            for (var z = startZ; z <= floor.max.z - margin; z += step)
            {
                // The player enters facing +Z; leave the leftmost sightline for the exit sign.
                var slope = (x - spawn.x) / (z - spawn.z);
                if (slope < -0.55f || slope > 0.75f) continue;
                var point = new Vector3(x, floor.max.y + 0.45f, z);
                if (HorizontalDistance(point, exit) < 2.25f) continue;

                // Start opposite sides at different depths, then fill the widest visible gaps.
                var score = 4.25f;
                if (count > 1 && slot < 2)
                {
                    score = Mathf.Min(2.75f, side * (x - spawn.x));
                    if (slot == 1) score += Mathf.Min(2.25f, Mathf.Abs(z - positions[0].z));
                }
                else
                {
                    for (var i = 0; i < slot; i++)
                    {
                        var other = positions[i];
                        var otherSlope = (other.x - spawn.x) / (other.z - spawn.z);
                        score = Mathf.Min(score, HorizontalDistance(point, other));
                        score = Mathf.Min(score, Mathf.Abs(slope - otherSlope) * Mathf.Max(16f, count * 4f));
                    }
                }
                score += Sample(ref seed) * 0.25f;
                if (score <= bestScore) continue;
                bestScore = score;
                positions[slot] = point;
            }
            if (float.IsNegativeInfinity(bestScore))
                throw new InvalidOperationException($"Not enough visible floor space for folders in {path} ({scene}).");
            side = -side;
        }
        return positions;
    }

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
