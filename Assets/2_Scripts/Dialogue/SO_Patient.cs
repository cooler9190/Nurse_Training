using System;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

/// <summary>
/// Data asset describing one training patient: who they are, what they look like, what they say,
/// and which clinical cues can be discovered. Create one via
/// <c>Assets &gt; Create &gt; Scriptable Objects &gt; Patient</c> and hand it to <see cref="Patient"/>.
/// <para>
/// Cues can be found in three ways: asking <see cref="questions"/>, clicking
/// <see cref="visualHotspots"/> on the portrait, and running ABCDE examinations
/// (<see cref="abcdeFindings"/>). Hotspot regions can be edited visually with <c>SO_PatientEditor</c>.
/// </para>
/// <para>
/// The correct answer used at hand over is also stored here: <see cref="solutionDiagnosisIds"/>,
/// <see cref="correctCueOrder"/>, <see cref="prioritiesSummary"/> and each diagnosis's
/// <see cref="Diagnosis.priorityReason"/> (see <c>PriorityEvaluator</c>). Each diagnosis can also
/// carry a <see cref="Diagnosis.sharedDecision"/> options and decision talk for sharing it with the
/// patient; the team talk, closing and walkout lines for the whole case live in <see cref="sharedDecision"/>.
/// </para>
/// </summary>
[CreateAssetMenu(fileName = "SO_Patient", menuName = "Scriptable Objects/Patient")]
public class SO_Patient : ScriptableObject
{
    /// <summary>Name shown as the speaker and in the patient folder.</summary>
    public string patientDisplayName = "Patient";
    /// <summary>Portrait image. Hotspot rectangles are placed relative to this sprite.</summary>
    public Sprite patientPortrait;
    [Header("Poses (optional)")]
    [Tooltip("Other pictures of the patient, e.g. asleep or upset, each with an id. A pose replaces the portrait, so its sprite should be the same size as the portrait to keep the hotspots in place.")]
    public List<PatientPose> poses = new List<PatientPose>();
    [Tooltip("Id of the pose the patient is in when the player first walks in, e.g. asleep. Empty starts with the portrait.")]
    public string startingPose;
    [Tooltip("Poses taken as frustration changes during shared decision making. The entry with the highest frustration at or below the current one is used.")]
    public List<FrustrationPose> frustrationPoses = new List<FrustrationPose>();
    [Header("Scene art (optional)")]
    [Tooltip("A room of this patient's own, shown instead of the usual examination room. Leave empty for the usual one.")]
    public Sprite sceneBackground;
    [Tooltip("Where the portrait sits on the scene background: fractions of the background's width and height, from its top left.")]
    public Rect scenePortraitRect = new Rect(0.25f, 0.1f, 0.5f, 0.9f);
    [Tooltip("Pictures drawn in front of the portrait, such as a bed rail, placed in the same way as the portrait.")]
    public List<SceneProp> sceneProps = new List<SceneProp>();
    /// <summary>FMOD event played while the patient's reply is being typed out (e.g. mumbling voice).</summary>
    public EventReference patientDialogueEvent;
    [Tooltip("Pitch multiplier for this patient's dialogue voice. 1 is unchanged, below 1 is deeper, above 1 is higher.")]
    [Range(0.5f, 2f)]
    public float dialoguePitch = 1f;
    [Tooltip("Seconds between each typed character of this patient's replies. Lower is faster.")]
    [Range(0.005f, 0.1f)]
    public float textSpeed = 0.02f;
    [Tooltip("Play a voice blip every N typed characters.")]
    [Min(1)]
    public int charactersPerVoiceBlip = 3;
    /// <summary>Background information shown in the patient folder (age, allergies, notes...).</summary>
    public PatientChart chart = new PatientChart();
    [TextArea(1, 3)]
    [Tooltip("Shown in the dialogue box when the interview first opens, e.g. what the nurse sees on entering. Empty shows \"Select a question to ask...\".")]
    public string openingText;
    /// <summary>All questions the player can ask, including follow-ups that start locked.</summary>
    public List<InterviewQuestion> questions = new List<InterviewQuestion>();
    /// <summary>Clickable regions on the portrait that reveal visual cues.</summary>
    public List<VisualHotspot> visualHotspots = new List<VisualHotspot>();
    /// <summary>Result text for each ABCDE examination step. Steps with no entry report "No abnormal findings."</summary>
    public List<AbcdeFinding> abcdeFindings = new List<AbcdeFinding>();
    /// <summary>Diagnoses the player can arrive at on the hypothesis screen, linked to the cues that support them.</summary>
    public List<Diagnosis> diagnoses = new List<Diagnosis>();
    [Tooltip("Ids of the diagnoses the player should find, in the correct priority order (most urgent first). Diagnoses not listed here are distractors.")]
    public List<string> solutionDiagnosisIds = new List<string>();
    [Tooltip("Cue ids, most urgent first, with the reason each sits where it does. Shown at hand over. Only the relative order matters, so cues the player never found are skipped.")]
    public List<CuePriority> correctCueOrder = new List<CuePriority>();
    [TextArea(2, 6)]
    [Tooltip("A short explanation of the whole ordering. Shown at hand over.")]
    public string prioritiesSummary;
    [Tooltip("Team talk, closing and walkout lines for shared decision making. Each diagnosis holds its own options and decision talk.")]
    public PatientSharedDecision sharedDecision = new PatientSharedDecision();

