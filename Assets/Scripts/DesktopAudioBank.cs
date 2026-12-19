using System;
using UnityEngine;

public sealed class DesktopAudioBank : ScriptableObject
{
    [Serializable]
    public struct Recording
    {
        [TextArea(1, 4)] public string subtitle;
        public AudioClip clip;
    }

    public AudioClip cooling, drive, music;
    public AudioClip grab, drop, click, file, recycle, incoming, warning;
    public Recording[] dialogue;

    public AudioClip VoiceFor(string line)
    {
        // Match the authored line, not a queue index: choices can change which reaction plays next.
        foreach (var recording in dialogue)
            if (recording.subtitle == line)
                return recording.clip;
        return null;
    }
}
