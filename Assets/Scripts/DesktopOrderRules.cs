using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum DesktopOrderDestinationKind
{
    Desktop = 0,
    TrashBin = 1,
    Folder = 2
}

public static class DesktopOrderRules
{
    public static bool IsSatisfied(DesktopFileItem file, DesktopOrderDestinationKind kind,
        FolderDropTarget destination, FolderSceneNavigator navigator)
    {
        if (file == null)
            return false;
        switch (kind)
        {
            case DesktopOrderDestinationKind.TrashBin:
                return file.isRecycled;
            case DesktopOrderDestinationKind.Desktop:
                return IsLooseOnDesktop(file, navigator);
            case DesktopOrderDestinationKind.Folder:
                return IsInFolder(file, destination, navigator, false);
            default:
                return false;
        }
    }

    public static bool IsSatisfiedOrStarting(DesktopFileItem file, DesktopOrderDestinationKind kind,
        FolderDropTarget destination, FolderSceneNavigator navigator)
    {
        if (file == null)
            return false;
        switch (kind)
        {
            case DesktopOrderDestinationKind.TrashBin:
                return file.isRecycled;
            case DesktopOrderDestinationKind.Desktop:
                return IsLooseOnDesktop(file, navigator);
            case DesktopOrderDestinationKind.Folder:
                return IsInFolder(file, destination, navigator, true);
            default:
                return false;
        }
    }

    public static bool IsLooseOnDesktop(DesktopFileItem file, FolderSceneNavigator navigator)
    {
        if (file == null || file.isGrabbed || file.isRecycled || file.isStored || file.isBeingStored)
            return false;
        if (!file.gameObject.activeInHierarchy)
            return false;
        var room = navigator != null
            ? navigator.ContainingRoom(file.transform)
            : FolderDropTarget.FindContainingFolder(file.transform);
        return room == null;
    }

    static bool IsInFolder(DesktopFileItem file, FolderDropTarget destination,
        FolderSceneNavigator navigator, bool allowStartingStorage)
    {
        if (file == null || destination == null || file.isRecycled)
            return false;
        if (file.isStored && file.storedFolder == destination)
            return true;
        if (allowStartingStorage && file.isBeingStored && file.storedFolder == destination)
            return true;
        if (file.isGrabbed || file.isBeingStored || file.isStored || !file.gameObject.activeInHierarchy)
            return false;
        var room = navigator != null
            ? navigator.ContainingRoom(file.transform)
            : FolderDropTarget.FindContainingFolder(file.transform);
        return room == destination;
    }

    public static string DestinationPath(DesktopOrderDestinationKind kind, FolderDropTarget destination,
        FolderSceneNavigator navigator)
    {
        switch (kind)
        {
            case DesktopOrderDestinationKind.Desktop:
                return "Desktop";
            case DesktopOrderDestinationKind.TrashBin:
                return "Desktop/Trash Bin";
            case DesktopOrderDestinationKind.Folder:
                return FolderSceneNavigator.FolderPath(destination, navigator);
            default:
                return "Desktop";
        }
    }

    public static string Directions(DesktopFileItem file, DesktopOrderDestinationKind kind,
        FolderDropTarget destination, FolderSceneNavigator navigator)
    {
        if (file == null)
            return string.Empty;
        var name = $"{file.fileName}.{file.fileType}";
        var targetPath = DestinationPath(kind, destination, navigator);
        if (kind == DesktopOrderDestinationKind.Folder && file.isBeingStored && file.storedFolder == destination)
            return $"Finishing: {name} -> {targetPath}";

        var currentRoom = navigator != null ? navigator.currentRoomPath : "Desktop";
        if (file.isGrabbed)
        {
            if (kind == DesktopOrderDestinationKind.Desktop)
            {
                return currentRoom == "Desktop"
                    ? $"Go to: Desktop\nDo: Release {name} on Desktop."
                    : $"Go to: Desktop\nDo: Step onto the Exit Pad, choose Desktop, and release {name} on Desktop.";
            }
            if (kind == DesktopOrderDestinationKind.TrashBin)
            {
                return currentRoom == "Desktop"
                    ? $"Go to: Desktop/Trash Bin\nDo: Drop {name} into Desktop/Trash Bin."
                    : $"Go to: Desktop/Trash Bin\nDo: Carry {name} to Desktop via the Exit Pad and drop it into Desktop/Trash Bin.";
            }
            return $"Go to: {targetPath}\nDo: Drop {name} into {targetPath}.";
        }

        var location = FolderSceneNavigator.FileLocation(file, navigator);
        if (file.isRecycled)
        {
            var action = kind == DesktopOrderDestinationKind.Desktop
                ? $"Open Trash Bin, drag {name} out, and drop it on Desktop."
                : $"Open Trash Bin, drag {name} out, and move it into {targetPath}.";
            return $"Go to: Desktop/Trash Bin\nDo: {action}";
        }

        if (file.isStored && file.storedFolder != null && !file.storedFolder.hasSubfolders)
        {
            var action = kind == DesktopOrderDestinationKind.Desktop
                ? $"Open {file.storedFolder.folderName}, drag {name} out, carry it to Desktop via the Exit Pad, and drop it on Desktop."
                : $"Open {file.storedFolder.folderName}, drag {name} out, and move it into {targetPath}.";
            return $"Go to: {location}\nDo: {action}";
        }

        if (kind == DesktopOrderDestinationKind.Desktop)
            return $"Go to: {location}\nDo: Grab {name}, carry it to Desktop via the Exit Pad, and drop it on Desktop.";

        return $"Go to: {location}\nDo: Move {name} into {targetPath}.";
    }