    /// <summary>True when a correct order has been authored, so the patient can be handed over.</summary>
    public bool HasPriorities =>
        (solutionDiagnosisIds != null && solutionDiagnosisIds.Count > 0) ||
        (correctCueOrder != null && correctCueOrder.Count > 0);

    /// <summary>
    /// Returns the title of the cue with the given id as awarded by a question, hotspot or ABCDE finding,
    /// or null if nothing awards it. Used for cues the player has not found yet.
    /// </summary>
    public string FindCueTitle(string cueId)
    {
        if (string.IsNullOrEmpty(cueId))
        {
            return null;
        }

        foreach (RecognizedCue cue in AwardedCues())
        {
            if (cue.Id == cueId)
            {
                return cue.Title;
            }
        }

        return null;
    }

    /// <summary>Every cue this patient can award, in authoring order (duplicates included).</summary>
    IEnumerable<RecognizedCue> AwardedCues()
    {
        if (questions != null)
        {
            foreach (InterviewQuestion question in questions)
            {
                if (question != null && question.awardsCue)
                {
                    yield return question.ToCue();
                }
            }
        }

        if (visualHotspots != null)
        {
            foreach (VisualHotspot hotspot in visualHotspots)
            {
                if (hotspot != null)
                {
                    yield return hotspot.ToCue();
                }
            }
        }

        if (abcdeFindings != null)
        {
            foreach (AbcdeFinding finding in abcdeFindings)
            {
                if (finding != null && finding.awardsCue)
                {
                    yield return finding.ToCue();
                }
            }
        }
    }

    /// <summary>Returns the finding for the given ABCDE step, or null if none is defined.</summary>
    public AbcdeFinding FindAbcdeFinding(AbcdeLetter letter)
    {
        if (abcdeFindings == null)
        {
            return null;
        }

        for (int i = 0; i < abcdeFindings.Count; i++)
        {
            AbcdeFinding finding = abcdeFindings[i];
            if (finding != null && finding.letter == letter)
            {
                return finding;
            }
        }

        return null;
    }

    /// <summary>Returns the question with the given id, or null if it doesn't exist.</summary>
    public InterviewQuestion FindQuestion(string id)
    {
        if (string.IsNullOrEmpty(id) || questions == null)
        {
            return null;
        }

        for (int i = 0; i < questions.Count; i++)
        {
            InterviewQuestion question = questions[i];
            if (question != null && question.id == id)
            {
                return question;
            }
        }

        return null;
    }

    /// <summary>Returns the pose with the given id, or null if it doesn't exist.</summary>
    public PatientPose FindPose(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || poses == null)
        {
            return null;
        }

        string trimmed = id.Trim();
        for (int i = 0; i < poses.Count; i++)
        {
            PatientPose pose = poses[i];
            if (pose != null && pose.id == trimmed)
            {
                return pose;
            }
        }

