#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class SceneCreator
{
    [MenuItem("Tools/Create Piano Scenes")]
    public static void CreatePianoScenes()
    {
        string sceneFolder = "Assets/Scenes";
        if (!AssetDatabase.IsValidFolder(sceneFolder))
        {
            AssetDatabase.CreateFolder("Assets", "Scenes");
        }

        CreateTopScene(sceneFolder + "/TopScene.unity");
        CreateSongSelectScene(sceneFolder + "/SongSelectScene.unity");
        CreateScoreScene(sceneFolder + "/ScoreScene.unity");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Scene Creator", "TopScene, SongSelectScene, and ScoreScene were created.", "OK");
    }

        [MenuItem("Tools/Setup Quick Android Test (ScoreScene First)")]
        public static void SetupQuickAndroidTest()
        {
            const string sceneFolder = "Assets/Scenes";
            var scenes = new List<EditorBuildSettingsScene>();

            // ScoreScene を最初にすることで Android 起動時に直接楽譜画面を表示
            foreach (var path in new[]
            {
                sceneFolder + "/ScoreScene.unity",
                sceneFolder + "/TopScene.unity",
                sceneFolder + "/SongSelectScene.unity",
            })
            {
                if (System.IO.File.Exists(path) || AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();

            // ScoreScene が SongSelection をスキップして直接開いたときのタイトルを設定
            PlayerPrefs.SetString("SelectedSongTitle", "Under Construction");
            PlayerPrefs.Save();

            EditorUtility.DisplayDialog(
                "Quick Android Test",
                "Build Settings を更新しました。\nScene 0 = ScoreScene（起動直後に楽譜画面）\nSelectedSongTitle = \"Under Construction\" をプリセット済み。",
                "OK");
        }

        [MenuItem("Tools/Restore Normal Scene Order")]
        public static void RestoreNormalSceneOrder()
        {
            const string sceneFolder = "Assets/Scenes";
            var scenes = new List<EditorBuildSettingsScene>();

            foreach (var path in new[]
            {
                sceneFolder + "/TopScene.unity",
                sceneFolder + "/SongSelectScene.unity",
                sceneFolder + "/ScoreScene.unity",
            })
            {
                if (System.IO.File.Exists(path) || AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            EditorUtility.DisplayDialog(
                "Scene Order Restored",
                "通常順 (Top → SongSelect → Score) に戻しました。",
                "OK");
        }

    private static void CreateTopScene(string path)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        InitializeCommonUI(scene);

        var navigator = CreateNavigatorObject();

        CreateText("Title", "Piano App", new Vector2(0, 150), 48, TextAnchor.MiddleCenter);
        CreateButton("StartButton", "Song Select", new Vector2(0, 30), () => navigator.GetComponent<SceneNavigator>().LoadSongSelectScene());
        CreateButton("QuitButton", "Quit", new Vector2(0, -60), () => navigator.GetComponent<SceneNavigator>().QuitApplication());

        EditorSceneManager.SaveScene(scene, path);
    }

    private static void CreateSongSelectScene(string path)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        InitializeCommonUI(scene);

        var navigator = CreateNavigatorObject();
        var selection = new GameObject("SongSelection", typeof(RectTransform), typeof(SongSelection));
        selection.transform.SetParent(GetCanvas().transform, false);

        var titleText = CreateText("Title", "Select a Song", new Vector2(0, 160), 36, TextAnchor.MiddleCenter);
        var descriptionText = CreateText("Description", "Choose a song and then open the score.", new Vector2(0, 120), 20, TextAnchor.MiddleCenter);
        var songSelection = selection.GetComponent<SongSelection>();
        songSelection.titleText = titleText.GetComponent<Text>();
        songSelection.descriptionText = descriptionText.GetComponent<Text>();

        CreateButton("Song1Button", "Under Construction", new Vector2(0, 40), () => songSelection.SelectSong("Under Construction", "Intro/Verse/Chorus guitar arrangement."));
        CreateButton("Song2Button", "Sample Song 2", new Vector2(0, -20), () => songSelection.SelectSong("Sample Song 2", "Another test song."));
        CreateButton("ScoreButton", "Open Score", new Vector2(0, -100), () => navigator.GetComponent<SceneNavigator>().LoadScoreScene());
        CreateButton("BackButton", "Back", new Vector2(0, -160), () => navigator.GetComponent<SceneNavigator>().LoadTopScene());

        EditorSceneManager.SaveScene(scene, path);
    }

    private static void CreateScoreScene(string path)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        InitializeCommonUI(scene);

        var navigator = CreateNavigatorObject();
        var scoreScreen = new GameObject("ScoreScreen", typeof(RectTransform), typeof(ScoreScreen));
        scoreScreen.transform.SetParent(GetCanvas().transform, false);

        var titleText = CreateText("ScoreTitle", "Score", new Vector2(0, 520), 34, TextAnchor.MiddleCenter);
        scoreScreen.GetComponent<ScoreScreen>().songTitleText = titleText.GetComponent<Text>();

        var sheetPanel = CreatePanel("SheetPanel", new Vector2(0, 220), new Vector2(1820, 320), new Color(0.96f, 0.96f, 0.96f));
        CreateStaff(sheetPanel.transform);
        CreateSheetPreviewNotes(sheetPanel.transform);

        var keyboardPanel = CreatePanel("KeyboardPanel", new Vector2(0, -260), new Vector2(1820, 320), new Color(0.9f, 0.9f, 0.9f));
        var keyboardUIObj = new GameObject("PianoKeyboard", typeof(RectTransform), typeof(PianoKeyboardUI), typeof(AudioSource));
        keyboardUIObj.transform.SetParent(keyboardPanel.transform, false);
        var keyboardRect = keyboardUIObj.GetComponent<RectTransform>();
        keyboardRect.anchorMin = new Vector2(0, 0);
        keyboardRect.anchorMax = new Vector2(1, 1);
        keyboardRect.sizeDelta = Vector2.zero;

        var keyboardUI = keyboardUIObj.GetComponent<PianoKeyboardUI>();
        keyboardUI.audioSource = keyboardUIObj.GetComponent<AudioSource>();
        keyboardUI.lowestMidiNote = 36;
        keyboardUI.maxVolume = 1f;
        keyboardUI.autoReleaseTime = 0.15f;
        keyboardUI.keys = new List<PianoKey>();
        CreatePianoKeyboard(keyboardUI);

        var speedLabel = CreateText("SpeedLabel", "Speed: 260", new Vector2(-820, 520), 20, TextAnchor.UpperLeft);
        var speedFieldObj = new GameObject("SpeedInput", typeof(RectTransform), typeof(InputField), typeof(Image));
        speedFieldObj.transform.SetParent(GetCanvas().transform, false);
        var speedFieldRect = speedFieldObj.GetComponent<RectTransform>();
        speedFieldRect.sizeDelta = new Vector2(160, 40);
        speedFieldRect.anchorMin = new Vector2(0, 1);
        speedFieldRect.anchorMax = new Vector2(0, 1);
        speedFieldRect.pivot = new Vector2(0, 1);
        speedFieldRect.anchoredPosition = new Vector2(-820, 470);
        speedFieldObj.GetComponent<Image>().color = Color.white;
        var speedField = speedFieldObj.GetComponent<InputField>();
        var speedPlaceholder = CreateText("SpeedPlaceholder", "260", Vector2.zero, 18, TextAnchor.MiddleCenter, speedFieldObj.transform).GetComponent<Text>();
        speedPlaceholder.color = new Color(0.5f, 0.5f, 0.5f);
        var speedText = CreateText("SpeedText", "260", Vector2.zero, 18, TextAnchor.MiddleCenter, speedFieldObj.transform).GetComponent<Text>();
        speedField.textComponent = speedText;
        speedField.placeholder = speedPlaceholder;

        scoreScreen.GetComponent<ScoreScreen>().nextNoteText = CreateText("NextNote", "Next note: -", new Vector2(0, -120), 22, TextAnchor.MiddleCenter, keyboardPanel.transform).GetComponent<Text>();
        scoreScreen.GetComponent<ScoreScreen>().sheetPanel = sheetPanel.GetComponent<RectTransform>();
        scoreScreen.GetComponent<ScoreScreen>().keyboardUI = keyboardUI;
        scoreScreen.GetComponent<ScoreScreen>().speedInputField = speedField;
        scoreScreen.GetComponent<ScoreScreen>().speedValueText = speedLabel.GetComponent<Text>();

        CreateButton("AdvanceButton", "Advance", new Vector2(740, -180), () => scoreScreen.GetComponent<ScoreScreen>().AdvanceNote());
        CreateButton("PlayPauseButton", "Scroll Preview", new Vector2(740, -60), null);
        CreateButton("StopButton", "Stop", new Vector2(740, -300), () => scoreScreen.GetComponent<ScoreScreen>().ResetPlayback());

        var backButton = CreateButton("BackButton", "Back", new Vector2(0, 0), () => navigator.GetComponent<SceneNavigator>().LoadSongSelectScene());
        var backRect = backButton.GetComponent<RectTransform>();
        backRect.anchorMin = new Vector2(1, 1);
        backRect.anchorMax = new Vector2(1, 1);
        backRect.pivot = new Vector2(1, 1);
        backRect.anchoredPosition = new Vector2(-30, -30);
        backRect.sizeDelta = new Vector2(180, 80);

        EditorSceneManager.SaveScene(scene, path);
    }

    private static void CreateStaff(Transform parent)
    {
        float[] trebleYs = { 120f, 100f, 80f, 60f, 40f };
        float[] bassYs = { 0f, -20f, -40f, -60f, -80f };

        for (int i = 0; i < trebleYs.Length; i++)
        {
            var line = new GameObject($"TrebleStaffLine{i + 1}", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(parent, false);
            var rect = line.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1700, 3);
            rect.anchoredPosition = new Vector2(0, trebleYs[i]);
            var image = line.GetComponent<Image>();
            image.color = Color.black;
        }

        for (int i = 0; i < bassYs.Length; i++)
        {
            var line = new GameObject($"BassStaffLine{i + 1}", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(parent, false);
            var rect = line.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(1700, 3);
            rect.anchoredPosition = new Vector2(0, bassYs[i]);
            var image = line.GetComponent<Image>();
            image.color = Color.black;
        }
    }

    private static void CreateSheetPreviewNotes(Transform parent)
    {
        const int notesPerLine = 16;
        float noteWidth = 36f;
        float noteHeight = 36f;
        float spacing = 18f;
        float startX = 140f;

        var contentObj = new GameObject("SheetContent", typeof(RectTransform));
        contentObj.transform.SetParent(parent, false);
        var contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(0, 1);
        contentRect.pivot = new Vector2(0, 1);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(3600, 260);

        var noteSequence = new List<int>
        {
            60, 62, 64, 65, 67, 69, 71, 72,
            71, 69, 67, 65, 64, 62, 60, 62,
            64, 65, 67, 69, 71, 72, 71, 69,
            67, 65, 64, 62, 60, 62, 64, 65
        };

        for (int i = 0; i < noteSequence.Count; i++)
        {
            var noteObj = new GameObject($"SheetNote{i}", typeof(RectTransform), typeof(Text));
            noteObj.transform.SetParent(contentRect, false);

            var rect = noteObj.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(noteWidth, noteHeight);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);

            float x = startX + (i % notesPerLine) * (noteWidth + spacing);
            float y = GetStaffYForMidi(noteSequence[i]);
            rect.anchoredPosition = new Vector2(x, y);

            var text = noteObj.GetComponent<Text>();
            text.text = "●";
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 32;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.06f, 0.06f, 0.06f, 1f);
            text.raycastTarget = false;

            var outline = noteObj.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.85f);
            outline.effectDistance = new Vector2(1f, -1f);

            CreateLedgerLineIfNeeded(rect, noteSequence[i]);
        }

        var barsObj = new GameObject("MeasureBars", typeof(RectTransform));
        barsObj.transform.SetParent(contentRect, false);
        var barsRect = barsObj.GetComponent<RectTransform>();
        barsRect.anchorMin = new Vector2(0, 1);
        barsRect.anchorMax = new Vector2(0, 1);
        barsRect.pivot = new Vector2(0, 1);
        barsRect.anchoredPosition = Vector2.zero;
        barsRect.sizeDelta = new Vector2(3600, 260);

        var measureXs = new float[] { 260f, 700f, 1140f, 1580f };
        for (int i = 0; i < measureXs.Length; i++)
        {
            var x = measureXs[i];
            var bar = new GameObject($"MeasureBar{i + 1}", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(barsRect, false);
            var rect = bar.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(3, 200);
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -140);
            bar.GetComponent<Image>().color = Color.black;
        }
    }

    private static float GetStaffYForMidi(int midi)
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

    private static int GetDiatonicIndex(int midi)
    {
        int octave = (midi / 12) - 1;
        int pitchClass = midi % 12;
        int stepInOctave;
        switch (pitchClass)
        {
            case 0:
            case 1:
                stepInOctave = 0;
                break;
            case 2:
            case 3:
                stepInOctave = 1;
                break;
            case 4:
                stepInOctave = 2;
                break;
            case 5:
            case 6:
                stepInOctave = 3;
                break;
            case 7:
            case 8:
                stepInOctave = 4;
                break;
            case 9:
            case 10:
                stepInOctave = 5;
                break;
            default:
                stepInOctave = 6;
                break;
        }

        return octave * 7 + stepInOctave;
    }

    private static void CreateLedgerLineIfNeeded(RectTransform noteRect, int midiNote)
    {
        int diatonic = GetDiatonicIndex(midiNote);
        bool isTrebleSide = midiNote >= 60;
        int lowerLine = isTrebleSide ? 30 : 18;
        int upperLine = isTrebleSide ? 38 : 26;
        bool outside = diatonic < lowerLine || diatonic > upperLine;
        bool isLineNote = diatonic % 2 == 0;
        if (!outside || !isLineNote)
        {
            return;
        }

        var ledger = new GameObject("LedgerLine", typeof(RectTransform), typeof(Image));
        ledger.transform.SetParent(noteRect, false);
        var rect = ledger.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(24f, 3f);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        var image = ledger.GetComponent<Image>();
        image.color = Color.black;
    }

    private static Image CreateKeyImage(string name, Vector2 anchoredPosition, Vector2 size, Color color, Transform parent)
    {
        var keyObj = new GameObject(name, typeof(RectTransform), typeof(Image));
        keyObj.transform.SetParent(parent, false);
        var rect = keyObj.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;
        var image = keyObj.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Canvas GetCanvas()
    {
        return UnityEngine.Object.FindAnyObjectByType<Canvas>();
    }

    private static void InitializeCommonUI(Scene scene)
    {
        var cameraObj = new GameObject("Main Camera", typeof(Camera));
        var camera = cameraObj.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.Color;
        camera.backgroundColor = Color.grey;
        camera.orthographic = false;
        camera.tag = "MainCamera";

        var canvasObj = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasObj.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        var scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasObj.AddComponent<CanvasGroup>();

        var eventSystemObj = new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem));
        var inputSystemType = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (inputSystemType != null)
        {
            eventSystemObj.AddComponent(inputSystemType);
        }
        else
        {
            eventSystemObj.AddComponent(typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }
    }

    private static GameObject CreateNavigatorObject()
    {
        var navigatorObj = new GameObject("SceneNavigator", typeof(SceneNavigator));
        navigatorObj.transform.SetParent(GetCanvas().transform, false);
        return navigatorObj;
    }

    private static GameObject CreateText(string name, string content, Vector2 anchoredPosition, int fontSize, TextAnchor alignment, Transform parent = null)
    {
        var parentTransform = parent ?? GetCanvas().transform;
        var textObj = new GameObject(name, typeof(RectTransform), typeof(Text));
        textObj.transform.SetParent(parentTransform, false);
        var rect = textObj.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(900, 120);
        rect.anchoredPosition = anchoredPosition;

        var text = textObj.GetComponent<Text>();
        text.text = content;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.color = Color.black;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;

        return textObj;
    }

    private static GameObject CreatePanel(string name, Vector2 anchoredPosition, Vector2 size, Color color)
    {
        var panelObj = new GameObject(name, typeof(RectTransform), typeof(Image));
        panelObj.transform.SetParent(GetCanvas().transform, false);
        var rect = panelObj.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        var image = panelObj.GetComponent<Image>();
        image.color = color;
        return panelObj;
    }

    private static GameObject CreateButton(string name, string label, Vector2 anchoredPosition, Action onClick)
    {
        var buttonObj = new GameObject(name, typeof(RectTransform), typeof(Button), typeof(Image));
        buttonObj.transform.SetParent(GetCanvas().transform, false);
        var rect = buttonObj.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(420, 110);
        rect.anchoredPosition = anchoredPosition;

        var image = buttonObj.GetComponent<Image>();
        image.color = new Color(0.24f, 0.58f, 0.85f);

        var button = buttonObj.GetComponent<Button>();
        button.onClick.AddListener(() => onClick?.Invoke());

        var textObj = new GameObject(name + "Text", typeof(RectTransform), typeof(Text));
        textObj.transform.SetParent(buttonObj.transform, false);
        var textRect = textObj.GetComponent<RectTransform>();
        textRect.sizeDelta = rect.sizeDelta;
        textRect.anchoredPosition = Vector2.zero;

        var text = textObj.GetComponent<Text>();
        text.text = label;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 26;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;

        return buttonObj;
    }

    private static void CreatePianoKeyboard(PianoKeyboardUI keyboardUI)
    {
        var parent = keyboardUI.transform;
        const float whiteKeyWidth = 28f;
        const float whiteKeyHeight = 260f;
        const float blackKeyWidth = 16f;
        const float blackKeyHeight = 160f;
        const int lowestMidiNote = 36;
        const int highestMidiNote = 96;

        int whiteCount = 0;
        float startX = -((36 * whiteKeyWidth) / 2f) + whiteKeyWidth / 2f;

        for (int midi = lowestMidiNote; midi <= highestMidiNote; midi++)
        {
            int semitone = midi % 12;
            bool isBlack = semitone == 1 || semitone == 3 || semitone == 6 || semitone == 8 || semitone == 10;
            if (!isBlack)
            {
                float x = startX + whiteCount * whiteKeyWidth;
                var keyImage = CreateKeyImage($"WhiteKey{midi}", new Vector2(x, -40), new Vector2(whiteKeyWidth, whiteKeyHeight), Color.white, parent, () => keyboardUI.OnKeyClick(midi));
                keyboardUI.keys.Add(new PianoKey { midiNote = midi, keyImage = keyImage });
                whiteCount++;
            }
        }

        whiteCount = 0;
        for (int midi = lowestMidiNote; midi <= highestMidiNote; midi++)
        {
            int semitone = midi % 12;
            bool isBlack = semitone == 1 || semitone == 3 || semitone == 6 || semitone == 8 || semitone == 10;
            if (!isBlack)
            {
                whiteCount++;
            }
            else
            {
                float x = startX + (whiteCount - 1) * whiteKeyWidth + (whiteKeyWidth * 0.7f);
                var keyImage = CreateKeyImage($"BlackKey{midi}", new Vector2(x, 30), new Vector2(blackKeyWidth, blackKeyHeight), Color.black, parent, () => keyboardUI.OnKeyClick(midi));
                keyboardUI.keys.Add(new PianoKey { midiNote = midi, keyImage = keyImage });
            }
        }
    }

    private static Image CreateKeyImage(string name, Vector2 anchoredPosition, Vector2 size, Color color, Transform parent, Action onClick)
    {
        var keyObj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        keyObj.transform.SetParent(parent, false);
        var rect = keyObj.GetComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        var image = keyObj.GetComponent<Image>();
        image.color = color;

        var button = keyObj.GetComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => onClick?.Invoke());

        return image;
    }
}
#endif