using System;
using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEngine;

// Run from Unity Pipeline in Play Mode. No scene or Recorder preset is saved.
public static class RecordFrames
{
    public static string Start(string directory, int frames, int fps)
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused || !Application.isPlaying)
            throw new InvalidOperationException("Start Play Mode and unpause first.");
        if (SessionState.GetFloat("BarPromenade.Automation.PrePlayVolume", -1f) < 0f || AudioListener.volume != 0f)
            throw new InvalidOperationException("Only silent automated Play sessions can be recorded.");
        if (fps < 1 || fps > 60 || frames < 1 || frames > 5 * fps)
            throw new ArgumentException("Use 1-60 fps and at most five seconds.");
        if (Path.GetFileName(directory) != directory || !directory.StartsWith("frames-", StringComparison.Ordinal))
            throw new ArgumentException("Use review-frames.py to allocate a scratch directory.");
        var folder = Path.GetFullPath(Path.Combine("Captures", "Tooling", directory));
        if (!Directory.Exists(folder) || Directory.GetFileSystemEntries(folder).Length != 0)
            throw new IOException("Expected an empty scratch directory.");
        var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
        var image = ScriptableObject.CreateInstance<ImageRecorderSettings>();
        var controller = new RecorderController(settings);
        double deadline = EditorApplication.timeSinceStartup + 30;
        try
        {
            image.Enabled = true;
            image.OutputFormat = ImageRecorderSettings.ImageRecorderOutputFormat.PNG;
            image.CaptureAlpha = false;
            image.imageInputSettings = new GameViewInputSettings { OutputWidth = 1280, OutputHeight = 720 };
            image.OutputFile = Path.Combine(folder, "frame_" + DefaultWildcard.Frame);
            settings.AddRecorderSettings(image);
            settings.SetRecordModeToFrameInterval(0, frames - 1);
            settings.FrameRate = fps;
            settings.ExitPlayMode = false;
            controller.PrepareRecording();
            if (!controller.StartRecording())
                throw new InvalidOperationException("Recorder did not start. Check the Editor console.");
        }
        catch
        {
            Release();
            throw;
        }

        EditorApplication.update += Watch;
        return folder;

        void Watch()
        {
            if (controller.IsRecording() && EditorApplication.isPlaying &&
                EditorApplication.timeSinceStartup < deadline && Directory.Exists(folder)) return;
            Release();
            if (Directory.Exists(folder)) File.WriteAllText(Path.Combine(folder, "finished"), "");
        }

        void Release()
        {
            EditorApplication.update -= Watch;
            controller.StopRecording();
            UnityEngine.Object.DestroyImmediate(settings);
            UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
