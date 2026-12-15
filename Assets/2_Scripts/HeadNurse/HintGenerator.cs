using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>What the player can ask the head nurse about a patient.</summary>
public enum HintTopic
{
    /// <summary>Key cues the player has not found yet.</summary>
    MissingCues = 0,
    /// <summary>Whether the cue ranking is right.</summary>
    CueRanking = 1,
    /// <summary>How to talk to the patient in shared decision making.</summary>
    SharedDecision = 2
}

/// <summary>What the head nurse says, and whether it counts as a hint that costs points.</summary>
public class HeadNurseHint
{
    public string Text;
    /// <summary>
    /// False when there is nothing to say yet, for example before the player has ranked anything, so asking
    /// then is free.
    /// </summary>
    public bool Charged;
}

/// <summary>
/// Works out what the head nurse says. Contains no UI code and changes nothing: it compares what the player has
/// done with a patient (<see cref="PatientProgress"/>) with the answer key on the <see cref="SO_Patient"/>.
/// <para>
/// Asking the same topic again gets a clearer hint each time, in three steps: where to look, then what to
/// change, then the answer. The step is read from <see cref="PatientProgress.hintLevels"/>, which the caller
/// raises when a hint was charged.
/// </para>
/// </summary>
public static class HintGenerator
{
    public const int LevelCount = 3;

    public static HeadNurseHint Make(SO_Patient patient, PatientProgress state, HintTopic topic)
    {
        if (patient == null || state == null)
        {
            return Free("I do not know that patient.");
        }

        if (state.hintLevels == null || state.hintLevels.Length < LevelCount)
        {
            Array.Resize(ref state.hintLevels, LevelCount);
        }

        int level = Mathf.Clamp(state.hintLevels[(int)topic], 0, LevelCount - 1);
        switch (topic)
        {
            case HintTopic.MissingCues: return MissingCues(patient, state, level);
            case HintTopic.CueRanking: return CueRanking(patient, state, level);
            default: return SharedDecision(patient, state, level);
        }
    }

    static HeadNurseHint Free(string text) => new HeadNurseHint { Text = text, Charged = false };

    static HeadNurseHint Given(string text) => new HeadNurseHint { Text = text, Charged = true };

    // ---- missing cues

    static HeadNurseHint MissingCues(SO_Patient patient, PatientProgress state, int level)
    {
        string name = patient.patientDisplayName;
        List<string> keyIds = KeyCueIds(patient);
        if (keyIds.Count == 0)
        {
            return Free($"I have nothing to add about what {name} might be hiding.");
        }

        HashSet<string> found = new HashSet<string>(state.cues.Select(cue => cue.id));
        List<string> missing = keyIds.Where(id => !found.Contains(id)).ToList();
        if (missing.Count == 0)
        {
            return Given($"You have found every key cue for {name}. Nothing is missing there.");
        }

        string head = missing.Count == 1
            ? $"You are still missing 1 key cue for {name}."
            : $"You are still missing {missing.Count} key cues for {name}.";
        string where = WhereToLook(patient, state, missing[0], level);
        if (level >= 2)
        {
            return Given($"{head} One of them is \"{patient.FindCueTitle(missing[0]) ?? missing[0]}\". {where}");
        }

        return Given($"{head} {where}");
    }

    static string WhereToLook(SO_Patient patient, PatientProgress state, string cueId, int level)
    {
        string name = patient.patientDisplayName;
        foreach (AbcdeFinding finding in patient.abcdeFindings)
        {
            if (finding == null || !finding.awardsCue || finding.ToCue().Id != cueId || state.examinedLetters.Contains(finding.letter))
            {
                continue;
            }

            return level == 0
                ? "A full ABCDE check is a good habit. Not every step is done yet."
                : $"The {finding.letter} step of the ABCDE check is still open.";
        }

        foreach (VisualHotspot hotspot in patient.visualHotspots)
        {
            if (hotspot == null || hotspot.ToCue().Id != cueId)
            {
                continue;
            }

            if (hotspot.onScene)
            {
                return level == 0
                    ? $"Look around {name}'s room. Some things can only be found by clicking on the picture."
                    : $"Not everything is on {name}. Click on the equipment around the bed.";
            }

            return level == 0
                ? $"Look closely at {name}. Some things can only be found by clicking on the picture."
                : $"Click around {RegionOf(hotspot.normalizedRect)} in the picture.";
        }

        foreach (InterviewQuestion question in patient.questions)
        {
            if (question == null || !question.awardsCue || question.ToCue().Id != cueId)
            {
                continue;
            }

            bool unlocked = question.startsUnlocked || state.unlockedQuestionIds.Contains(question.id);
            if (!unlocked)
            {
                return level == 0
                    ? $"Some answers open up new questions. Follow up on what {name} tells you."
                    : "There is a question that stays hidden until you ask something else first. Ask about everything you learn.";
            }

            return level == 0
                ? "There is still a question on your list that you have not asked."
                : $"Try asking: \"{question.questionText}\"";
        }

        return "Keep examining and asking questions.";
    }

    // Hotspot rectangles are normalised to the portrait, with the origin at the top left
    static string RegionOf(Rect rect)
    {
        float centre = rect.y + (rect.height * 0.5f);
        if (centre < 0.3f)
        {
            return "the head and face";
        }

        return centre < 0.6f ? "the upper body and arms" : "the hands and lower body";
    }

    // ---- cue ranking

