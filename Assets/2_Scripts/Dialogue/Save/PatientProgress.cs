using System;
using System.Collections.Generic;

// Everything the player has done with one patient, so an interview can be resumed instead of repeated
[Serializable]
public class PatientProgress
{
    public string patientId;
    public List<string> askedQuestionIds = new List<string>();
    public List<string> unlockedQuestionIds = new List<string>();
    public List<AbcdeLetter> examinedLetters = new List<AbcdeLetter>();
    public List<SavedCue> cues = new List<SavedCue>();
    public List<string> foundHotspotIds = new List<string>();
    /// <summary>The pose the patient was left in, e.g. awake once woken up. Empty uses the starting pose.</summary>
    public string pose;

    // The rest of the examination, saved when the player leaves the room (see Patient.PauseExamination)
    /// <summary>The player's cue ranking, most urgent first.</summary>
    public List<string> rankedCueIds = new List<string>();
    /// <summary>True once Diagnose was pressed, which gave the diagnosis cards.</summary>
    public bool diagnosed;
    /// <summary>The ranking the diagnosis cards came from. The ranking above may have changed since.</summary>
    public List<string> diagnosedCueIds = new List<string>();
    public SharedDecisionState shared = new SharedDecisionState();

    // What the head nurse keeps track of
    public bool handedOver;
    /// <summary>How many hints the player asked the head nurse for. Each one lowers the score at hand over.</summary>
    public int hintsUsed;
    /// <summary>How many hints were given per <see cref="HintTopic"/>, so asking again gets a clearer hint.</summary>
    public int[] hintLevels = new int[3];

    public bool HasProgress =>
        askedQuestionIds.Count > 0 || examinedLetters.Count > 0 || cues.Count > 0 || foundHotspotIds.Count > 0;
}

[Serializable]
public class SavedCue
{
    public string id;
    public string title;
    public string description;
    public CueOrigin origin;
    public string source;

    public SavedCue()
    {
    }

    public SavedCue(RecognizedCue cue)
    {
        id = cue.Id;
        title = cue.Title;
        description = cue.Description;
        origin = cue.Origin;
        source = cue.Source;
    }

    public RecognizedCue ToCue()
    {
        return new RecognizedCue(id, title, description, origin, source);
    }
}