        return null;
    }

    /// <summary>The picture for a pose: the pose's sprite, or the portrait when the id is empty or unknown.</summary>
    public Sprite PoseSprite(string poseId)
    {
        PatientPose pose = FindPose(poseId);
        return pose != null && pose.sprite != null ? pose.sprite : patientPortrait;
    }

    /// <summary>The pose from <see cref="frustrationPoses"/> for this frustration, or null when none applies.</summary>
    public string FrustrationPoseFor(int frustration)
    {
        if (frustrationPoses == null)
        {
            return null;
        }

        string pose = null;
        int from = -1;
        foreach (FrustrationPose entry in frustrationPoses)
        {
            if (entry != null && !string.IsNullOrWhiteSpace(entry.pose) && entry.fromFrustration <= frustration && entry.fromFrustration > from)
            {
                pose = entry.pose;
                from = entry.fromFrustration;
            }
        }

        return pose;
    }

    /// <summary>Returns the hotspot with the given id, or null if it doesn't exist.</summary>
    public VisualHotspot FindHotspot(string id)
    {
        if (string.IsNullOrEmpty(id) || visualHotspots == null)
        {
            return null;
        }

        for (int i = 0; i < visualHotspots.Count; i++)
        {
            VisualHotspot hotspot = visualHotspots[i];
            if (hotspot != null && hotspot.id == id)
            {
                return hotspot;
            }
        }

        return null;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Editor-only sanity check run whenever the asset is changed in the Inspector.
    /// Questions, hotspots and diagnoses are looked up by id at runtime, so missing or duplicate ids
    /// would silently break unlocking and cue tracking; this logs a warning instead.
    /// </summary>
    void OnValidate()
    {
        WarnDuplicateIds(questions, "question", question => question != null ? question.id : null);
        WarnDuplicateIds(visualHotspots, "hotspot", hotspot => hotspot != null ? hotspot.id : null);
        WarnDuplicateIds(diagnoses, "diagnosis", diagnosis => diagnosis != null ? diagnosis.id : null);
        WarnDuplicateIds(solutionDiagnosisIds, "solution diagnosis", id => id);
        WarnDuplicateIds(correctCueOrder, "correct cue order", cue => cue != null ? cue.id : null);
        WarnDuplicateIds(poses, "pose", pose => pose != null ? pose.id : null);
        WarnUnknownSolutionIds();
        WarnUnknownCueOrderIds();
        WarnRecommendedTreatments();
        WarnRequiredCueCounts();
        WarnUnknownPoseIds();
        WarnPoseSizes();
        WarnSceneHotspots();
    }

    void WarnUnknownPoseIds()
    {
        foreach (string id in UsedPoseIds())
        {
            if (!string.IsNullOrWhiteSpace(id) && FindPose(id) == null)
            {
                Debug.LogWarning($"{name}: pose '{id}' is used but not in the poses list.", this);
            }
        }
    }

    /// <summary>Every pose id set on the patient, its questions and its dialogue lines.</summary>
    IEnumerable<string> UsedPoseIds()
    {
        yield return startingPose;
        if (frustrationPoses != null)
        {
            foreach (FrustrationPose entry in frustrationPoses)
            {
                yield return entry?.pose;
            }
        }

        if (questions != null)
        {
            foreach (InterviewQuestion question in questions)
            {
                if (question == null)
                {
                    continue;
                }

                yield return question.replyPose;
                foreach (string id in LinePoses(question.followUpLines))
                {
                    yield return id;
                }
            }
        }

        List<ApproachTalk> approaches = new List<ApproachTalk>();
        if (sharedDecision != null)
        {
            approaches.AddRange(sharedDecision.teamTalk ?? new List<ApproachTalk>());
            foreach (string id in LinePoses(sharedDecision.walkoutLines))
            {
                yield return id;
            }
        }

        if (diagnoses != null)
        {
            foreach (Diagnosis diagnosis in diagnoses)
            {
                SharedDecisionTalk talk = diagnosis?.sharedDecision;
                if (talk != null)
                {
                    approaches.AddRange(talk.optionsTalk ?? new List<ApproachTalk>());
                    approaches.Add(talk.forcedDecision);
                }
            }
        }

        foreach (ApproachTalk approach in approaches)
        {
            foreach (string id in LinePoses(approach?.replies))
            {
                yield return id;
            }
        }
    }

    static IEnumerable<string> LinePoses(List<DialogueLine> lines)
    {
        if (lines == null)
        {
            yield break;
        }

        foreach (DialogueLine line in lines)
        {
            yield return line?.pose;
        }
    }

    void WarnPoseSizes()
    {
        if (poses == null || patientPortrait == null)
        {
            return;
        }

        foreach (PatientPose pose in poses)
        {
            if (pose != null && pose.sprite != null && pose.sprite.rect.size != patientPortrait.rect.size)
            {
                Debug.LogWarning($"{name}: pose '{pose.id}' is not the same size as the portrait, so the hotspots will not line up with it.", this);
            }
        }
    }

    void WarnSceneHotspots()
    {
        if (sceneBackground != null || visualHotspots == null)
        {
            return;
        }

        foreach (VisualHotspot hotspot in visualHotspots)
        {
            if (hotspot != null && hotspot.onScene)
            {
                Debug.LogWarning($"{name}: hotspot '{hotspot.id}' is placed on the scene, but there is no scene background, so it will not be shown.", this);
            }
        }
    }

    void WarnRequiredCueCounts()
    {
        if (diagnoses == null)
        {
            return;
        }

        foreach (Diagnosis diagnosis in diagnoses)
        {
            if (diagnosis != null && diagnosis.requiredCueCount > diagnosis.SupportingCueCount)
            {
                Debug.LogWarning($"{name}: diagnosis '{diagnosis.id}' needs {diagnosis.requiredCueCount} cues but only lists {diagnosis.SupportingCueCount} supporting cues, so all of them are required.", this);
            }
        }
    }

    void WarnRecommendedTreatments()
    {
        if (diagnoses == null)
        {
            return;
        }

        foreach (Diagnosis diagnosis in diagnoses)
        {
            SharedDecisionTalk talk = diagnosis != null ? diagnosis.sharedDecision : null;
            if (talk == null || talk.treatments == null || talk.treatments.Count == 0)
            {
                continue;
            }

            int recommended = 0;
            foreach (TreatmentOption treatment in talk.treatments)
            {
                if (treatment != null && treatment.recommended)
                {
                    recommended++;
                }
            }

            if (recommended != 1)
            {
                Debug.LogWarning($"{name}: diagnosis '{diagnosis.id}' should have exactly one recommended treatment, but has {recommended}.", this);
            }
        }
    }

    void WarnUnknownCueOrderIds()
    {
        if (correctCueOrder == null)
        {
            return;
        }

        HashSet<string> awardedIds = new HashSet<string>();
        foreach (RecognizedCue cue in AwardedCues())
        {
            awardedIds.Add(cue.Id);
        }

        foreach (CuePriority cue in correctCueOrder)
        {
            if (cue != null && !string.IsNullOrWhiteSpace(cue.id) && !awardedIds.Contains(cue.id))
            {
                Debug.LogWarning($"{name}: correct cue order id '{cue.id}' is not awarded by any question, hotspot or finding.", this);
            }
        }
    }

    void WarnUnknownSolutionIds()
    {
        if (solutionDiagnosisIds == null)
        {
            return;
        }

        HashSet<string> diagnosisIds = new HashSet<string>();
        if (diagnoses != null)
        {
            foreach (Diagnosis diagnosis in diagnoses)
            {
                if (diagnosis != null && !string.IsNullOrWhiteSpace(diagnosis.id))
                {
                    diagnosisIds.Add(diagnosis.id);
                }
            }
        }

        foreach (string id in solutionDiagnosisIds)
        {
            if (!string.IsNullOrWhiteSpace(id) && !diagnosisIds.Contains(id))
            {
                Debug.LogWarning($"{name}: solution diagnosis id '{id}' does not match any diagnosis.", this);
            }
        }
    }

    void WarnDuplicateIds<T>(List<T> items, string label, Func<T, string> idSelector)
    {
        if (items == null)
        {
            return;
        }

        HashSet<string> seenIds = new HashSet<string>();
        for (int i = 0; i < items.Count; i++)
        {
            string id = idSelector(items[i]);
            if (string.IsNullOrWhiteSpace(id))
            {
                Debug.LogWarning($"{name}: {label} at index {i} is missing an id.", this);
                continue;
            }

            if (!seenIds.Add(id))
            {
                Debug.LogWarning($"{name}: duplicate {label} id '{id}'.", this);
            }
        }
    }
#endif
}

