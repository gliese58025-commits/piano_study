package com.example.midiplugin;

import android.app.Activity;
import android.media.midi.MidiDevice;
import android.media.midi.MidiDeviceInfo;
import android.media.midi.MidiDeviceService;
import android.media.midi.MidiManager;
import android.media.midi.MidiReceiver;
import android.media.midi.MidiOutputPort;
import android.os.Handler;
import android.os.Looper;

import com.unity3d.player.UnityPlayer;

public class AndroidMidiPlugin
{
    private static Activity currentActivity;
    private static MidiManager midiManager;
    private static MidiDevice openedDevice;
    private static MidiOutputPort outputPort;
    private static String unityObjectName;
    private static MidiManager.DeviceCallback deviceCallback;
    private static boolean midiConnected;
    private static boolean openInProgress;
    private static int openedDeviceId = -1;
    private static String connectionStatus = "Disconnected";

    public static void initMidi(Activity activity, String unityObject)
    {
        currentActivity = activity;
        unityObjectName = unityObject;
        midiManager = (MidiManager) activity.getSystemService(Activity.MIDI_SERVICE);

        if (midiManager == null)
        {
            midiConnected = false;
            connectionStatus = "MIDI manager unavailable";
            sendUnityMessage("error", "MIDI manager unavailable");
            return;
        }

        ensureDeviceCallbackRegistered();
        tryOpenAnyDevice();
    }

    public static boolean isMidiConnected()
    {
        return midiConnected;
    }

    public static String getConnectionStatus()
    {
        return connectionStatus;
    }

    private static void ensureDeviceCallbackRegistered()
    {
        if (midiManager == null || currentActivity == null || deviceCallback != null)
        {
            return;
        }

        deviceCallback = new MidiManager.DeviceCallback()
        {
            @Override
            public void onDeviceAdded(MidiDeviceInfo info)
            {
                if (!midiConnected)
                {
                    tryOpenAnyDevice();
                }
            }

            @Override
            public void onDeviceRemoved(MidiDeviceInfo info)
            {
                if (info == null)
                {
                    return;
                }

                if (info.getId() == openedDeviceId)
                {
                    closeOpenedDevice();
                    midiConnected = false;
                    connectionStatus = "MIDI device disconnected";
                    sendUnityMessage("status", connectionStatus);
                    tryOpenAnyDevice();
                }
            }
        };

        midiManager.registerDeviceCallback(deviceCallback, new Handler(Looper.getMainLooper()));
    }

    private static void tryOpenAnyDevice()
    {
        if (midiManager == null)
        {
            midiConnected = false;
            connectionStatus = "MIDI manager unavailable";
            return;
        }

        if (midiConnected || openInProgress)
        {
            return;
        }

        MidiDeviceInfo[] infos = midiManager.getDevices();
        if (infos == null || infos.length == 0)
        {
            midiConnected = false;
            connectionStatus = "No MIDI devices found";
            sendUnityMessage("error", "No MIDI devices found");
            return;
        }

        for (MidiDeviceInfo info : infos)
        {
            if (info.getOutputPortCount() > 0)
            {
                openInProgress = true;
                connectionStatus = "Opening MIDI device...";
                midiManager.openDevice(info, device -> {
                    openInProgress = false;
                    if (device == null)
                    {
                        midiConnected = false;
                        connectionStatus = "Failed to open MIDI device";
                        sendUnityMessage("error", "Failed to open MIDI device");
                        return;
                    }

                    openedDevice = device;
                    openedDeviceId = info.getId();
                    openOutputPort(device);
                }, new Handler(Looper.getMainLooper()));
                return;
            }
        }

        midiConnected = false;
        connectionStatus = "No MIDI output port found";
        sendUnityMessage("error", "No MIDI output port found");
    }

    private static void openOutputPort(MidiDevice device)
    {
        outputPort = device.openOutputPort(0);
        if (outputPort == null)
        {
            midiConnected = false;
            connectionStatus = "Unable to open MIDI output port";
            sendUnityMessage("error", "Unable to open MIDI output port");
            return;
        }

        outputPort.connect(new MidiReceiver()
        {
            @Override
            public void onSend(byte[] data, int offset, int count, long timestamp)
            {
                if (count < 3)
                {
                    return;
                }

                int status = data[offset] & 0xFF;
                int command = status & 0xF0;
                int note = data[offset + 1] & 0xFF;
                int velocity = data[offset + 2] & 0xFF;
                String type = "off";

                if (command == 0x90 && velocity > 0)
                {
                    type = "on";
                }
                else if (command == 0x80 || (command == 0x90 && velocity == 0))
                {
                    type = "off";
                }
                else
                {
                    return;
                }

                sendUnityMessage(type, note + "," + velocity);
            }
        });

        midiConnected = true;
        connectionStatus = "MIDI device ready";
        sendUnityMessage("status", connectionStatus);
    }

    private static void closeOpenedDevice()
    {
        try
        {
            if (outputPort != null)
            {
                outputPort.close();
            }
        }
        catch (Exception ignored)
        {
        }

        try
        {
            if (openedDevice != null)
            {
                openedDevice.close();
            }
        }
        catch (Exception ignored)
        {
        }

        outputPort = null;
        openedDevice = null;
        openedDeviceId = -1;
    }

    private static void sendUnityMessage(String method, String payload)
    {
        String message = method + "," + payload;
        UnityPlayer.UnitySendMessage(unityObjectName, "OnMidiMessage", message);
    }
}