    static HeadNurseHint CueRanking(SO_Patient patient, PatientProgress state, int level)
    {
        string name = patient.patientDisplayName;
        if (state.cues.Count == 0)
        {
            return Free($"You have not found any cues for {name} yet, so there is nothing to rank.");
        }

        List<string> foundIds = state.cues.Select(cue => cue.id).ToList();
        List<string> ranked = state.rankedCueIds.Where(id => foundIds.Contains(id)).Distinct().ToList();
        if (ranked.Count == 0)
        {
            return Free($"You have not ranked {name}'s cues yet. Open the file, press Prioritise hypotheses and put the most urgent cue at the top.");
        }

        List<RecognizedCue> collected = state.cues.Select(cue => cue.ToCue()).ToList();
        HandoverReport report = PriorityEvaluator.Evaluate(patient, collected, ranked);
        int unranked = report.Cues.Count(row => row.Found && row.Yours == 0);

        CuePriorityRow wrong = report.Cues
            .Where(row => row.Found && row.Yours > 0 && row.Verdict != PriorityVerdict.Correct)
            .OrderBy(row => row.Yours)
            .FirstOrDefault();
        if (wrong == null)
        {
            return Given(unranked > 0
                ? $"The cues you ranked are in a good order, but {unranked} you found are not ranked yet."
                : "Your ranking looks right to me. Check the diagnoses it gives you.");
        }

        int position = ranked.IndexOf(wrong.CueId) + 1;
        switch (level)
        {
            case 0:
                return Given($"Look at number {position} in your ranking. Something is off there. Think about what could harm {name} soonest: airway, breathing, circulation first.");
            case 1:
                return Given($"\"{wrong.Title}\" is not where it belongs. It should go {(wrong.Expected < wrong.Yours ? "higher" : "lower")}.");
            default:
                return Given($"Among the key cues you ranked, \"{wrong.Title}\" should be number {wrong.Expected}, but you have it at number {wrong.Yours}. {wrong.Reason}");
        }
    }

    // ---- shared decision making

    static HeadNurseHint SharedDecision(SO_Patient patient, PatientProgress state, int level)
    {
        string name = patient.patientDisplayName;
        if (!patient.diagnoses.Any(HasTalk))
        {
            return Free($"I cannot advise on talking to {name} yet.");
        }

        if (state.shared.hasLeft)
        {
            return Free($"{name} has already walked out. There is nothing left to talk about.");
        }

        if (!state.diagnosed)
        {
            return Free($"First rank {name}'s cues and press Diagnose. Then open Shared decision making in the file.");
        }

        string frustration = FrustrationNote(name, state.shared.frustration);
        if (!state.shared.teamTalkDone && patient.sharedDecision != null && patient.sharedDecision.HasTeamTalk)
        {
            ApproachTalk best = Calmest(patient.sharedDecision.teamTalk);
            switch (level)
            {
                case 0:
                    return Given($"Start with the team talk: tell {name} what is going on. Think about how they want to be spoken to, not just what sounds nicest.");
                case 1:
                    return Given($"Look at what {name} has told you and how they talk. Some patients want comfort, others want you to get to the point. Do not blame, do not order.{frustration}");
                default:
                    return Given($"The one to pick is: \"{SharedDecisionSession.ChoiceText(best)}\".{frustration}");
            }
        }

        // The diagnoses in the order of the player's ranking, the first one not yet decided
        List<RecognizedCue> ranked = new List<RecognizedCue>();
        foreach (string id in state.diagnosedCueIds)
        {
            SavedCue saved = state.cues.Find(cue => cue.id == id);
            if (saved != null)
            {
                ranked.Add(saved.ToCue());
            }
        }

        Diagnosis next = DiagnosisRanker.Rank(ranked, patient.diagnoses)
            .Select(result => result.Diagnosis)
            .FirstOrDefault(d => d != null && HasTalk(d) && !state.shared.decidedIds.Contains(d.id));
        if (next == null)
        {
            return Given($"You have talked through every diagnosis with {name}. Hand over when you are ready.");
        }

        string title = string.IsNullOrEmpty(next.title) ? next.id : next.title;
        ApproachTalk bestOptions = Calmest(next.sharedDecision.optionsTalk);
        switch (level)
        {
            case 0:
                return Given($"For \"{title}\": think about what {name} needs from you. Some patients want everything explained gently, others want you to get to the point. Watch how they react.{frustration}");
            case 1:
                return Given($"For \"{title}\": {name} responds best to this: \"{SharedDecisionSession.ChoiceText(bestOptions)}\". Only steer towards a treatment once {name} is calm.{frustration}");
            default:
                return Given($"For \"{title}\": {name} responds best to this: \"{SharedDecisionSession.ChoiceText(bestOptions)}\". The treatment to end up with is \"{next.sharedDecision.Recommended.title}\".{frustration}");
        }
    }

    static bool HasTalk(Diagnosis diagnosis) => diagnosis != null && diagnosis.sharedDecision != null && diagnosis.sharedDecision.HasScript;

    // Patients differ in which style suits them, so the best choice is the one that calms this patient most
    static ApproachTalk Calmest(List<ApproachTalk> talks)
    {
        return talks
            .Where(talk => talk != null && talk.HasText)
            .OrderBy(talk => talk.frustrationChange)
            .FirstOrDefault();
    }

    static string FrustrationNote(string name, int frustration)
    {
        return frustration > ShareFrustration.CalmMax
            ? $" {name} is at {frustration}% frustration. Above {ShareFrustration.CalmMax}% they will refuse the treatment you want, so calm them down first."
            : string.Empty;
    }

    static List<string> KeyCueIds(SO_Patient patient)
    {
        List<string> ids = new List<string>();
        foreach (CuePriority entry in patient.correctCueOrder)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.id) && !ids.Contains(entry.id))
            {
                ids.Add(entry.id);
            }
        }

        return ids;
    }
}
