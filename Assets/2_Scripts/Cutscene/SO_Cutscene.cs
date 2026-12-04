using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A visual novel style cutscene, such as the intro or the tutorial: a background and lines that are
/// played in order by <see cref="CutscenePlayer"/>. Each line names its own speaker, so the name,
/// portrait and voice all come from that <see cref="SO_Speaker"/>.
/// </summary>
[CreateAssetMenu(fileName = "SO_Cutscene", menuName = "Scriptable Objects/Cutscene")]
public class SO_Cutscene : ScriptableObject
{
    [Tooltip("Shown behind the portrait for the whole cutscene. Empty shows a dark backdrop.")]
    public Sprite background;
    public List<CutsceneLine> lines = new List<CutsceneLine>();
}

/// <summary>One line of a <see cref="SO_Cutscene"/>.</summary>
[Serializable]
public class CutsceneLine
{
    [Tooltip("Empty for a narrator line: no name, no portrait, no voice.")]
    public SO_Speaker speaker;
    [Tooltip("Optional expression for this line. Empty uses the speaker's portrait.")]
    public Sprite portraitOverride;
    [TextArea(2, 5)]
    public string text;

    /// <summary>True when there is something to show.</summary>
    public bool HasText => !string.IsNullOrWhiteSpace(text);

    /// <summary>The portrait to show for this line, or null for none.</summary>
    public Sprite Portrait => portraitOverride != null ? portraitOverride : speaker != null ? speaker.portrait : null;
}
