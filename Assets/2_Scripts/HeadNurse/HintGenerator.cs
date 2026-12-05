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
    /// False when it costs nothing: there is nothing to say yet, nothing is wrong, or she is only repeating an
    /// answer she has already given.
    /// </summary>
    public bool Charged;
    /// <summary>The points this hint takes off the patient's score. 0 when it is not charged.</summary>
    public int Cost;
    /// <summary>Which mistake the hint is about. The caller records it with <see cref="PatientProgress.AddHint"/> when the hint was charged.</summary>
    public string MistakeKey;
}

/// <summary>
/// Works out what the head nurse says. Contains no UI code and changes nothing: it compares what the player has
/// done with a patient (<see cref="PatientProgress"/>) with the answer key on the <see cref="SO_Patient"/>.
/// <para>
/// For each topic it lists every mistake the player has made so far, most important first: for cues the order is
/// the correct priority order, for shared decision making it is the order in which the talks come. A hint is
/// about the first mistake that has not had its answer yet. Asking again about the same mistake gets a clearer
/// hint, in three steps: a nudge, a pointer, then the answer. Each step costs more
/// (<see cref="ScoreCalculator.HintCosts"/>). Once a mistake has had its answer, the next hint moves on to the
/// next mistake. When every mistake has had its answer, she repeats the most important one for free.
/// </para>
/// </summary>
public static class HintGenerator
{
    public static int LevelCount => ScoreCalculator.HintCosts.Length;

    /// <summary>One thing the player got wrong, with the three versions of the hint about it.</summary>
    sealed class Mistake
    {
        public string Key;
        public Func<int, string> Text;
    }

    /// <summary>The mistakes for one topic, or the reason there are none (or that she cannot say yet).</summary>
    sealed class Plan
    {
        public string Message;
        public readonly List<Mistake> Mistakes = new List<Mistake>();
    }

    public static HeadNurseHint Make(SO_Patient patient, PatientProgress state, HintTopic topic)
    {
        if (patient == null || state == null)
        {
            return Free("I do not know that patient.");
        }

        Plan plan;
        switch (topic)
        {
            case HintTopic.MissingCues: plan = MissingCues(patient, state); break;
            case HintTopic.CueRanking: plan = CueRanking(patient, state); break;
            default: plan = SharedDecision(patient, state); break;
        }

        if (plan.Mistakes.Count == 0)
        {
            return Free(plan.Message);
        }

        foreach (Mistake mistake in plan.Mistakes)
        {
            int given = state.HintsGiven(mistake.Key);
            if (given < LevelCount)
            {
                return new HeadNurseHint
                {
                    Text = mistake.Text(given),
                    Charged = true,
                    Cost = ScoreCalculator.HintCosts[given],
                    MistakeKey = mistake.Key
                };
            }
        }

        // Every mistake has had its answer already, so repeat the most important one
        return Free($"As I told you before: {plan.Mistakes[0].Text(LevelCount - 1)}");
    }

    static HeadNurseHint Free(string text) => new HeadNurseHint { Text = text, Charged = false, Cost = 0 };

    static Plan Nothing(string message) => new Plan { Message = message };

    // ---- missing cues

    static Plan MissingCues(SO_Patient patient, PatientProgress state)
    {
        string name = patient.patientDisplayName;
        List<string> keyIds = KeyCueIds(patient);
        if (keyIds.Count == 0)
        {
            return Nothing($"I have nothing to add about what {name} might be hiding.");
        }

        HashSet<string> found = new HashSet<string>(state.cues.Select(cue => cue.id));
        List<string> missing = keyIds.Where(id => !found.Contains(id)).ToList();
        if (missing.Count == 0)
        {
            return Nothing($"You have found every key cue for {name}. Nothing is missing there.");
        }

        // The most important missing cue first
        Plan plan = new Plan();
        foreach (string id in missing)
        {
            string cueId = id;
            plan.Mistakes.Add(new Mistake
            {
                Key = "cue:" + cueId,
                Text = level => MissingCueText(patient, state, cueId, missing.Count, level)
            });
        }

        return plan;
    }

    static string MissingCueText(SO_Patient patient, PatientProgress state, string cueId, int missingCount, int level)
    {
        string name = patient.patientDisplayName;
        string title = patient.FindCueTitle(cueId) ?? cueId;
        string where = WhereToLook(patient, state, cueId, title, level);
        if (level == 0)
        {
            string head = missingCount == 1
                ? $"You are still missing 1 key cue for {name}."
                : $"You are still missing {missingCount} key cues for {name}.";
            return $"{head} {where}";
        }

        return where;
    }

