using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

[System.Serializable]
public class PianoKey
{
    [Tooltip("MIDIノート番号（例: 60 = C4）")]
    public int midiNote;

    [Tooltip("鍵盤表示に使う Image コンポーネント")]
    public Image keyImage;

    [Tooltip("鍵盤が押されたときの色")]
    public Color pressedColor = new Color(1f, 0.85f, 0.4f);

    [HideInInspector]
    public Color normalColor;
}

public class PianoKeyboardUI : MonoBehaviour
{
    public static PianoKeyboardUI Instance { get; private set; }

    [Tooltip("ピアノ鍵盤を登録します。MIDIノート番号を設定してください。")]
    public List<PianoKey> keys = new List<PianoKey>();

    [Tooltip("再生に使う AudioSource。指定しない場合は同じ GameObject の AudioSource を自動取得します。")]
    public AudioSource audioSource;

    [Tooltip("MIDIノート番号に対応する AudioClip のリスト。lowestMidiNote から順番に並べます。")]
    public List<AudioClip> noteAudioClips = new List<AudioClip>();

    [Tooltip("noteAudioClips の先頭が対応する MIDI ノート番号")]
    public int lowestMidiNote = 21;

    [Tooltip("鍵盤が押された時の色")]
    public Color pressedKeyColor = new Color(1f, 0.85f, 0.4f);

    [Tooltip("鍵盤が次に弾くべき音として表示される色")]
    public Color nextNoteColor = new Color(1f, 0.4f, 0.4f);

    [Tooltip("押下中または完了済みノートの色")]
    public Color completedNoteColor = new Color(0.08f, 0.68f, 0.32f, 1f);

    [Tooltip("鍵盤の通常色（キー色）")]
    public Color releasedKeyColor = Color.white;

    [Tooltip("押下表示を自動的に解除するまでの秒数。MIDI OFF イベントが来ない場合に使います。")]
    public float autoReleaseTime = 0.15f;

    [Tooltip("NoteOn の音量スケール")]
    [Range(0f, 1f)]
    public float maxVolume = 1f;

    public Text nextNoteText;

    private readonly Dictionary<int, Coroutine> activeReleaseCoroutines = new Dictionary<int, Coroutine>();
    private readonly HashSet<int> currentNextNotes = new HashSet<int>();
    private readonly HashSet<int> currentlyPressedNotes = new HashSet<int>();
    private bool normalColorsInitialized;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            CaptureNormalColors();
            return;
        }

        if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    private void Start()
    {
        try
        {
            if (audioSource == null)
            {
                audioSource = GetComponent<AudioSource>();
            }

            CaptureNormalColors();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
        }
    }

    public void ProcessMidiMessage(string type, int note, int velocity)
    {
        if (type == "on")
        {
            currentlyPressedNotes.Add(note);
            RefreshKeyColor(note);
            PlayNoteAudio(note, velocity);
            ScheduleAutoRelease(note);

            if (ScoreScreen.Instance != null)
            {
                ScoreScreen.Instance.OnKeyboardNotePressed(note);
            }
        }
        else if (type == "off")
        {
            currentlyPressedNotes.Remove(note);
            RefreshKeyColor(note);
            CancelAutoRelease(note);
        }
    }

    public void SetNextNote(int note, string noteName = null)
    {
        SetNextNotes(new List<int> { note }, noteName);
    }

    public void SetNextNotes(IEnumerable<int> notes, string label = null)
    {
        currentNextNotes.Clear();

        if (notes != null)
        {
            foreach (var note in notes)
            {
                currentNextNotes.Add(note);
            }
        }

        RefreshAllKeys();

        if (nextNoteText != null)
        {
            if (!string.IsNullOrEmpty(label))
            {
                nextNoteText.text = label;
            }
            else
            {
                nextNoteText.text = currentNextNotes.Count == 0
                    ? "Next note: -"
                    : $"Next notes: {string.Join(", ", currentNextNotes.Select(n => n.ToString()))}";
            }
        }
    }

    public void ClearNextNote()
    {
        currentNextNotes.Clear();
        RefreshAllKeys();
        if (nextNoteText != null)
        {
            nextNoteText.text = "Next note: -";
        }
    }

    public void OnKeyClick(int midiNote)
    {
        ProcessMidiMessage("on", midiNote, 100);
    }

    private void ClearNextNoteHighlight()
    {
        currentNextNotes.Clear();
        RefreshAllKeys();
    }

    private void RefreshKeyColor(int note)
    {
        EnsureNormalColors();

        var key = keys.Find(k => k.midiNote == note);
        if (key == null || key.keyImage == null)
        {
            return;
        }

        if (currentlyPressedNotes.Contains(note))
        {
            key.keyImage.color = completedNoteColor;
        }
        else if (currentNextNotes.Contains(note))
        {
            key.keyImage.color = nextNoteColor;
        }
        else
        {
            key.keyImage.color = key.normalColor;
        }
    }

    private void RefreshAllKeys()
    {
        EnsureNormalColors();

        for (int i = 0; i < keys.Count; i++)
        {
            RefreshKeyColor(keys[i].midiNote);
        }
    }

    private void ScheduleAutoRelease(int note)
    {
        if (autoReleaseTime <= 0f)
        {
            return;
        }

        CancelAutoRelease(note);
        activeReleaseCoroutines[note] = StartCoroutine(AutoRelease(note, autoReleaseTime));
    }

    private void CancelAutoRelease(int note)
    {
        if (activeReleaseCoroutines.TryGetValue(note, out var coroutine))
        {
            StopCoroutine(coroutine);
            activeReleaseCoroutines.Remove(note);
        }
    }

    private System.Collections.IEnumerator AutoRelease(int note, float delay)
    {
        yield return new WaitForSeconds(delay);
        currentlyPressedNotes.Remove(note);
        RefreshKeyColor(note);
        activeReleaseCoroutines.Remove(note);
    }

    public void ResetProgressHighlights()
    {
        currentlyPressedNotes.Clear();
        currentNextNotes.Clear();

        foreach (var running in activeReleaseCoroutines.Values)
        {
            if (running != null)
            {
                StopCoroutine(running);
            }
        }

        activeReleaseCoroutines.Clear();
        RefreshAllKeys();
    }

    private void EnsureNormalColors()
    {
        if (!normalColorsInitialized)
        {
            CaptureNormalColors();
        }
    }

    private void CaptureNormalColors()
    {
        for (int i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if (key != null && key.keyImage != null)
            {
                key.normalColor = key.keyImage.color;
            }
        }

        normalColorsInitialized = true;
    }

    private void PlayNoteAudio(int note, int velocity)
    {
        if (audioSource == null || noteAudioClips == null || noteAudioClips.Count == 0)
        {
            return;
        }

        int clipIndex = note - lowestMidiNote;
        if (clipIndex < 0 || clipIndex >= noteAudioClips.Count)
        {
            return;
        }

        var clip = noteAudioClips[clipIndex];
        if (clip == null)
        {
            return;
        }

        float volume = Mathf.Clamp01(velocity / 127f) * maxVolume;
        audioSource.PlayOneShot(clip, volume);
    }
}