public enum PatientGender
{
    Female,
    Male,
    Other
}

/// <summary>
/// Static patient record shown in the slide-out patient folder. Pacemaker and allergies
/// are highlighted in the UI when present.
/// </summary>
[Serializable]
public class PatientChart
{
    public int age;
    public PatientGender gender;
    public float weightKg;
    public float heightCm;
    public bool hasPacemaker;
    public List<string> allergies = new List<string>();
    [Tooltip("Other specifics shown in the patient file, e.g. \"Type 2 diabetes\" or \"Hard of hearing\".")]
    [TextArea(1, 3)]
    public List<string> notes = new List<string>();
}

/// <summary>
/// One question the player can ask and the patient's reply. Questions can be chained:
/// a question with <see cref="startsUnlocked"/> off only shows up once another question
/// (or a visual hotspot) lists its id in <c>unlocksQuestionIds</c>.
/// </summary>
[Serializable]
public class InterviewQuestion
{
    /// <summary>Unique key used for unlocking and for tracking which questions were asked.</summary>
    public string id;
    [TextArea(1, 3)]
    public string questionText;
    [TextArea(2, 6)]
    public string patientResponse;
    [Tooltip("Pose the patient takes as they start replying, e.g. awake once woken up. Empty keeps the current pose.")]
    public string replyPose;
    [Tooltip("More lines played after the patient's response, before the cue is awarded. Each waits for a click.")]
    public List<DialogueLine> followUpLines = new List<DialogueLine>();
    /// <summary>If true the question is available from the start; otherwise it must be unlocked.</summary>
    public bool startsUnlocked = true;
    /// <summary>Ids of follow-up questions that become available after this one is answered.</summary>
    public List<string> unlocksQuestionIds = new List<string>();
    /// <summary>If true, hearing the answer gives the player a cue (see the cue fields below).</summary>
    public bool awardsCue;
    /// <summary>Optional cue id. Defaults to the question id; reuse an id to share a cue with another source.</summary>
    public string cueId;
    /// <summary>Optional cue card title. Defaults to the cue id.</summary>
    public string cueTitle;
    [TextArea(1, 3)]
    public string cueDescription;

