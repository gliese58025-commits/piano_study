using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using System.Xml;
using System.Linq;

public class ScoreScreen : MonoBehaviour
{
    public enum PlaybackMode
    {
        GuidedInput,
        AutoScroll
    }

    public static ScoreScreen Instance { get; private set; }

    public Text songTitleText;
    public Text nextNoteText;
    public InputField speedInputField;
    public Text speedValueText;
    public TextAsset musicXmlAsset;
    public string musicXmlFileName = "UnderConstruction-PianoTest.bytes";
    public PianoKeyboardUI keyboardUI;
    public RectTransform sheetPanel;
    public PlaybackMode playbackMode = PlaybackMode.GuidedInput;

    private RectTransform sheetContent;
    private List<Text> sheetNoteTexts = new List<Text>();
    private List<int> noteSequence = new List<int>();
    private List<float> noteOnsetUnits = new List<float>();
    private List<int> noteOnsetTicks = new List<int>();
    private List<float> noteDurationUnits = new List<float>();
    private List<float> noteOnsetSeconds = new List<float>();
    private List<float> noteDurationSeconds = new List<float>();
    private List<float> noteXPositions = new List<float>();
    private List<List<int>> onsetGroups = new List<List<int>>();
    private HashSet<int> playedInCurrentGroup = new HashSet<int>();
    private HashSet<int> completedGroupIndices = new HashSet<int>();
    private HashSet<int> completedNoteIndices = new HashSet<int>();
    private int currentNoteIndex = 0;
    private int currentGroupIndex = 0;
    private const int notesPerLine = 16;
    private static readonly Color noteDefaultColor = new Color(0.06f, 0.06f, 0.06f, 1f);
    private static readonly Color noteActiveColor = new Color(0.9f, 0.1f, 0.1f, 1f);
    private float scrollSpeed = 260f;
    private float targetContentX = 0f;
    private bool isAnimatingScroll;
    private float musicXmlDivisions = 8f;
    private float musicXmlQuarterBpm = 120f;
    private float musicXmlBeats = 4f;
    private float musicXmlBeatType = 4f;
    private const int previewMeasuresPerScreen = 4;
    private const float sheetLeftPadding = 80f;
    private const float sheetRightPadding = 80f;
    private const float measureBarFixedY = -140f;
    private const float measureBarFixedHeight = 200f;
    private const float timingLineOffsetX = 64f;
    private const float timingLineY = -140f;
    private const float timingLineHeight = 200f;
    private static readonly Color noteCompletedColor = new Color(0.08f, 0.68f, 0.32f, 1f);
    private static readonly Color timingLineColor = new Color(0.08f, 0.62f, 0.78f, 0.95f);
    private static readonly Color midiDisconnectedColor = new Color(0.84f, 0.18f, 0.18f, 0.95f);
    private static readonly Color midiConnectedColor = new Color(0.1f, 0.72f, 0.25f, 0.95f);
    private RectTransform timingLineRect;
    private Image midiStatusDot;
    private Text midiStatusLabel;
    private float midiStatusRefreshTimer;
    private bool lastMidiConnected;
    private string lastMidiStatusText = string.Empty;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        try
        {
            var selectedResource = PlayerPrefs.GetString("SelectedMusicXmlResource", string.Empty);
            if (!string.IsNullOrEmpty(selectedResource))
            {
                musicXmlFileName = selectedResource;
                musicXmlAsset = null;
            }

            if (songTitleText != null)
            {
                songTitleText.text = PlayerPrefs.GetString("SelectedSongTitle", "No Song Selected");
            }

            EnsureMidiReceiverExists();
            EnsureMidiStatusIndicator();
            RefreshMidiStatusIndicator(true);

            InitializeNoteSequence();
            BuildOnsetGroups();
            InitializeSheet();
            InitializeSpeedControls();
            UpdateNextNote();

            if (keyboardUI != null)
            {
                keyboardUI.nextNoteText = nextNoteText;
            }

            BindButtons();
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
        }
    }

    private void BindButtons()
    {
        var allButtons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include);
        foreach (var button in allButtons)
        {
            if (button.name == "AdvanceButton")
            {
                button.onClick.RemoveListener(AdvanceNote);
                button.onClick.AddListener(AdvanceNote);
            }
            else if (button.name == "PlayPauseButton")
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(ToggleScrollPreview);
            }
            else if (button.name == "StopButton")
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(ResetPlayback);
            }
            else if (button.name == "GuidedModeButton")
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(SetGuidedInputMode);
            }
            else if (button.name == "AutoModeButton")
            {
                button.onClick.RemoveAllListeners();
                button.onClick.AddListener(SetAutoScrollMode);
            }
        }
    }

    public void ResetPlayback()
    {
        isAnimatingScroll = false;
        currentGroupIndex = 0;
        playedInCurrentGroup.Clear();
        completedGroupIndices.Clear();
        completedNoteIndices.Clear();

        if (onsetGroups.Count > 0)
        {
            currentNoteIndex = onsetGroups[0][0];
        }
        else
        {
            currentNoteIndex = 0;
        }

        if (sheetContent != null)
        {
            sheetContent.anchoredPosition = Vector2.zero;
        }

        targetContentX = 0f;
        if (keyboardUI != null)
        {
            keyboardUI.ResetProgressHighlights();
        }

        UpdateNextNote();
    }

    private void InitializeSpeedControls()
    {
        if (speedInputField != null)
        {
            speedInputField.text = Mathf.RoundToInt(scrollSpeed).ToString();
            speedInputField.onEndEdit.RemoveListener(ApplySpeedFromInput);
            speedInputField.onEndEdit.AddListener(ApplySpeedFromInput);
        }

        UpdateSpeedLabel();
    }

    public void ApplySpeedFromInput(string value)
    {
        if (float.TryParse(value, out var parsedSpeed))
        {
            scrollSpeed = Mathf.Clamp(parsedSpeed, 40f, 1200f);
        }

        UpdateSpeedLabel();
    }

    public void SetScrollSpeed(float value)
    {
        scrollSpeed = Mathf.Clamp(value, 40f, 1200f);
        if (speedInputField != null)
        {
            speedInputField.text = Mathf.RoundToInt(scrollSpeed).ToString();
        }
        UpdateSpeedLabel();
    }

    private void UpdateSpeedLabel()
    {
        if (speedValueText != null)
        {
            speedValueText.text = $"Speed: {Mathf.RoundToInt(scrollSpeed)}";
        }
    }

    private void ToggleScrollPreview()
    {
        SetAutoScrollMode();
        isAnimatingScroll = !isAnimatingScroll;
        UpdateNextNote();
    }

    private void Update()
    {
        if (!isAnimatingScroll || sheetContent == null)
        {
            return;
        }

        var current = sheetContent.anchoredPosition;
        var nextX = current.x - (scrollSpeed * Time.deltaTime);
        sheetContent.anchoredPosition = new Vector2(nextX, current.y);

        if (playbackMode == PlaybackMode.AutoScroll)
        {
            UpdateAutoScrollProgressByTimingLine();
        }

        midiStatusRefreshTimer += Time.deltaTime;
        if (midiStatusRefreshTimer >= 0.35f)
        {
            midiStatusRefreshTimer = 0f;
            RefreshMidiStatusIndicator(false);
        }
    }

    private void EnsureMidiReceiverExists()
    {
        var receiver = FindAnyObjectByType<MidiReceiver>();
        if (receiver != null)
        {
            if (string.IsNullOrEmpty(receiver.unityObjectName))
            {
                receiver.unityObjectName = "MidiReceiver";
            }

            receiver.gameObject.name = receiver.unityObjectName;
            return;
        }

        var receiverObject = new GameObject("MidiReceiver");
        receiver = receiverObject.AddComponent<MidiReceiver>();
        receiver.unityObjectName = "MidiReceiver";
        receiver.logMidiMessages = true;
    }

    private void EnsureMidiStatusIndicator()
    {
        var canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            return;
        }

        var rootTransform = canvas.transform.Find("MidiConnectionIndicator");
        RectTransform rootRect;
        if (rootTransform == null)
        {
            var root = new GameObject("MidiConnectionIndicator", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvas.transform, false);
            rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 1f);
            rootRect.anchorMax = new Vector2(0.5f, 1f);
            rootRect.pivot = new Vector2(0.5f, 1f);
            rootRect.anchoredPosition = new Vector2(0f, -12f);
            rootRect.sizeDelta = new Vector2(260f, 30f);

            var bg = root.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.35f);

            var dotObj = new GameObject("Dot", typeof(RectTransform), typeof(Image));
            dotObj.transform.SetParent(root.transform, false);
            var dotRect = dotObj.GetComponent<RectTransform>();
            dotRect.anchorMin = new Vector2(0f, 0.5f);
            dotRect.anchorMax = new Vector2(0f, 0.5f);
            dotRect.pivot = new Vector2(0.5f, 0.5f);
            dotRect.anchoredPosition = new Vector2(16f, 0f);
            dotRect.sizeDelta = new Vector2(12f, 12f);
            midiStatusDot = dotObj.GetComponent<Image>();

            var labelObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObj.transform.SetParent(root.transform, false);
            var labelRect = labelObj.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0f);
            labelRect.anchorMax = new Vector2(1f, 1f);
            labelRect.offsetMin = new Vector2(30f, 0f);
            labelRect.offsetMax = new Vector2(-6f, 0f);

            midiStatusLabel = labelObj.GetComponent<Text>();
            midiStatusLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            midiStatusLabel.fontSize = 14;
            midiStatusLabel.alignment = TextAnchor.MiddleLeft;
            midiStatusLabel.color = new Color(1f, 1f, 1f, 0.95f);
            midiStatusLabel.raycastTarget = false;
        }
        else
        {
            rootRect = rootTransform as RectTransform;
            if (rootRect != null)
            {
                rootRect.SetAsLastSibling();
            }

            var dotTransform = rootTransform.Find("Dot");
            midiStatusDot = dotTransform != null ? dotTransform.GetComponent<Image>() : null;
            var labelTransform = rootTransform.Find("Label");
            midiStatusLabel = labelTransform != null ? labelTransform.GetComponent<Text>() : null;
        }
    }

    private void RefreshMidiStatusIndicator(bool force)
    {
        if (midiStatusDot == null || midiStatusLabel == null)
        {
            EnsureMidiStatusIndicator();
        }

        if (midiStatusDot == null || midiStatusLabel == null)
        {
            return;
        }

        bool connected = MidiReceiver.MidiConnected;
        string status = MidiReceiver.MidiStatusText;

        if (!connected)
        {
            float recentThresholdSec = 2.5f;
            if (Time.realtimeSinceStartup - MidiReceiver.LastMidiEventRealtime <= recentThresholdSec)
            {
                connected = true;
                status = "Receiving MIDI";
            }
        }

        if (string.IsNullOrEmpty(status) || status == "disconnected")
        {
            var bridgeStatus = AndroidMidiBridge.GetConnectionStatus();
            bool bridgeConnected = AndroidMidiBridge.IsMidiConnected();
            if (bridgeConnected)
            {
                connected = true;
            }

            if (!string.IsNullOrEmpty(bridgeStatus))
            {
                status = bridgeStatus;
            }
        }

        if (!force && connected == lastMidiConnected && status == lastMidiStatusText)
        {
            return;
        }

        lastMidiConnected = connected;
        lastMidiStatusText = status;
        midiStatusDot.color = connected ? midiConnectedColor : midiDisconnectedColor;
        midiStatusLabel.text = connected ? $"MIDI: Connected ({status})" : $"MIDI: Disconnected ({status})";
    }

    public void AdvanceNote()
    {
        if (currentGroupIndex >= onsetGroups.Count)
        {
            return;
        }

        MarkGroupAsCompleted(currentGroupIndex);
        currentGroupIndex++;
        playedInCurrentGroup.Clear();
        if (currentGroupIndex < onsetGroups.Count)
        {
            currentNoteIndex = onsetGroups[currentGroupIndex][0];
        }

        if (playbackMode == PlaybackMode.GuidedInput)
        {
            ScrollSheetIfNeeded();
        }

        UpdateNextNote();
    }

    public void OnKeyboardNotePressed(int midiNote)
    {
        if (currentGroupIndex >= onsetGroups.Count)
        {
            return;
        }

        var group = onsetGroups[currentGroupIndex];
        bool belongsToGroup = false;
        for (int i = 0; i < group.Count; i++)
        {
            if (noteSequence[group[i]] == midiNote)
            {
                belongsToGroup = true;
                break;
            }
        }

        if (!belongsToGroup)
        {
            return;
        }

        playedInCurrentGroup.Add(midiNote);
        MarkCurrentGroupNoteAsCompleted(midiNote);

        var requiredNotes = new HashSet<int>();
        for (int i = 0; i < group.Count; i++)
        {
            requiredNotes.Add(noteSequence[group[i]]);
        }

        bool completed = true;
        foreach (var required in requiredNotes)
        {
            if (!playedInCurrentGroup.Contains(required))
            {
                completed = false;
                break;
            }
        }

        if (completed && playbackMode == PlaybackMode.GuidedInput)
        {
            AdvanceNote();
        }
        else
        {
            HighlightSheetNotes();
        }
    }

    public void SetGuidedInputMode()
    {
        playbackMode = PlaybackMode.GuidedInput;
        isAnimatingScroll = false;
        UpdateNextNote();
    }

    public void SetAutoScrollMode()
    {
        playbackMode = PlaybackMode.AutoScroll;
        UpdateNextNote();
    }

    private void InitializeNoteSequence()
    {
        noteSequence.Clear();
        noteOnsetUnits.Clear();
        noteOnsetTicks.Clear();
        noteDurationUnits.Clear();
        noteOnsetSeconds.Clear();
        noteDurationSeconds.Clear();
        noteXPositions.Clear();
        musicXmlDivisions = 8f;
        musicXmlQuarterBpm = 120f;
        musicXmlBeats = 4f;
        musicXmlBeatType = 4f;

        if (TryLoadNoteSequenceFromMusicXml())
        {
            return;
        }

        var fallback = new[]
        {
            60, 62, 64, 65, 67, 69, 71, 72,
            71, 69, 67, 65, 64, 62, 60, 62,
            64, 65, 67, 69, 71, 72, 71, 69,
            67, 65, 64, 62, 60, 62, 64, 65
        };

        for (int i = 0; i < fallback.Length; i++)
        {
            noteSequence.Add(fallback[i]);
            noteOnsetUnits.Add(i * 4f);
            noteOnsetTicks.Add(i * 4);
            noteDurationUnits.Add(4f);
            noteOnsetSeconds.Add(i * 0.5f);
            noteDurationSeconds.Add(0.5f);
        }
    }

    private void BuildOnsetGroups()
    {
        onsetGroups.Clear();
        currentGroupIndex = 0;
        currentNoteIndex = 0;
        playedInCurrentGroup.Clear();
        completedGroupIndices.Clear();
        completedNoteIndices.Clear();

        if (noteSequence.Count == 0)
        {
            return;
        }

        var ordered = new List<(int index, int onsetKey)>();
        for (int i = 0; i < noteSequence.Count; i++)
        {
            int onsetKey;
            if (i < noteOnsetTicks.Count)
            {
                onsetKey = noteOnsetTicks[i];
            }
            else
            {
                float onset = i < noteOnsetUnits.Count ? noteOnsetUnits[i] : i * 4f;
                onsetKey = Mathf.RoundToInt(onset * 1000f);
            }

            ordered.Add((i, onsetKey));
        }

        ordered.Sort((a, b) =>
        {
            int byOnset = a.onsetKey.CompareTo(b.onsetKey);
            if (byOnset != 0)
            {
                return byOnset;
            }

            return a.index.CompareTo(b.index);
        });

        var currentGroup = new List<int>();
        int currentOnsetKey = ordered[0].onsetKey;
        for (int i = 0; i < ordered.Count; i++)
        {
            var item = ordered[i];
            if (item.onsetKey != currentOnsetKey)
            {
                if (currentGroup.Count > 0)
                {
                    currentGroup.Sort();
                    onsetGroups.Add(currentGroup);
                }

                currentGroup = new List<int>();
                currentOnsetKey = item.onsetKey;
            }

            currentGroup.Add(item.index);
        }

        if (currentGroup.Count > 0)
        {
            currentGroup.Sort();
            onsetGroups.Add(currentGroup);
        }

        if (onsetGroups.Count > 0)
        {
            currentNoteIndex = onsetGroups[0][0];
        }

        int previewCount = Mathf.Min(8, onsetGroups.Count);
        for (int i = 0; i < previewCount; i++)
        {
            var group = onsetGroups[i];
            var labels = new List<string>();
            int onsetTick = -1;
            for (int j = 0; j < group.Count; j++)
            {
                int idx = group[j];
                if (idx >= 0 && idx < noteSequence.Count)
                {
                    if (onsetTick < 0 && idx < noteOnsetTicks.Count)
                    {
                        onsetTick = noteOnsetTicks[idx];
                    }
                    labels.Add(MidiNoteName(noteSequence[idx]));
                }
            }

            Debug.Log($"OnsetGroup[{i}] onsetTick={onsetTick} size={group.Count} notes={string.Join(",", labels)}");
        }
    }

    private bool TryLoadNoteSequenceFromMusicXml()
    {
        try
        {
            string xmlText = null;
            string xmlSource = "";

            if (musicXmlAsset != null)
            {
                xmlText = musicXmlAsset.text;
                xmlSource = "Inspector musicXmlAsset";
            }

            var resourceName = Path.GetFileNameWithoutExtension(musicXmlFileName);
            if (string.IsNullOrEmpty(xmlText) && !string.IsNullOrEmpty(resourceName))
            {
                var resourceAsset = Resources.Load<TextAsset>(resourceName);
                if (resourceAsset != null)
                {
                    xmlText = resourceAsset.text;
                    xmlSource = $"Resources/{resourceName}";
                }
            }

#if UNITY_EDITOR || UNITY_STANDALONE
            if (string.IsNullOrEmpty(xmlText))
            {
                var candidatePaths = new[]
                {
                    Path.Combine(Application.dataPath, "..", musicXmlFileName),
                    Path.Combine(Directory.GetCurrentDirectory(), musicXmlFileName),
                    Path.Combine(Application.dataPath, musicXmlFileName)
                };

                foreach (var path in candidatePaths)
                {
                    if (!string.IsNullOrEmpty(xmlText))
                    {
                        break;
                    }

                    if (File.Exists(path))
                    {
                        xmlText = File.ReadAllText(path);
                        xmlSource = path;
                        break;
                    }
                }
            }
#endif

            if (string.IsNullOrEmpty(xmlText))
            {
                return false;
            }

            Debug.Log($"ScoreScreen loading MusicXML from: {xmlSource}");

            var xml = new XmlDocument();
            xml.LoadXml(xmlText);

            var partNode = xml.SelectSingleNode("/score-partwise/part");
            if (partNode == null)
            {
                return false;
            }

            float currentTimeUnits = 0f;
            int currentTimeTicks = 0;
            float currentTimeSeconds = 0f;
            float lastNoteOnset = 0f;
            int lastNoteOnsetTick = 0;
            float lastNoteOnsetSeconds = 0f;
            float currentQuarterBpm = musicXmlQuarterBpm;

            foreach (XmlNode measure in partNode.SelectNodes("measure"))
            {
                foreach (XmlNode child in measure.ChildNodes)
                {
                    var childName = child.LocalName;
                    if (childName == "attributes")
                    {
                        var divisionsNode = FindChildByLocalName(child, "divisions");
                        if (divisionsNode != null && float.TryParse(divisionsNode.InnerText, out var parsedDivisions))
                        {
                            musicXmlDivisions = Mathf.Max(1f, parsedDivisions);
                        }

                        var timeNode = FindChildByLocalName(child, "time");
                        var beatsNode = FindChildByLocalName(timeNode, "beats");
                        if (beatsNode != null && float.TryParse(beatsNode.InnerText, out var parsedBeats))
                        {
                            musicXmlBeats = Mathf.Max(1f, parsedBeats);
                        }

                        var beatTypeNode = FindChildByLocalName(timeNode, "beat-type");
                        if (beatTypeNode != null && float.TryParse(beatTypeNode.InnerText, out var parsedBeatType))
                        {
                            musicXmlBeatType = Mathf.Max(1f, parsedBeatType);
                        }
                    }
                    else if (childName == "direction")
                    {
                        TryUpdateQuarterBpm(child, ref currentQuarterBpm);
                    }
                    else if (childName == "backup")
                    {
                        int backupTicks = ReadDurationTicks(FindChildByLocalName(child, "duration"), musicXmlDivisions);
                        float backup = backupTicks;
                        currentTimeUnits = Mathf.Max(0f, currentTimeUnits - backup);
                        currentTimeTicks = Mathf.Max(0, currentTimeTicks - backupTicks);
                        currentTimeSeconds = Mathf.Max(0f, currentTimeSeconds - ConvertDurationUnitsToSeconds(backup, currentQuarterBpm, musicXmlDivisions));
                    }
                    else if (childName == "forward")
                    {
                        int forwardTicks = ReadDurationTicks(FindChildByLocalName(child, "duration"), musicXmlDivisions);
                        float fwd = forwardTicks;
                        currentTimeUnits += fwd;
                        currentTimeTicks += forwardTicks;
                        currentTimeSeconds += ConvertDurationUnitsToSeconds(fwd, currentQuarterBpm, musicXmlDivisions);
                    }
                    else if (childName == "note")
                    {
                        bool isChord = FindChildByLocalName(child, "chord") != null;
                        bool isRest = FindChildByLocalName(child, "rest") != null;
                        int durationTicks = ReadDurationTicks(FindChildByLocalName(child, "duration"), musicXmlDivisions);
                        float duration = durationTicks;
                        float durationSeconds = ConvertDurationUnitsToSeconds(duration, currentQuarterBpm, musicXmlDivisions);
                        float onset = isChord ? lastNoteOnset : currentTimeUnits;
                        int onsetTick = isChord ? lastNoteOnsetTick : currentTimeTicks;
                        float onsetSeconds = isChord ? lastNoteOnsetSeconds : currentTimeSeconds;

                        if (!isRest)
                        {
                            var pitchNode = FindChildByLocalName(child, "pitch");
                            if (pitchNode != null)
                            {
                                var stepNode = FindChildByLocalName(pitchNode, "step");
                                var octaveNode = FindChildByLocalName(pitchNode, "octave");
                                if (stepNode != null && octaveNode != null && int.TryParse(octaveNode.InnerText, out var octave))
                                {
                                    int alter = 0;
                                    var alterNode = FindChildByLocalName(pitchNode, "alter");
                                    if (alterNode != null)
                                    {
                                        int.TryParse(alterNode.InnerText, out alter);
                                    }

                                    int midi = ToMidi(stepNode.InnerText, alter, octave);
                                    noteSequence.Add(midi);
                                    noteOnsetUnits.Add(onset);
                                    noteOnsetTicks.Add(onsetTick);
                                    noteDurationUnits.Add(duration);
                                    noteOnsetSeconds.Add(onsetSeconds);
                                    noteDurationSeconds.Add(durationSeconds);
                                }
                            }
                        }

                        if (!isChord)
                        {
                            lastNoteOnset = onset;
                            lastNoteOnsetTick = onsetTick;
                            lastNoteOnsetSeconds = onsetSeconds;
                            currentTimeUnits += duration;
                            currentTimeTicks += durationTicks;
                            currentTimeSeconds += durationSeconds;
                        }
                    }
                }
            }

            musicXmlQuarterBpm = currentQuarterBpm;

            return noteSequence.Count > 0;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"MusicXML parse failed: {e.Message}");
            noteSequence.Clear();
            return false;
        }
    }

    private float ReadDuration(XmlNode durationNode, float fallback)
    {
        if (durationNode != null && float.TryParse(durationNode.InnerText, out var duration))
        {
            return Mathf.Max(0f, duration);
        }

        return Mathf.Max(1f, fallback);
    }

    private int ReadDurationTicks(XmlNode durationNode, float fallback)
    {
        if (durationNode != null && int.TryParse(durationNode.InnerText, out var duration))
        {
            return Mathf.Max(0, duration);
        }

        return Mathf.Max(1, Mathf.RoundToInt(fallback));
    }

    private XmlNode FindChildByLocalName(XmlNode parent, string localName)
    {
        if (parent == null)
        {
            return null;
        }

        foreach (XmlNode child in parent.ChildNodes)
        {
            if (child.LocalName == localName)
            {
                return child;
            }
        }

        return null;
    }

    private bool TryUpdateQuarterBpm(XmlNode directionNode, ref float quarterBpm)
    {
        if (directionNode == null)
        {
            return false;
        }

        var soundNode = directionNode.SelectSingleNode("sound");
        if (soundNode?.Attributes != null)
        {
            var tempoAttr = soundNode.Attributes["tempo"];
            if (tempoAttr != null && float.TryParse(tempoAttr.Value, out var soundTempo) && soundTempo > 0f)
            {
                quarterBpm = soundTempo;
                return true;
            }
        }

        var metronomeNode = directionNode.SelectSingleNode("direction-type/metronome");
        if (metronomeNode == null)
        {
            return false;
        }

        var perMinuteNode = metronomeNode.SelectSingleNode("per-minute");
        if (perMinuteNode == null || !float.TryParse(perMinuteNode.InnerText, out var perMinute) || perMinute <= 0f)
        {
            return false;
        }

        string beatUnit = metronomeNode.SelectSingleNode("beat-unit")?.InnerText;
        int dotCount = 0;
        foreach (XmlNode node in metronomeNode.ChildNodes)
        {
            if (node.Name == "beat-unit-dot")
            {
                dotCount++;
            }
        }

        float beatUnitQuarterLength = BeatUnitToQuarterLength(beatUnit, dotCount);
        quarterBpm = perMinute * beatUnitQuarterLength;
        return true;
    }

    private float BeatUnitToQuarterLength(string beatUnit, int dotCount)
    {
        float baseLength;
        switch ((beatUnit ?? "quarter").Trim().ToLowerInvariant())
        {
            case "long":
                baseLength = 16f;
                break;
            case "breve":
                baseLength = 8f;
                break;
            case "whole":
                baseLength = 4f;
                break;
            case "half":
                baseLength = 2f;
                break;
            case "quarter":
                baseLength = 1f;
                break;
            case "eighth":
                baseLength = 0.5f;
                break;
            case "16th":
                baseLength = 0.25f;
                break;
            case "32nd":
                baseLength = 0.125f;
                break;
            case "64th":
                baseLength = 0.0625f;
                break;
            case "128th":
                baseLength = 0.03125f;
                break;
            default:
                baseLength = 1f;
                break;
        }

        float length = baseLength;
        float add = baseLength;
        for (int i = 0; i < dotCount; i++)
        {
            add *= 0.5f;
            length += add;
        }

        return length;
    }

    private float ConvertDurationUnitsToSeconds(float durationUnits, float quarterBpm, float divisions)
    {
        float safeQuarterBpm = Mathf.Max(1f, quarterBpm);
        float safeDivisions = Mathf.Max(1f, divisions);
        float quarterDurationSeconds = 60f / safeQuarterBpm;
        return Mathf.Max(0f, durationUnits) * (quarterDurationSeconds / safeDivisions);
    }

    public IReadOnlyList<float> GetOnsetSeconds()
    {
        return noteOnsetSeconds;
    }

    public IReadOnlyList<float> GetDurationSeconds()
    {
        return noteDurationSeconds;
    }

    private int ToMidi(string step, int alter, int octave)
    {
        int semitone;
        switch (step)
        {
            case "C": semitone = 0; break;
            case "D": semitone = 2; break;
            case "E": semitone = 4; break;
            case "F": semitone = 5; break;
            case "G": semitone = 7; break;
            case "A": semitone = 9; break;
            case "B": semitone = 11; break;
            default: semitone = 0; break;
        }

        return (octave + 1) * 12 + semitone + alter;
    }

    private void InitializeSheet()
    {
        if (sheetPanel == null)
        {
            var sheetObj = GameObject.Find("SheetPanel");
            if (sheetObj != null)
            {
                sheetPanel = sheetObj.GetComponent<RectTransform>();
            }
        }

        if (sheetPanel == null)
        {
            return;
        }

        if (sheetPanel.gameObject.GetComponent<Mask>() == null)
        {
            sheetPanel.gameObject.AddComponent<Mask>();
        }

        var rectMask = sheetPanel.gameObject.GetComponent<RectMask2D>();
        if (rectMask != null)
        {
            Destroy(rectMask);
        }

        var panelImage = sheetPanel.GetComponent<Image>();
        if (panelImage == null)
        {
            panelImage = sheetPanel.gameObject.AddComponent<Image>();
            panelImage.color = new Color(1f, 1f, 1f, 0.01f);
        }

        if (panelImage != null)
        {
            panelImage.maskable = true;
        }

        var mask = sheetPanel.gameObject.GetComponent<Mask>();
        if (mask != null)
        {
            mask.showMaskGraphic = false;
        }

        var contentTransform = sheetPanel.Find("SheetContent");
        if (contentTransform == null)
        {
            var contentObj = new GameObject("SheetContent", typeof(RectTransform));
            contentObj.transform.SetParent(sheetPanel, false);
            sheetContent = contentObj.GetComponent<RectTransform>();
        }
        else
        {
            sheetContent = contentTransform.GetComponent<RectTransform>();
        }

        sheetContent.anchorMin = new Vector2(0, 1);
        sheetContent.anchorMax = new Vector2(0, 1);
        sheetContent.pivot = new Vector2(0, 1);
        sheetContent.anchoredPosition = Vector2.zero;
        sheetContent.sizeDelta = new Vector2(3600, 260);

        DisableAutoLayoutForManualPositioning(sheetContent);

        Canvas.ForceUpdateCanvases();
        CreateSheetNotes();
        CreateOrUpdateTimingGuideLine();
    }

    private void CreateSheetNotes()
    {
        float panelHeight = sheetPanel != null ? sheetPanel.rect.height : 0f;
        if (panelHeight < 10f && sheetPanel != null)
        {
            var canvas = sheetPanel.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                var canvasRect = canvas.GetComponent<RectTransform>();
                if (canvasRect != null)
                {
                    panelHeight = canvasRect.rect.height * 0.4f;
                }
            }
        }

        float contentHeight = Mathf.Max(180f, panelHeight);
        sheetContent.sizeDelta = new Vector2(sheetContent.sizeDelta.x, contentHeight);

        float noteWidth = Mathf.Clamp(contentHeight * 0.12f, 22f, 44f);
        float noteHeight = noteWidth;
        float verticalPadding = Mathf.Max(22f, noteHeight * 1.2f);
        float topY = -verticalPadding;
        float bottomY = -(contentHeight - verticalPadding);
        bool hasStaffReference = TryGetStaffReference(out var a3Y, out var diatonicStepY);

        int minMidi = 127;
        int maxMidi = 0;
        for (int i = 0; i < noteSequence.Count; i++)
        {
            int midi = noteSequence[i];
            if (midi < minMidi)
            {
                minMidi = midi;
            }

            if (midi > maxMidi)
            {
                maxMidi = midi;
            }
        }

        if (noteSequence.Count == 0)
        {
            minMidi = 60;
            maxMidi = 72;
        }

        float divisions = Mathf.Max(1f, musicXmlDivisions);
        float quartersPerMeasure = Mathf.Max(0.25f, musicXmlBeats * (4f / Mathf.Max(1f, musicXmlBeatType)));
        float visibleWidth = sheetPanel != null ? sheetPanel.rect.width : 0f;
        if (visibleWidth < 10f && sheetPanel != null)
        {
            var canvas = sheetPanel.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                var canvasRect = canvas.GetComponent<RectTransform>();
                if (canvasRect != null)
                {
                    visibleWidth = canvasRect.rect.width;
                }
            }
        }

        visibleWidth = Mathf.Max(600f, visibleWidth);
        float usableWidth = Mathf.Max(240f, visibleWidth - sheetLeftPadding - sheetRightPadding);
        float measureWidth = usableWidth / previewMeasuresPerScreen;
        float pixelsPerQuarter = measureWidth / quartersPerMeasure;
        float startX = sheetLeftPadding;

        sheetNoteTexts.Clear();
        noteXPositions.Clear();

        for (int i = sheetContent.childCount - 1; i >= 0; i--)
        {
            var child = sheetContent.GetChild(i);
            if (child == null)
            {
                continue;
            }

            if (!child.name.StartsWith("SheetNote"))
            {
                continue;
            }

            var suffix = child.name.Substring("SheetNote".Length);
            if (int.TryParse(suffix, out var index) && index >= noteSequence.Count)
            {
                Destroy(child.gameObject);
            }
        }

        var xByIndex = new Dictionary<int, float>();
        var noteRectsByIndex = new Dictionary<int, RectTransform>();
        if (onsetGroups.Count > 0)
        {
            for (int groupIndex = 0; groupIndex < onsetGroups.Count; groupIndex++)
            {
                var group = onsetGroups[groupIndex];
                if (group == null || group.Count == 0)
                {
                    continue;
                }

                int firstIndex = group[0];
                if (firstIndex < 0 || firstIndex >= noteSequence.Count)
                {
                    continue;
                }

                float onsetUnits = firstIndex < noteOnsetUnits.Count ? noteOnsetUnits[firstIndex] : firstIndex * 4f;
                if (firstIndex < noteOnsetTicks.Count)
                {
                    onsetUnits = noteOnsetTicks[firstIndex];
                }
                float groupX = startX + (onsetUnits / divisions) * pixelsPerQuarter;
                for (int i = 0; i < group.Count; i++)
                {
                    int noteIndex = group[i];
                    if (noteIndex >= 0 && noteIndex < noteSequence.Count)
                    {
                        xByIndex[noteIndex] = groupX;
                    }
                }
            }
        }

        for (int i = 0; i < noteSequence.Count; i++)
        {
            int midiNote = noteSequence[i];
            var existing = sheetContent.Find($"SheetNote{i}");
            Text text = null;

            if (existing != null)
            {
                text = existing.GetComponent<Text>();
            }

            if (text == null)
            {
                var noteObj = new GameObject($"SheetNote{i}", typeof(RectTransform), typeof(Text));
                noteObj.transform.SetParent(sheetContent, false);
                DisableAutoLayoutForManualPositioning(noteObj.GetComponent<RectTransform>());
                text = noteObj.GetComponent<Text>();
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize = Mathf.RoundToInt(Mathf.Clamp(noteHeight * 0.85f, 18f, 40f));
                text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
                text.maskable = true;
                text.fontStyle = FontStyle.Bold;

                var outline = noteObj.GetComponent<Outline>();
                if (outline == null)
                {
                    outline = noteObj.AddComponent<Outline>();
                }
                outline.effectColor = new Color(1f, 1f, 1f, 0.85f);
                outline.effectDistance = new Vector2(1f, -1f);
            }
            else
            {
                text.maskable = true;
            }

            var noteRect = text.GetComponent<RectTransform>();
            DisableAutoLayoutForManualPositioning(noteRect);
            noteRect.sizeDelta = new Vector2(noteWidth, noteHeight);
            noteRect.anchorMin = new Vector2(0, 1);
            noteRect.anchorMax = new Vector2(0, 1);
            noteRect.pivot = new Vector2(0.5f, 0.5f);
            if (!xByIndex.TryGetValue(i, out var x))
            {
                float onsetUnits = i < noteOnsetUnits.Count ? noteOnsetUnits[i] : i * 4f;
                if (i < noteOnsetTicks.Count)
                {
                    onsetUnits = noteOnsetTicks[i];
                }
                x = startX + (onsetUnits / divisions) * pixelsPerQuarter;
                xByIndex[i] = x;
            }

            float y = hasStaffReference
                ? GetStaffYFromReference(midiNote, a3Y, diatonicStepY)
                : GetStaffYForMidi(midiNote, minMidi, maxMidi, topY, bottomY);
            x = Mathf.Round(x);
            y = Mathf.Round(y);
            noteRect.anchoredPosition = new Vector2(x, y);
            noteXPositions.Add(x);
            noteRectsByIndex[i] = noteRect;

            text.text = "●";
            text.color = noteDefaultColor;
            sheetNoteTexts.Add(text);

            ConfigureLedgerLine(noteRect, midiNote);
        }

        // Final pass: force every note in the same onset group to share exactly the same X.
        for (int groupIndex = 0; groupIndex < onsetGroups.Count; groupIndex++)
        {
            var group = onsetGroups[groupIndex];
            if (group == null || group.Count <= 1)
            {
                continue;
            }

            int anchorIndex = group[0];
            if (!noteRectsByIndex.TryGetValue(anchorIndex, out var anchorRect))
            {
                continue;
            }

            float sharedX = anchorRect.anchoredPosition.x;
            for (int i = 0; i < group.Count; i++)
            {
                int noteIndex = group[i];
                if (!noteRectsByIndex.TryGetValue(noteIndex, out var rect))
                {
                    continue;
                }

                rect.anchoredPosition = new Vector2(Mathf.Round(sharedX), Mathf.Round(rect.anchoredPosition.y));
                if (noteIndex >= 0 && noteIndex < noteXPositions.Count)
                {
                    noteXPositions[noteIndex] = Mathf.Round(sharedX);
                }
            }
        }

        int measureCount = 4;
        if (noteOnsetUnits.Count > 0)
        {
            float maxUnits = 0f;
            for (int i = 0; i < noteOnsetUnits.Count; i++)
            {
                float dur = i < noteDurationUnits.Count ? noteDurationUnits[i] : 4f;
                maxUnits = Mathf.Max(maxUnits, noteOnsetUnits[i] + dur);
            }

            float totalQuarter = maxUnits / divisions;
            measureCount = Mathf.Max(1, Mathf.CeilToInt(totalQuarter / quartersPerMeasure));
            float width = startX + (measureCount * measureWidth) + sheetRightPadding;
            sheetContent.sizeDelta = new Vector2(Mathf.Max(visibleWidth + sheetRightPadding, width), contentHeight);
        }

        CreatePreviewMeasureBars(startX, measureWidth, measureCount, contentHeight);
    }

    private bool TryGetStaffReference(out float a3Y, out float diatonicStepY)
    {
        a3Y = 0f;
        diatonicStepY = 0f;

        if (sheetContent == null)
        {
            return false;
        }

        const int a3DiatonicIndex = 26;
        const int e4DiatonicIndex = 30;

        // Primary reference: A3 sits on BassStaffLine1, E4 sits on TrebleStaffLine5.
        if (TryGetStaffLineLocalY("BassStaffLine1", out var bass1Y)
            && TryGetStaffLineLocalY("TrebleStaffLine5", out var treble5Y))
        {
            float indexDelta = e4DiatonicIndex - a3DiatonicIndex;
            if (Mathf.Abs(indexDelta) > 0.001f)
            {
                a3Y = bass1Y;
                diatonicStepY = (treble5Y - bass1Y) / indexDelta;
                if (Mathf.Abs(diatonicStepY) >= 0.01f)
                {
                    return true;
                }
            }
        }

        if (!TryGetStaffLineLocalY("BassStaffLine1", out a3Y))
        {
            return false;
        }

        var halfSteps = new List<float>();
        if (TryGetStaffLineLocalY("BassStaffLine2", out var bass2Y))
        {
            halfSteps.Add((bass2Y - a3Y) * 0.5f);
        }

        if (TryGetStaffLineLocalY("BassStaffLine3", out var bass3Y))
        {
            halfSteps.Add((bass3Y - bass2Y) * 0.5f);
        }

        if (TryGetStaffLineLocalY("TrebleStaffLine4", out var treble4Y)
            && TryGetStaffLineLocalY("TrebleStaffLine5", out var treble5YFallback))
        {
            halfSteps.Add((treble4Y - treble5YFallback) * 0.5f);
        }

        if (halfSteps.Count == 0)
        {
            return false;
        }

        diatonicStepY = halfSteps.Average();
        if (Mathf.Abs(diatonicStepY) < 0.01f)
        {
            return false;
        }

        return true;
    }

    private bool TryGetStaffLineLocalY(string objectName, out float localY)
    {
        localY = 0f;
        var lineObject = GameObject.Find(objectName);
        if (lineObject == null)
        {
            return false;
        }

        var rect = lineObject.GetComponent<RectTransform>();
        if (rect == null || sheetContent == null)
        {
            return false;
        }

        var centerWorld = rect.TransformPoint(rect.rect.center);
        var localPoint = sheetContent.InverseTransformPoint(centerWorld);
        localY = localPoint.y;
        return true;
    }

    private float GetStaffYFromReference(int midi, float a3Y, float diatonicStepY)
    {
        const int a3DiatonicIndex = 26;
        int diatonic = GetDiatonicIndex(midi);
        int delta = diatonic - a3DiatonicIndex;
        return a3Y + (delta * diatonicStepY);
    }

    private float GetStaffYForMidi(int midi, int minMidi, int maxMidi, float topY, float bottomY)
    {
        if (maxMidi <= minMidi)
        {
            return (topY + bottomY) * 0.5f;
        }

        float t = Mathf.InverseLerp(minMidi, maxMidi, midi);
        return Mathf.Lerp(bottomY, topY, t);
    }

    private float GetStaffYForMidi(int midi)
    {
        int pitchClass = midi % 12;
        int octave = (midi / 12) - 1;
        float baseY;

        switch (pitchClass)
        {
            case 0:
            case 1:
                baseY = -140f; // C4
                break;
            case 2:
            case 3:
                baseY = -130f; // D4
                break;
            case 4:
                baseY = -120f; // E4
                break;
            case 5:
            case 6:
                baseY = -110f; // F4
                break;
            case 7:
            case 8:
                baseY = -100f; // G4
                break;
            case 9:
            case 10:
                baseY = -90f; // A4
                break;
            default:
                baseY = -80f; // B4
                break;
        }

        return baseY + (octave - 4) * 70f;
    }

    private int GetDiatonicIndex(int midi)
    {
        int octave = (midi / 12) - 1;
        int pitchClass = midi % 12;
        int stepInOctave;
        switch (pitchClass)
        {
            case 0:
            case 1:
                stepInOctave = 0; // C
                break;
            case 2:
            case 3:
                stepInOctave = 1; // D
                break;
            case 4:
                stepInOctave = 2; // E
                break;
            case 5:
            case 6:
                stepInOctave = 3; // F
                break;
            case 7:
            case 8:
                stepInOctave = 4; // G
                break;
            case 9:
            case 10:
                stepInOctave = 5; // A
                break;
            default:
                stepInOctave = 6; // B
                break;
        }

        return octave * 7 + stepInOctave;
    }

    private void ConfigureLedgerLine(RectTransform noteRect, int midiNote)
    {
        int diatonic = GetDiatonicIndex(midiNote);
        bool isTrebleSide = midiNote >= 60;
        int lowerLine = isTrebleSide ? 30 : 18;
        int upperLine = isTrebleSide ? 38 : 26;

        bool outside = diatonic < lowerLine || diatonic > upperLine;
        bool isLineNote = diatonic % 2 == 0;
        bool needsLedger = outside && isLineNote;

        var ledger = noteRect.Find("LedgerLine") as RectTransform;
        if (!needsLedger)
        {
            if (ledger != null)
            {
                ledger.gameObject.SetActive(false);
            }

            return;
        }

        if (ledger == null)
        {
            var ledgerObj = new GameObject("LedgerLine", typeof(RectTransform), typeof(Image));
            ledgerObj.transform.SetParent(noteRect, false);
            ledger = ledgerObj.GetComponent<RectTransform>();
            var img = ledgerObj.GetComponent<Image>();
            img.color = noteDefaultColor;
            img.raycastTarget = false;
        }

        ledger.gameObject.SetActive(true);
        ledger.anchorMin = new Vector2(0.5f, 0.5f);
        ledger.anchorMax = new Vector2(0.5f, 0.5f);
        ledger.pivot = new Vector2(0.5f, 0.5f);
        ledger.sizeDelta = new Vector2(24f, 3f);
        ledger.anchoredPosition = Vector2.zero;
    }

    private void DisableAutoLayoutForManualPositioning(RectTransform rect)
    {
        if (rect == null)
        {
            return;
        }

        var horizontal = rect.GetComponent<HorizontalLayoutGroup>();
        if (horizontal != null)
        {
            Destroy(horizontal);
        }

        var vertical = rect.GetComponent<VerticalLayoutGroup>();
        if (vertical != null)
        {
            Destroy(vertical);
        }

        var grid = rect.GetComponent<GridLayoutGroup>();
        if (grid != null)
        {
            Destroy(grid);
        }

        var fitter = rect.GetComponent<ContentSizeFitter>();
        if (fitter != null)
        {
            Destroy(fitter);
        }

        var aspect = rect.GetComponent<AspectRatioFitter>();
        if (aspect != null)
        {
            Destroy(aspect);
        }
    }

    private void CreatePreviewMeasureBars(float startX, float measureWidth, int measureCount, float contentHeight)
    {
        var barsRect = sheetContent.Find("MeasureBars") as RectTransform;
        if (barsRect == null)
        {
            var bars = new GameObject("MeasureBars", typeof(RectTransform));
            bars.transform.SetParent(sheetContent, false);
            barsRect = bars.GetComponent<RectTransform>();
        }

        barsRect.anchorMin = new Vector2(0, 1);
        barsRect.anchorMax = new Vector2(0, 1);
        barsRect.pivot = new Vector2(0, 1);
        barsRect.anchoredPosition = Vector2.zero;
        barsRect.sizeDelta = sheetContent.sizeDelta;

        for (int i = barsRect.childCount - 1; i >= 0; i--)
        {
            Destroy(barsRect.GetChild(i).gameObject);
        }

        int totalBars = Mathf.Max(1, measureCount);
        for (int i = 1; i <= totalBars; i++)
        {
            var x = startX + (i * measureWidth);
            var bar = new GameObject($"MeasureBar{i}", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(barsRect, false);
            var rect = bar.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(3f, measureBarFixedHeight);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(Mathf.Round(x), measureBarFixedY);
            var image = bar.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.65f);
        }
    }

    private void CreateOrUpdateTimingGuideLine()
    {
        if (sheetPanel == null)
        {
            return;
        }

        var lineTransform = sheetPanel.Find("TimingGuideLine");
        if (lineTransform == null)
        {
            var lineObj = new GameObject("TimingGuideLine", typeof(RectTransform), typeof(Image));
            lineObj.transform.SetParent(sheetPanel, false);
            timingLineRect = lineObj.GetComponent<RectTransform>();
        }
        else
        {
            timingLineRect = lineTransform as RectTransform;
        }

        if (timingLineRect == null)
        {
            return;
        }

        timingLineRect.SetAsLastSibling();
        timingLineRect.anchorMin = new Vector2(0f, 1f);
        timingLineRect.anchorMax = new Vector2(0f, 1f);
        timingLineRect.pivot = new Vector2(0.5f, 0.5f);
        timingLineRect.sizeDelta = new Vector2(4f, timingLineHeight);
        timingLineRect.anchoredPosition = new Vector2(timingLineOffsetX, timingLineY);

        var image = timingLineRect.GetComponent<Image>();
        if (image != null)
        {
            image.color = timingLineColor;
            image.raycastTarget = false;
        }
    }

    private float GetTimingLineXInContentSpace()
    {
        if (sheetContent == null)
        {
            return 0f;
        }

        if (timingLineRect == null)
        {
            CreateOrUpdateTimingGuideLine();
        }

        if (timingLineRect == null)
        {
            return timingLineOffsetX - sheetContent.anchoredPosition.x;
        }

        var world = timingLineRect.TransformPoint(timingLineRect.rect.center);
        var local = sheetContent.InverseTransformPoint(world);
        return local.x;
    }

    private void UpdateAutoScrollProgressByTimingLine()
    {
        if (onsetGroups.Count == 0 || noteXPositions.Count == 0)
        {
            return;
        }

        float timingX = GetTimingLineXInContentSpace();
        int firstNotPassed = onsetGroups.Count;

        for (int i = 0; i < onsetGroups.Count; i++)
        {
            var group = onsetGroups[i];
            if (group == null || group.Count == 0)
            {
                continue;
            }

            int index = group[0];
            if (index < 0 || index >= noteXPositions.Count)
            {
                continue;
            }

            float groupX = noteXPositions[index];
            if (groupX <= timingX)
            {
                MarkGroupAsCompleted(i);
            }
            else
            {
                firstNotPassed = i;
                break;
            }
        }

        if (firstNotPassed != currentGroupIndex)
        {
            currentGroupIndex = firstNotPassed;
            playedInCurrentGroup.Clear();
            if (currentGroupIndex < onsetGroups.Count)
            {
                currentNoteIndex = onsetGroups[currentGroupIndex][0];
            }

            UpdateNextNote();
        }
    }

    private void MarkCurrentGroupNoteAsCompleted(int midiNote)
    {
        if (currentGroupIndex < 0 || currentGroupIndex >= onsetGroups.Count)
        {
            return;
        }

        var group = onsetGroups[currentGroupIndex];
        for (int i = 0; i < group.Count; i++)
        {
            int idx = group[i];
            if (idx >= 0 && idx < noteSequence.Count && noteSequence[idx] == midiNote)
            {
                completedNoteIndices.Add(idx);
            }
        }

    }

    private void MarkGroupAsCompleted(int groupIndex)
    {
        if (groupIndex < 0 || groupIndex >= onsetGroups.Count)
        {
            return;
        }

        if (!completedGroupIndices.Add(groupIndex))
        {
            return;
        }

        var group = onsetGroups[groupIndex];
        for (int i = 0; i < group.Count; i++)
        {
            int idx = group[i];
            if (idx < 0 || idx >= noteSequence.Count)
            {
                continue;
            }

            completedNoteIndices.Add(idx);
        }

        HighlightSheetNotes();
    }

    private void UpdateNextNote()
    {
        if (nextNoteText == null)
        {
            return;
        }

        if (currentGroupIndex >= onsetGroups.Count)
        {
            nextNoteText.text = "Finished";
            HighlightSheetNotes();
            if (keyboardUI != null)
            {
                keyboardUI.ClearNextNote();
            }

            return;
        }

        var group = onsetGroups[currentGroupIndex];
        var currentMidiNotes = new List<int>();
        var currentNoteNames = new List<string>();
        var seen = new HashSet<int>();
        for (int i = 0; i < group.Count; i++)
        {
            int midi = noteSequence[group[i]];
            if (seen.Add(midi))
            {
                currentMidiNotes.Add(midi);
                currentNoteNames.Add(MidiNoteName(midi));
            }
        }

        if (keyboardUI != null)
        {
            keyboardUI.SetNextNotes(currentMidiNotes);
        }

        string modeLabel = playbackMode == PlaybackMode.AutoScroll ? "Auto" : "Guide";
        nextNoteText.text = $"[{modeLabel}] Next notes: {string.Join(", ", currentNoteNames)}";
        HighlightSheetNotes();
    }

    private void HighlightSheetNotes()
    {
        HashSet<int> currentGroupSet = null;
        if (currentGroupIndex < onsetGroups.Count)
        {
            currentGroupSet = new HashSet<int>(onsetGroups[currentGroupIndex]);
        }

        for (int i = 0; i < sheetNoteTexts.Count; i++)
        {
            bool completed = completedNoteIndices.Contains(i);
            bool active = currentGroupSet != null && currentGroupSet.Contains(i);
            if (completed)
            {
                sheetNoteTexts[i].color = noteCompletedColor;
            }
            else
            {
                sheetNoteTexts[i].color = active ? noteActiveColor : noteDefaultColor;
            }
        }
    }

    private void ScrollSheetIfNeeded()
    {
        if (sheetContent == null)
        {
            return;
        }

        if (currentGroupIndex < onsetGroups.Count)
        {
            int focusNoteIndex = onsetGroups[currentGroupIndex][0];
            if (focusNoteIndex < 0 || focusNoteIndex >= noteXPositions.Count)
            {
                return;
            }

            float focusX = 360f;
            targetContentX = focusX - noteXPositions[focusNoteIndex];
            if (targetContentX > 0f)
            {
                targetContentX = 0f;
            }

            sheetContent.anchoredPosition = new Vector2(targetContentX, sheetContent.anchoredPosition.y);
        }
    }

    private string MidiNoteName(int midi)
    {
        string[] names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        int octave = midi / 12 - 1;
        string name = names[midi % 12];
        return $"{name}{octave}";
    }
}
