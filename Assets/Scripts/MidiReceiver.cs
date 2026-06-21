using UnityEngine;

public class MidiReceiver : MonoBehaviour
{
    [Tooltip("UnitySendMessage で呼び出すオブジェクト名。GameObject.name に反映されます。")]
    public string unityObjectName = "MidiReceiver";

    [Tooltip("受信した MIDI メッセージをログ出力します。")]
    public bool logMidiMessages = true;

    private static bool initialized;
    public static bool MidiConnected { get; private set; }
    public static string MidiStatusText { get; private set; } = "disconnected";
    public static float LastMidiEventRealtime { get; private set; }

    private void Awake()
    {
        gameObject.name = unityObjectName;
    }

    private void Start()
    {
        if (!initialized)
        {
            AndroidMidiBridge.Init(unityObjectName);
            initialized = true;
        }
    }

    public void OnMidiMessage(string message)
    {
        if (logMidiMessages)
        {
            Debug.Log($"MIDI message received: {message}");
        }

        var parts = message.Split(',');
        if (parts.Length < 1)
        {
            return;
        }

        var type = parts[0];
        if (type == "status" || type == "error")
        {
            string payload = parts.Length >= 2 ? message.Substring(type.Length + 1) : string.Empty;
            bool connected = type == "status" &&
                (payload.ToLowerInvariant().Contains("ready") || payload.ToLowerInvariant().Contains("connected"));
            UpdateConnectionState(connected, string.IsNullOrEmpty(payload) ? type : payload);
            return;
        }

        if (parts.Length < 3)
        {
            return;
        }

        if (!int.TryParse(parts[1], out var note))
        {
            return;
        }

        if (!int.TryParse(parts[2], out var velocity))
        {
            return;
        }

        if (type == "on")
        {
            Debug.Log($"Note ON : {note} velocity={velocity}");
            LastMidiEventRealtime = Time.realtimeSinceStartup;
            if (!MidiConnected)
            {
                UpdateConnectionState(true, "Receiving MIDI");
            }
        }
        else if (type == "off")
        {
            Debug.Log($"Note OFF: {note}");
            LastMidiEventRealtime = Time.realtimeSinceStartup;
            if (!MidiConnected)
            {
                UpdateConnectionState(true, "Receiving MIDI");
            }
        }

        if (PianoKeyboardUI.Instance != null)
        {
            PianoKeyboardUI.Instance.ProcessMidiMessage(type, note, velocity);
        }
    }

    private static void UpdateConnectionState(bool connected, string status)
    {
        MidiConnected = connected;
        MidiStatusText = string.IsNullOrEmpty(status) ? (connected ? "connected" : "disconnected") : status;
    }
}