    // How the cue is found decides what the three steps say: ABCDE step, picture or question
    static string WhereToLook(SO_Patient patient, PatientProgress state, string cueId, string title, int level)
    {
        string name = patient.patientDisplayName;
        foreach (AbcdeFinding finding in patient.abcdeFindings)
        {
            if (finding == null || !finding.awardsCue || finding.ToCue().Id != cueId || state.examinedLetters.Contains(finding.letter))
            {
                continue;
            }

            switch (level)
            {
                case 0: return "A full ABCDE check is a good habit. Not every step is done yet.";
                case 1: return $"The {finding.letter} step of the ABCDE check is still open.";
                default: return $"\"{title}\" comes from the {finding.letter} step of the ABCDE check, which you have not done yet.";
            }
        }

        foreach (VisualHotspot hotspot in patient.visualHotspots)
        {
            if (hotspot == null || hotspot.ToCue().Id != cueId)
            {
                continue;
            }

            switch (level)
            {
                case 0: return $"Look closely at {name}. Some things can only be found by clicking on the picture.";
                case 1: return $"Click around {RegionOf(hotspot.normalizedRect)} in the picture.";
                default: return $"\"{title}\" is in the picture. Click around {RegionOf(hotspot.normalizedRect)}.";
            }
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
                return LockedQuestionHint(patient, state, question, title, level);
            }

            switch (level)
            {
                case 0: return "There is still a question on your list that you have not asked.";
                case 1: return $"Try asking something that starts with \"{FirstWords(question.questionText, 3)}\".";
                default: return $"Ask: \"{question.questionText}\" and you will find \"{title}\".";
            }
        }

