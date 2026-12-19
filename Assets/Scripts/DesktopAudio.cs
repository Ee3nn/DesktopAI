using UnityEngine;
using Chapter = LevelCompletionFlow.Chapter;
using Speaker = LevelThreeConflictOrders.Speaker;

[DisallowMultipleComponent]
public sealed class DesktopAudio : MonoBehaviour
{
    internal static DesktopAudio current { get; private set; }

    DesktopAudioBank m_Bank;
    AudioSource m_Voice;
    AudioSource m_Effects;
    AudioSource m_Fans;
    AudioSource m_Drive;
    AudioSource m_Music;

    void Awake()
    {
        m_Bank = Resources.Load<DesktopAudioBank>("Desktop Audio");
        if (m_Bank == null)
            throw new MissingReferenceException("The Desktop Audio bank is missing from Resources.");
        m_Voice = Source("Dialogue Voice");
        m_Voice.priority = 16;
        m_Effects = Source("Desktop Effects");
        m_Fans = Source("Cooling Fans", m_Bank.cooling);
        m_Drive = Source("Drive Activity", m_Bank.drive);
        m_Music = Source("Background Music", m_Bank.MusicFor(Chapter.Tutorial), spatialBlend: 0f);
    }

    AudioSource Source(string label, AudioClip loop = null, float spatialBlend = 0.65f)
    {
        var node = new GameObject(label);
        node.transform.SetParent(transform, false);
        var source = node.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.dopplerLevel = 0f;
        if (loop != null)
        {
            source.clip = loop;
            source.loop = true;
            source.volume = 0f;
            source.spatialBlend = spatialBlend;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 26f;
        }
        return source;
    }

    void OnEnable()
    {
        current = this;
        m_Fans.Play();
        m_Drive.Play();
        m_Music.Play();
    }

    void OnDisable()
    {
        if (current == this)
            current = null;
        StopVoice();
        m_Effects.Stop();
        m_Fans.Stop();
        m_Drive.Stop();
        m_Music.Stop();
    }

    void LateUpdate()
    {
        var room = ComputerHardwareEnclosure.current;
        var audible = room != null && !LevelCompletionFlow.gameplayLocked;
        var mix = !audible ? 0f : m_Voice.isPlaying ? 0.32f : 1f;
        var speed = audible ? room.fanSpeedFraction : 0f;
        if (audible)
        {
            var bounds = room.floorBounds;
            var center = room.transform.TransformPoint(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z))
                + room.transform.up * 2f;
            var offset = room.transform.TransformVector(Vector3.right * bounds.extents.x);
            m_Fans.transform.position = center + offset;
            m_Drive.transform.position = center - offset;
        }
        m_Fans.pitch = Mathf.Lerp(0.9f, 1.32f, speed);
        var blend = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
        m_Fans.volume = Mathf.Lerp(m_Fans.volume, mix * Mathf.Lerp(0.19f, 0.34f, speed), blend);
        m_Drive.volume = Mathf.Lerp(m_Drive.volume, mix * 0.16f, blend);
        var musicVolume = m_Music.clip == m_Bank.music ? 0.2f : 0.12f;
        m_Music.volume = Mathf.Lerp(m_Music.volume, mix * musicVolume, blend);
    }

    internal void SetChapterMusic(Chapter chapter)
    {
        // Chapters can share a live desktop, while opening a folder changes the active scene.
        var clip = m_Bank.MusicFor(chapter);
        if (m_Music.clip == clip)
            return;
        m_Music.Stop();
        m_Music.clip = clip;
        m_Music.volume = 0f;
        m_Music.Play();
    }

    internal AudioClip PlayVoice(string line, Speaker speaker)
    {
        var clip = m_Bank.VoiceFor(line);
        if (clip == null)
        {
            Debug.LogWarning($"No recording for \"{line}\". Using caption timing.", this);
            return null;
        }
        m_Voice.panStereo = speaker == Speaker.Mom ? -0.14f : speaker == Speaker.Dad ? 0.14f : 0f;
        m_Voice.clip = clip;
        m_Voice.Play();
        return clip;
    }

    internal void StopVoice()
    {
        m_Voice.Stop();
        m_Voice.clip = null;
    }

    internal void Grab() => m_Effects.PlayOneShot(m_Bank.grab, 0.55f);
    internal void Drop() => m_Effects.PlayOneShot(m_Bank.drop, 0.45f);
    internal void Click() => m_Effects.PlayOneShot(m_Bank.click, 0.45f);
    internal void File() => m_Effects.PlayOneShot(m_Bank.file, 0.65f);
    internal void Recycle() => m_Effects.PlayOneShot(m_Bank.recycle, 0.72f);
    internal void Incoming() => m_Effects.PlayOneShot(m_Bank.incoming, 0.48f);
    internal void Warning() => m_Effects.PlayOneShot(m_Bank.warning, 0.55f);
}