    // Multi-file orders can have several directions, interleaved with "Finishing:" updates.
    internal static IEnumerable<(string path, string action, int travelStart, int actionStart)> Steps(string directions)
    {
        const string travel = "Go to:";
        var lines = directions.Split('\n');
        var offset = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var start = offset;
            offset += lines[i].Length + 1;
            if (!lines[i].StartsWith(travel, StringComparison.OrdinalIgnoreCase))
                continue;
            var path = lines[i].Substring(travel.Length).Trim();
            if (path.Length == 0)
                continue;
            var action = i + 1 < lines.Length && lines[i + 1].StartsWith("Do:", StringComparison.OrdinalIgnoreCase)
                ? lines[i + 1] : null;
            yield return (path, action, start, offset);
        }
    }

    public static void StoreSilently(DesktopFileItem file, FolderDropTarget folder)
    {
        if (file == null || folder == null)
            return;
        if (file.isStored && file.storedFolder == folder)
            return;
        file.AssignStoredFolder(folder);
        file.transform.SetParent(folder.transform, true);
        file.gameObject.SetActive(false);
    }

    public static void PlaceLooseOnDesktop(DesktopFileItem file, RecycleBin bin, Scene desktopScene, Vector3 position)
    {
        if (file == null)
            return;
        if (file.isRecycled && bin != null)
            bin.ExtractRecycled(file, position);
        else if (file.isStored)
            file.RevealStoredFile(position);

        file.AssignStoredFolder(null);
        file.transform.SetParent(null, true);
        if (desktopScene.IsValid() && file.gameObject.scene != desktopScene)
            SceneManager.MoveGameObjectToScene(file.gameObject, desktopScene);
        file.transform.SetPositionAndRotation(position, Quaternion.identity);
        if (file.TryGetComponent<Rigidbody>(out var body))
        {
            body.position = position;
            body.rotation = Quaternion.identity;
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        file.gameObject.SetActive(true);
        if (file.TryGetComponent<BlockWorldLabel>(out var label))
            label.SetVisible(true);
        file.SuspendSuction();
    }
}

public sealed class DesktopTokenBudget
{
    const float MovementThreshold = 0.02f;
    readonly float m_TimeLimitSeconds;
    Vector3 m_InitialHeadPosition;
    bool m_HasInitialPosition;
    bool m_Started;
    bool m_PausedLastFrame;
    float m_ActiveElapsedSeconds;
    int m_ExtraTokensSpent;

    public bool hasStarted => m_Started;
    public float activeElapsedSeconds => m_ActiveElapsedSeconds;
    public int extraTokensSpent => m_ExtraTokensSpent;
    public int tokensRemaining => Mathf.CeilToInt(RawRemainingTokens());
    public float secondsRemaining => m_TimeLimitSeconds > 0f
        ? RawRemainingTokens() * (m_TimeLimitSeconds / DesktopGameHud.TokenCapacity)
        : 0f;
    public bool isDepleted => RawRemainingTokens() <= 0f;

    public DesktopTokenBudget(float timeLimitSeconds, Vector3 initialHeadPosition)
    {
        m_TimeLimitSeconds = Mathf.Max(1f, timeLimitSeconds);
        m_InitialHeadPosition = initialHeadPosition;
        m_HasInitialPosition = true;
    }

    internal bool TickLevel(Vector3 headPosition, DesktopGameHud hud, FolderSceneNavigator navigator)
    {
        var paused = hud.hasDialogue || LevelCompletionFlow.gameplayLocked ||
            (navigator != null && navigator.isTransitioning);
        // A caption or transition may have ended earlier in this frame, after the elapsed interval.
        var depleted = Tick(headPosition, Time.unscaledDeltaTime, paused || m_PausedLastFrame);
        m_PausedLastFrame = paused;
        hud.SetTokens(tokensRemaining);
        return depleted;
    }

    public bool Tick(Vector3 currentHeadPosition, float deltaTime, bool paused)
    {
        if (!m_HasInitialPosition)
        {
            m_InitialHeadPosition = currentHeadPosition;
            m_HasInitialPosition = true;
        }
        if (!m_Started)
        {
            var movement = currentHeadPosition - m_InitialHeadPosition;
            movement.y = 0f;
            if (movement.sqrMagnitude < MovementThreshold * MovementThreshold)
                return false;
            m_Started = true;
        }
        if (!paused && deltaTime > 0f)
            m_ActiveElapsedSeconds += deltaTime;
        return isDepleted;
    }

    public void SpendTokens(int amount)
    {
        if (amount <= 0)
            return;
        m_ExtraTokensSpent = Mathf.Min(DesktopGameHud.TokenCapacity, m_ExtraTokensSpent + amount);
    }

    public void AdvanceActiveSeconds(float seconds)
    {
        if (seconds <= 0f)
            return;
        m_Started = true;
        m_ActiveElapsedSeconds += seconds;
    }

    float RawRemainingTokens()
    {
        var timeSpent = m_ActiveElapsedSeconds * (DesktopGameHud.TokenCapacity / m_TimeLimitSeconds);
        return Mathf.Max(0f, DesktopGameHud.TokenCapacity - timeSpent - m_ExtraTokensSpent);
    }
}
