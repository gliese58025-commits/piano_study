using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class SongSelection : MonoBehaviour
{
    [Tooltip("曲タイトルを表示するテキスト")] 
    public Text titleText;

    [Tooltip("選択された曲の説明テキスト")] 
    public Text descriptionText;

    [Tooltip("動的に曲ボタンを生成する親。未設定なら実行時に ScrollView を自動生成します。")]
    public RectTransform songListContent;

    [Tooltip("動的生成時に見た目を流用するテンプレートボタン。未設定なら Song1Button を探します。")]
    public Button songButtonTemplate;

    [Tooltip("曲ボタンの高さ")]
    public float buttonHeight = 86f;

    private readonly List<Button> generatedButtons = new List<Button>();

    private void Start()
    {
        BuildDynamicSongButtons();
    }

    public void SelectSong(string title, string description)
    {
        if (titleText != null)
        {
            titleText.text = title;
        }
        if (descriptionText != null)
        {
            descriptionText.text = description;
        }
        PlayerPrefs.SetString("SelectedSongTitle", title);
        PlayerPrefs.SetString("SelectedSongDescription", description);
    }

    private void BuildDynamicSongButtons()
    {
        var songs = CollectMusicXmlResources();
        if (songs.Count == 0)
        {
            if (descriptionText != null)
            {
                descriptionText.text = "Resources 内に score-partwise 形式の曲データが見つかりません。";
            }

            return;
        }

        EnsureSongListContainer();
        if (songListContent == null)
        {
            return;
        }

        for (int i = songListContent.childCount - 1; i >= 0; i--)
        {
            var child = songListContent.GetChild(i);
            if (child != null && child.name.StartsWith("DynamicSongButton_"))
            {
                Destroy(child.gameObject);
            }
        }

        generatedButtons.Clear();
        for (int i = 0; i < songs.Count; i++)
        {
            var song = songs[i];
            var button = CreateSongButton(song, i);
            if (button != null)
            {
                generatedButtons.Add(button);
            }
        }

        if (songs.Count > 0)
        {
            SelectSongResource(songs[0].displayName, songs[0].resourceName);
        }
    }

    private List<(string displayName, string resourceName)> CollectMusicXmlResources()
    {
        var allTextAssets = Resources.LoadAll<TextAsset>("");
        var songs = new List<(string displayName, string resourceName)>();
        var usedNames = new HashSet<string>();

        for (int i = 0; i < allTextAssets.Length; i++)
        {
            var asset = allTextAssets[i];
            if (asset == null || string.IsNullOrEmpty(asset.text))
            {
                continue;
            }

            string text = asset.text;
            if (!text.Contains("<score-partwise"))
            {
                continue;
            }

            string resourceName = asset.name;
            if (usedNames.Contains(resourceName))
            {
                continue;
            }

            usedNames.Add(resourceName);
            songs.Add((resourceName, resourceName));
        }

        songs.Sort((a, b) => string.CompareOrdinal(a.displayName, b.displayName));
        return songs;
    }

    private void EnsureSongListContainer()
    {
        if (songButtonTemplate == null)
        {
            var fallbackTemplateObj = GameObject.Find("Song1Button");
            if (fallbackTemplateObj != null)
            {
                songButtonTemplate = fallbackTemplateObj.GetComponent<Button>();
            }
        }

        if (songListContent != null)
        {
            ConfigureContentLayout(songListContent);
            return;
        }

        var canvas = FindAnyObjectByType<Canvas>();
        if (canvas == null)
        {
            return;
        }

        if (songButtonTemplate != null)
        {
            songButtonTemplate.gameObject.SetActive(false);
            var oldSong2 = GameObject.Find("Song2Button");
            if (oldSong2 != null)
            {
                oldSong2.SetActive(false);
            }
        }

        var root = new GameObject("SongScrollRoot", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
        root.transform.SetParent(canvas.transform, false);
        var rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = new Vector2(0.5f, 0.5f);
        rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.sizeDelta = new Vector2(560f, 380f);
        rootRect.anchoredPosition = new Vector2(0f, 30f);

        var rootImage = root.GetComponent<Image>();
        rootImage.color = new Color(0f, 0f, 0f, 0.18f);
        var rootMask = root.GetComponent<Mask>();
        rootMask.showMaskGraphic = false;

        var contentObj = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentObj.transform.SetParent(root.transform, false);
        songListContent = contentObj.GetComponent<RectTransform>();
        songListContent.anchorMin = new Vector2(0f, 1f);
        songListContent.anchorMax = new Vector2(1f, 1f);
        songListContent.pivot = new Vector2(0.5f, 1f);
        songListContent.anchoredPosition = new Vector2(0f, 0f);
        songListContent.sizeDelta = new Vector2(0f, 0f);

        ConfigureContentLayout(songListContent);

        var scrollRect = root.GetComponent<ScrollRect>();
        scrollRect.viewport = rootRect;
        scrollRect.content = songListContent;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 24f;
    }

    private void ConfigureContentLayout(RectTransform content)
    {
        var layout = content.GetComponent<VerticalLayoutGroup>();
        if (layout == null)
        {
            layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        }

        layout.spacing = 12f;
        layout.padding = new RectOffset(14, 14, 14, 14);
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var fitter = content.GetComponent<ContentSizeFitter>();
        if (fitter == null)
        {
            fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        }

        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    private Button CreateSongButton((string displayName, string resourceName) song, int index)
    {
        Button button;
        if (songButtonTemplate != null)
        {
            var templateRect = songButtonTemplate.GetComponent<RectTransform>();
            var clone = Instantiate(songButtonTemplate.gameObject, songListContent, false);
            clone.name = $"DynamicSongButton_{song.displayName}";
            clone.SetActive(true);
            button = clone.GetComponent<Button>();

            var cloneRect = clone.GetComponent<RectTransform>();
            cloneRect.anchorMin = new Vector2(0f, 1f);
            cloneRect.anchorMax = new Vector2(1f, 1f);
            cloneRect.pivot = new Vector2(0.5f, 0.5f);
            cloneRect.sizeDelta = new Vector2(0f, buttonHeight);
            if (templateRect != null)
            {
                cloneRect.localScale = templateRect.localScale;
            }
        }
        else
        {
            var buttonObj = new GameObject($"DynamicSongButton_{song.displayName}", typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObj.transform.SetParent(songListContent, false);
            var rect = buttonObj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(0f, buttonHeight);

            var image = buttonObj.GetComponent<Image>();
            image.color = new Color(0.26f, 0.58f, 0.85f, 1f);
            button = buttonObj.GetComponent<Button>();

            var textObj = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textObj.transform.SetParent(buttonObj.transform, false);
            var textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10f, 6f);
            textRect.offsetMax = new Vector2(-10f, -6f);

            var text = textObj.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.Bold;
            text.fontSize = 26;
            text.color = Color.white;
            text.raycastTarget = false;
        }

        var label = button.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            label.text = song.displayName;
        }

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => SelectSongResource(song.displayName, song.resourceName));

        return button;
    }

    private void SelectSongResource(string displayName, string resourceName)
    {
        string description = $"Resource: {resourceName}";
        SelectSong(displayName, description);
        PlayerPrefs.SetString("SelectedMusicXmlResource", resourceName);
    }
}
