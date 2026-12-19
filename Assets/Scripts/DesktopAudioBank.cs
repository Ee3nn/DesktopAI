using System;
using UnityEngine;
using Chapter = LevelCompletionFlow.Chapter;

public sealed class DesktopAudioBank : ScriptableObject
{
    [Serializable]
    public struct Recording
    {
        [TextArea(1, 4)] public string subtitle;
        public AudioClip clip;
    }

    public AudioClip cooling, drive;
    public AudioClip music, levelOneMusic, levelTwoMusic, levelThreeMusic;
    public AudioClip grab, drop, click, file, recycle, incoming, warning;
    public Recording[] dialogue;

    internal AudioClip MusicFor(Chapter chapter)
    {
        var clip = chapter switch
        {
            Chapter.Tutorial => music,
            Chapter.LevelOne => levelOneMusic,
            Chapter.LevelTwo => levelTwoMusic,
            Chapter.LevelThree => levelThreeMusic,
            _ => throw new ArgumentOutOfRangeException(nameof(chapter))
        };
        if (clip == null)
            throw new MissingReferenceException($"The Desktop Audio bank needs a music loop for {chapter}.");
        return clip;
    }

    public AudioClip VoiceFor(string line)
    {
        // Match the authored line, not a queue index: choices can change which reaction plays next.
        foreach (var recording in dialogue)
            if (recording.subtitle == line)
                return recording.clip;
        return null;
    }
}