    /// <summary>Builds the cue awarded by this question, filling in defaults for empty fields.</summary>
    public RecognizedCue ToCue()
    {
        string resolvedId = string.IsNullOrWhiteSpace(cueId) ? id : cueId.Trim();
        string resolvedTitle = string.IsNullOrWhiteSpace(cueTitle) ? resolvedId : cueTitle.Trim();
        return new RecognizedCue(resolvedId, resolvedTitle, cueDescription ?? string.Empty, CueOrigin.Question,
            $"Asked: \"{questionText}\"");
    }
}

/// <summary>
/// The five steps of the ABCDE assessment. The numeric values (0-4) are used as array
/// indices and match the <c>abcde-0</c> ... <c>abcde-4</c> button names in the UI.
/// </summary>
public enum AbcdeLetter
{
    Airway,
    Breathing,
    Circulation,
    Disability,
    Exposure
}

/// <summary>
/// What the player observes when performing one ABCDE examination step on this patient.
/// </summary>
[Serializable]
public class AbcdeFinding
{
    public AbcdeLetter letter;
    [TextArea(2, 6)]
    public string findingText;
    /// <summary>If true, performing this step gives the player a cue.</summary>
    public bool awardsCue;
    /// <summary>Optional cue id. Defaults to "abcde-&lt;letter&gt;", e.g. "abcde-airway".</summary>
    public string cueId;
    /// <summary>Optional cue card title. Defaults to the letter name.</summary>
    public string cueTitle;
    [TextArea(1, 3)]
    public string cueDescription;

    /// <summary>Builds the cue awarded by this finding, filling in defaults for empty fields.</summary>
    public RecognizedCue ToCue()
    {
        string resolvedId = string.IsNullOrWhiteSpace(cueId) ? $"abcde-{letter.ToString().ToLowerInvariant()}" : cueId.Trim();
        string resolvedTitle = string.IsNullOrWhiteSpace(cueTitle) ? letter.ToString() : cueTitle.Trim();
        return new RecognizedCue(resolvedId, resolvedTitle, cueDescription ?? string.Empty, CueOrigin.Examination,
            $"ABCDE examination: {letter}");
    }
}

/// <summary>
/// One picture of the patient, e.g. asleep, swapped in for the portrait while the patient is in this pose.
/// Questions and dialogue lines change the pose by its id.
/// </summary>
[Serializable]
public class PatientPose
{
    public string id;
    public Sprite sprite;
}

/// <summary>A pose the patient takes once their frustration reaches a value during shared decision making.</summary>
[Serializable]
public class FrustrationPose
{
    [Range(0, 100)]
    [Tooltip("Used from this frustration up, until an entry with a higher value takes over.")]
    public int fromFrustration;
    [Tooltip("Id of a pose in the poses list.")]
    public string pose;
}

