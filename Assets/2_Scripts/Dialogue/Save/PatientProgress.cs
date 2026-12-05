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
    /// <summary>How many hints the player asked the head nurse for.</summary>
    public int hintsUsed;
    /// <summary>The points the hints cost in total. They are taken off the score at hand over.</summary>
    public int hintPoints;
    /// <summary>How many hints were given for each mistake, so asking again gets a clearer hint (see <see cref="HintGenerator"/>).</summary>
    public List<HintRecord> hintRecords = new List<HintRecord>();

    public bool HasProgress =>
        askedQuestionIds.Count > 0 || examinedLetters.Count > 0 || cues.Count > 0 || foundHotspotIds.Count > 0;

    /// <summary>How many hints have been given for the mistake with this key.</summary>
    public int HintsGiven(string key)
    {
        foreach (HintRecord record in hintRecords)
        {
            if (record.key == key)
            {
                return record.level;
            }
        }

        return 0;
    }

    /// <summary>Notes that a hint was given for the mistake with this key and what it cost.</summary>
    public void AddHint(string key, int cost)
    {
        hintsUsed++;
        hintPoints += cost;
        foreach (HintRecord record in hintRecords)
        {
            if (record.key == key)
            {
                record.level++;
                return;
            }
        }

        hintRecords.Add(new HintRecord { key = key, level = 1 });
    }
}

[Serializable]
public class HintRecord
{
    public string key;
    /// <summary>How many hints were given for this mistake. The last step gives the answer.</summary>
    public int level;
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