        return "Keep examining and asking questions.";
    }

    // The question that holds the cue stays hidden until something else is done, so the answer is that something
    static string LockedQuestionHint(SO_Patient patient, PatientProgress state, InterviewQuestion locked, string title, int level)
    {
        string name = patient.patientDisplayName;
        switch (level)
        {
            case 0:
                return $"Some answers open up new questions. Follow up on what {name} tells you.";
            case 1:
                return "There is a question that stays hidden until you ask something else first. Ask about everything you learn.";
        }

        InterviewQuestion before = Unlocker(patient, state, locked.id, 0, out VisualHotspot hotspot);
        if (before != null)
        {
            return $"Ask: \"{before.questionText}\". It opens up the question that holds \"{title}\".";
        }

        if (hotspot != null)
        {
            return $"Click around {RegionOf(hotspot.normalizedRect)} in the picture. It opens up the question that holds \"{title}\".";
        }

        return $"Keep asking about everything {name} tells you. That opens up the question that holds \"{title}\".";
    }

    // Follows the chain of unlocks back to something the player can do now
    static InterviewQuestion Unlocker(SO_Patient patient, PatientProgress state, string questionId, int depth, out VisualHotspot hotspot)
    {
        hotspot = null;
        if (depth > 5)
        {
            return null;
        }

        foreach (InterviewQuestion candidate in patient.questions)
        {
            if (candidate == null || candidate.unlocksQuestionIds == null || !candidate.unlocksQuestionIds.Contains(questionId)
                || state.askedQuestionIds.Contains(candidate.id))
            {
                continue;
            }

            bool available = candidate.startsUnlocked || state.unlockedQuestionIds.Contains(candidate.id);
            if (available)
            {
                return candidate;
            }

            InterviewQuestion deeper = Unlocker(patient, state, candidate.id, depth + 1, out hotspot);
            if (deeper != null || hotspot != null)
            {
                return deeper;
            }
        }

        foreach (VisualHotspot candidate in patient.visualHotspots)
        {
            if (candidate != null && candidate.unlocksQuestionIds != null && candidate.unlocksQuestionIds.Contains(questionId)
                && !state.foundHotspotIds.Contains(candidate.id))
            {
                hotspot = candidate;
                return null;
            }
        }

        return null;
    }

    static string FirstWords(string text, int count)
    {
        string[] words = (text ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Take(count)) + (words.Length > count ? "..." : string.Empty);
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

    static Plan CueRanking(SO_Patient patient, PatientProgress state)
    {
        string name = patient.patientDisplayName;
        if (state.cues.Count == 0)
        {
            return Nothing($"You have not found any cues for {name} yet, so there is nothing to rank.");
        }

        List<string> foundIds = state.cues.Select(cue => cue.id).ToList();
        List<string> ranked = state.rankedCueIds.Where(id => foundIds.Contains(id)).Distinct().ToList();
        if (ranked.Count == 0)
        {
            return Nothing($"You have not ranked {name}'s cues yet. Open the file, press Prioritise hypotheses and put the most urgent cue at the top.");
        }

        List<RecognizedCue> collected = state.cues.Select(cue => cue.ToCue()).ToList();
        HandoverReport report = PriorityEvaluator.Evaluate(patient, collected, ranked);
        List<string> keyIds = KeyCueIds(patient);

        // The most important cue first, whether it is unranked or in the wrong place
        Plan plan = new Plan();
        foreach (string id in keyIds)
        {
            CuePriorityRow row = report.Cues.FirstOrDefault(r => r.CueId == id);
            if (row == null || !row.Found)
            {
                continue;
            }

            if (row.Yours == 0)
            {
                int place = keyIds.Where(other => report.Cues.Any(r => r.CueId == other && r.Found)).ToList().IndexOf(id) + 1;
                plan.Mistakes.Add(new Mistake
                {
                    Key = "unranked:" + id,
                    Text = level => UnrankedText(name, row, place, level)
                });
            }
            else if (row.Verdict != PriorityVerdict.Correct)
            {
                int position = ranked.IndexOf(id) + 1;
                plan.Mistakes.Add(new Mistake
                {
                    Key = "rank:" + id,
                    Text = level => MisplacedText(name, row, position, level)
                });
            }
        }

        if (plan.Mistakes.Count == 0)
        {
            plan.Message = "Your ranking looks right to me. Check the diagnoses it gives you.";
        }

        return plan;
    }

    static string UnrankedText(string name, CuePriorityRow row, int place, int level)
    {
        switch (level)
        {
            case 0: return $"You found a key cue for {name} that is still not in your ranking.";
            case 1: return $"\"{row.Title}\" is not ranked yet.";
            default: return $"Put \"{row.Title}\" in your ranking. Among the key cues you found, it is number {place}. {row.Reason}";
        }
    }

    static string MisplacedText(string name, CuePriorityRow row, int position, int level)
    {
        switch (level)
        {
            case 0: return $"Look at number {position} in your ranking. Something is off there. Think about what could harm {name} soonest: airway, breathing, circulation first.";
            case 1: return $"\"{row.Title}\" is not where it belongs. It should go {(row.Expected < row.Yours ? "higher" : "lower")}.";
            default: return $"Among the key cues you ranked, \"{row.Title}\" should be number {row.Expected}, but you have it at number {row.Yours}. {row.Reason}";
        }
    }

    // ---- shared decision making

    static Plan SharedDecision(SO_Patient patient, PatientProgress state)
    {
        string name = patient.patientDisplayName;
        if (!patient.diagnoses.Any(HasTalk))
        {
            return Nothing($"I cannot advise on talking to {name} yet.");
        }

        if (state.shared.hasLeft)
        {
            return Nothing($"{name} has already walked out. There is nothing left to talk about.");
        }

        if (!state.diagnosed)
        {
            return Nothing($"First rank {name}'s cues and press Diagnose. Then open Shared decision making in the file.");
        }

        int frustration = state.shared.frustration;
        Plan plan = new Plan();

        // The team talk comes first, once per patient
        bool teamPending = !state.shared.teamTalkDone && patient.sharedDecision != null && patient.sharedDecision.HasTeamTalk;
        int expected = frustration;
        if (teamPending)
        {
            ApproachTalk gentle = Gentlest(patient.sharedDecision.teamTalk);
            expected = ShareFrustration.Clamp(expected + gentle.frustrationChange);
            plan.Mistakes.Add(new Mistake
            {
                Key = "sdm:team",
                Text = level => TeamTalkText(name, gentle, frustration, level)
            });
        }

        // Then each diagnosis the player has not decided yet, in the order of their ranking
        List<RecognizedCue> ranked = new List<RecognizedCue>();
        foreach (string id in state.diagnosedCueIds)
        {
            SavedCue saved = state.cues.Find(cue => cue.id == id);
            if (saved != null)
            {
                ranked.Add(saved.ToCue());
            }
        }

        List<Diagnosis> pending = DiagnosisRanker.Rank(ranked, patient.diagnoses)
            .Select(result => result.Diagnosis)
            .Where(d => HasTalk(d) && !state.shared.decidedIds.Contains(d.id))
            .ToList();
        foreach (Diagnosis diagnosis in pending)
        {
            Diagnosis next = diagnosis;
            ApproachTalk gentleOptions = Gentlest(next.sharedDecision.optionsTalk);
            int calmest = ShareFrustration.Clamp(expected + gentleOptions.frustrationChange);
            bool tooIrritated = calmest > ShareFrustration.CalmMax;
            plan.Mistakes.Add(new Mistake
            {
                Key = "sdm:" + next.id,
                Text = level => tooIrritated
                    ? TooIrritatedText(name, next, frustration, level)
                    : DiagnosisTalkText(name, next, gentleOptions, frustration, level)
            });
        }

        if (plan.Mistakes.Count == 0)
        {
            plan.Message = $"You have talked through every diagnosis with {name}. Hand over when you are ready.";
        }

        return plan;
    }

    static string TeamTalkText(string name, ApproachTalk gentle, int frustration, int level)
    {
        string note = FrustrationNote(name, frustration);
        switch (level)
        {
            case 0: return $"Start with the team talk: explain to {name} what is going on, and listen to their worries before you push a plan.";
            case 1: return $"Pick the explanation where you take their concerns seriously and offer to decide together. Do not blame, do not order.{note}";
            default: return $"The one to pick is: \"{SharedDecisionSession.ChoiceText(gentle)}\".{note}";
        }
    }

    // The patient can still be calmed enough to accept the recommended treatment
    static string DiagnosisTalkText(string name, Diagnosis diagnosis, ApproachTalk gentle, int frustration, int level)
    {
        string title = TitleOf(diagnosis);
        string note = FrustrationNote(name, frustration);
        switch (level)
        {
            case 0: return $"For \"{title}\": explain the options openly, with their pros and cons, and let {name} choose. Do not tell them what to do.{note}";
            case 1: return $"For \"{title}\": go for the gentle explanation: \"{SharedDecisionSession.ChoiceText(gentle)}\". Only steer towards a treatment once {name} is calm.{note}";
            default: return $"For \"{title}\": go for the gentle explanation: \"{SharedDecisionSession.ChoiceText(gentle)}\". The treatment to end up with is \"{diagnosis.sharedDecision.Recommended.title}\".{note}";
        }
    }

    // Even the gentlest talk leaves the patient too frustrated to accept the recommended treatment
    static string TooIrritatedText(string name, Diagnosis diagnosis, int frustration, int level)
    {
        string title = TitleOf(diagnosis);
        TreatmentOption recommended = diagnosis.sharedDecision.Recommended;
        TreatmentOption secondary = Secondary(diagnosis);
        switch (level)
        {
            case 0:
                return $"{name} is very irritated, at {frustration}% frustration. For \"{title}\" they are unlikely to accept what you would like to recommend.";
            case 1:
                return $"{name} is too irritated for the best treatment for \"{title}\". Think about which treatment they would still accept.";
            default:
                return secondary != null
                    ? $"{name} is too irritated for \"{recommended.title}\", so go for \"{secondary.title}\" for \"{title}\"."
                    : $"{name} is too irritated for \"{recommended.title}\" and there is no other treatment to offer. Calm them down as much as you can first.";
        }
    }

    static string TitleOf(Diagnosis diagnosis) => string.IsNullOrEmpty(diagnosis.title) ? diagnosis.id : diagnosis.title;

    static bool HasTalk(Diagnosis diagnosis) => diagnosis != null && diagnosis.sharedDecision != null && diagnosis.sharedDecision.HasScript;

    // The treatment the patient accepts when they refuse the recommended one: the first other treatment on the card
    static TreatmentOption Secondary(Diagnosis diagnosis)
    {
        return diagnosis.sharedDecision.treatments
            .FirstOrDefault(treatment => treatment != null && !treatment.recommended && !string.IsNullOrWhiteSpace(treatment.title));
    }

    // The collaborative choice, or failing that the one that calms the patient most
    static ApproachTalk Gentlest(List<ApproachTalk> talks)
    {
        return talks
            .Where(talk => talk != null && talk.HasText)
            .OrderBy(talk => talk.style == CommunicationStyle.Collaborative ? 0 : 1)
            .ThenBy(talk => talk.frustrationChange)
            .FirstOrDefault();
    }

    static string FrustrationNote(string name, int frustration)
    {
        return frustration > ShareFrustration.CalmMax
            ? $" {name} is at {frustration}% frustration. Above {ShareFrustration.CalmMax}% they will refuse the treatment you want, so calm them down first."
            : string.Empty;
    }

    // The cues that matter, most important first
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