/// <summary>A picture in a patient's scene that stands in front of the portrait. It cannot be clicked.</summary>
[Serializable]
public class SceneProp
{
    public Sprite sprite;
    [Tooltip("Where it sits on the scene background: fractions of the background's width and height, from its top left.")]
    public Rect normalizedRect;
}

/// <summary>
/// A clickable region on the patient portrait (e.g. a rash or a swollen ankle), or on the scene around
/// the patient (e.g. a monitor) when <see cref="onScene"/> is on. Clicking it always awards a cue, and
/// the first time it does so it can also unlock follow-up questions.
/// </summary>
[Serializable]
public class VisualHotspot
{
    /// <summary>Unique key; also used to name the hotspot element in the UI.</summary>
    public string id;
    [Tooltip("Placed on the scene background instead of the portrait, e.g. a monitor in the room. Needs a scene background.")]
    public bool onScene;
    [Tooltip("Normalized rectangle on the portrait, or on the scene background when On Scene is ticked. Origin is the top-left. Each value is from 0 to 1.")]
    public Rect normalizedRect = new Rect(0.35f, 0.08f, 0.3f, 0.16f);
    /// <summary>Optional cue id. Defaults to the hotspot id.</summary>
    public string cueId;
    /// <summary>Optional cue card title. Defaults to the cue id.</summary>
    public string cueTitle;
    [TextArea(1, 3)]
    public string cueDescription;
    /// <summary>Ids of questions that become available once this hotspot's cue is recognized.</summary>
    public List<string> unlocksQuestionIds = new List<string>();

    /// <summary>Builds the cue awarded by this hotspot, filling in defaults for empty fields.</summary>
    public RecognizedCue ToCue()
    {
        string resolvedId = string.IsNullOrWhiteSpace(cueId) ? id : cueId.Trim();
        string resolvedTitle = string.IsNullOrWhiteSpace(cueTitle) ? resolvedId : cueTitle.Trim();
        return new RecognizedCue(resolvedId, resolvedTitle, cueDescription ?? string.Empty, CueOrigin.Visual,
            onScene ? "Observed in the room" : "Observed on the patient");
    }
}

/// <summary>
/// A possible diagnosis for this patient. It shows up on the hypothesis screen once
/// <see cref="requiredCueCount"/> of its <see cref="supportingCueIds"/> have been ranked by the player;
/// its priority follows from how high those cues were ranked (see <c>DiagnosisRanker</c>). Every supporting
/// cue ranked beyond that number adds a small bonus at hand over (see <c>ScoreCalculator</c>).
/// </summary>
[Serializable]
public class Diagnosis
{
    public string id;
    public string title;
    [TextArea(2, 5)]
    public string description;
    [TextArea(2, 5)]
    public string treatment;
    /// <summary>Cue ids that point towards this diagnosis.</summary>
    public List<string> supportingCueIds = new List<string>();
    [Tooltip("How many of the supporting cues must be found and ranked before this diagnosis unlocks. Capped at the number of supporting cues.")]
    [Min(1)]
    public int requiredCueCount = 1;
    [TextArea(1, 4)]
    [Tooltip("Why this diagnosis sits where it does in the solution order. Shown at hand over.")]
    public string priorityReason;
    [Tooltip("Option talk and decision talk played when this diagnosis card is dropped on the patient.")]
    public SharedDecisionTalk sharedDecision = new SharedDecisionTalk();

    /// <summary>The distinct, non-empty supporting cue ids.</summary>
    public int SupportingCueCount
    {
        get
        {
            if (supportingCueIds == null)
            {
                return 0;
            }

            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string cueId in supportingCueIds)
            {
                if (!string.IsNullOrWhiteSpace(cueId))
                {
                    ids.Add(cueId);
                }
            }

            return ids.Count;
        }
    }

    /// <summary>The number of ranked supporting cues needed to unlock, between 1 and the number of supporting cues.</summary>
    public int RequiredCueCount => Math.Max(1, Math.Min(requiredCueCount, SupportingCueCount));
}

/// <summary>One cue in the patient's correct cue order, with the reason it sits where it does.</summary>
[Serializable]
public class CuePriority
{
    public string id;
    [TextArea(1, 4)]
    public string reason;
}
