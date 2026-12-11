using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The tutorial the head nurse gives before the night shift, played by <see cref="TutorialFlow"/>. Each step has
/// her lines, what to highlight while she says them, and what the player has to do before the next step.
/// Create one via <c>Assets &gt; Create &gt; Scriptable Objects &gt; Tutorial</c>.
/// <para>
/// Steps can be added, removed and reordered here without changing code, for example the hint system steps in
/// the head nurse's office (<see cref="TutorialTask.EnterOffice"/>).
/// </para>
/// </summary>
[CreateAssetMenu(fileName = "SO_Tutorial", menuName = "Scriptable Objects/Tutorial")]
public class SO_Tutorial : ScriptableObject
{
    [Tooltip("Who gives the tutorial: name, portrait and voice.")]
    public SO_Speaker speaker;
    [Tooltip("Clock time shown on the ward clock while the tutorial runs. The clock stands still until the shift starts.")]
    public string clockTime = "23:00";

    [Header("Practice call")]
    [Tooltip("The easy patient the head nurse teaches with.")]
    public SO_Patient patient;
    [Tooltip("The room on the map that rings, for example \"Room 1\". It matches part of the room's name.")]
    public string room = "Room 1";
    public string bed = "Bed 1";
    [TextArea(1, 3)]
    [Tooltip("What the nurse hears when the bell rings, shown in the notice.")]
    public string hint;

    public List<TutorialStep> steps = new List<TutorialStep>();
}

/// <summary>One step of the tutorial: the head nurse talks, the targets are highlighted, then the player acts.</summary>
[Serializable]
public class TutorialStep
{
    [Tooltip("Happens when the step begins, before she talks.")]
    public TutorialStart onStart;
    [TextArea(2, 5)]
    [Tooltip("What the head nurse says, one box each. The player clicks between them.")]
    public List<string> lines = new List<string>();
    [Tooltip("Names of UI elements (e.g. abcde-bar) or scene objects with a Collider2D (e.g. Room_1_Ward) to highlight while the player does the task. A step without a task shows no highlights.")]
    public List<string> highlights = new List<string>();
    [Tooltip("What the player has to do to move on. None waits for a click on her last line.")]
    public TutorialTask waitFor;
    [Tooltip("Short instruction shown under her last line while waiting, e.g. \"Click the blinking room\".")]
    public string taskText;
    [Tooltip("Where her box sits during this step. Pick the side that does not cover what she is talking about.")]
    public TutorialCoachPlacement placement;
}

public enum TutorialCoachPlacement
{
    /// <summary>Top centre, between the frustration meter and the clock of the examination screen.</summary>
    Top,
    /// <summary>Left side, under the questions. Use it when something at the top centre must stay clickable, like Hand over.</summary>
    Left
}

public enum TutorialStart
{
    None,
    /// <summary>Shows the ward clock, standing still at <see cref="SO_Tutorial.clockTime"/>.</summary>
    ShowClock,
    /// <summary>The practice patient's room starts ringing.</summary>
    RingCall
}

public enum TutorialTask
{
    None,
    /// <summary>The player entered the practice patient's room.</summary>
    AnswerCall,
    AskQuestion,
    FindVisualCue,
    /// <summary>All five ABCDE steps have been examined.</summary>
    ExamineAbcde,
    OpenHypotheses,
    Diagnose,
    StartSharedDecision,
    /// <summary>The team talk has been answered and its lines have played.</summary>
    FinishTeamTalk,
    /// <summary>A diagnosis card was dropped on the patient and its options talk is waiting for an answer.</summary>
    StartOptionsTalk,
    /// <summary>The options have been explained and the treatments are waiting for an answer.</summary>
    StartDecisionTalk,
    /// <summary>One diagnosis has been through its decision talk.</summary>
    DecideOne,
    /// <summary>Every diagnosis with a talk on the player's hand has been decided.</summary>
    DecideAll,
    HandOver,
    /// <summary>The player left the room after handing the patient over.</summary>
    FinishCase,
    EnterOffice
}
