using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The head nurse. She sits in her office on the ward map and keeps track of how every patient is doing, so
/// she can give hints when the player comes to ask. Each hint lowers that patient's score a little at hand over.
/// <para>
/// The player enters the office by clicking it on the map (see <see cref="HeadNurseOffice"/> and
/// <see cref="HospitalRoomPicker"/>), which they can do at any time. She greets them, and they pick one of the
/// patients who is still active: someone who is calling, or whose examination they paused with the Pause button
/// and have not handed over yet. Then they pick what they want to know about that patient (see
/// <see cref="HintTopic"/>). What she says comes from <see cref="HintGenerator"/>, which compares the patient's
/// saved state (<see cref="PatientProgress"/>) with the answer key on the <see cref="SO_Patient"/>.
/// </para>
/// <para>
/// She only reads and writes the patient states in <see cref="PatientProgressStore"/> and shows her lines on
/// <see cref="HeadNurseOfficeUI"/>, so a cutscene or another presentation can take over how she looks and speaks
/// without changing what she knows. The ward clock keeps running while the player is in the office, at normal
/// speed.
/// </para>
/// Missing references are looked up in the scene.
/// </summary>
public class HeadNurse : MonoBehaviour
{
    enum Step
    {
        Closed,
        Greeting,
        ChoosingPatient,
        ChoosingTopic
    }

    [Tooltip("Her name and voice. Leave the voice empty until it has been made: her lines are then silent.")]
    [SerializeField] SO_Speaker speaker;
    [Tooltip("Shown while she talks. Empty shows a plain placeholder.")]
    [SerializeField] Sprite portrait;
    [SerializeField] HeadNurseOfficeUI office;
    [SerializeField] NightShiftFlow nightShift;
    [SerializeField] HandoverFlow handover;
    [SerializeField] HospitalRoomPicker picker;
    [SerializeField] string greeting = "How's it going? Do you need something?";
    [Tooltip("Shows what the next hint on each topic costs next to the choice. Off: the cost is only explained in the tutorial.")]
    [SerializeField] bool showPrices = true;

    static readonly string[] TopicLabels =
    {
        "What am I missing?",
        "Is my ranking right?",
        "How should I talk to them?"
    };

    Step step = Step.Closed;
    Action afterLine;
    SO_Patient asking;
    readonly List<SO_Patient> offered = new List<SO_Patient>();
    readonly List<SO_Patient> known = new List<SO_Patient>();

    /// <summary>True while the player is in the office. The ward clock does not speed up then.</summary>
    public bool IsInOffice => step != Step.Closed;

    string SpeakerName => speaker != null ? speaker.displayName : "Head nurse";

    void Awake()
    {
        if (office == null) { office = GetComponent<HeadNurseOfficeUI>(); }
        if (office == null) { office = FindAnyObjectByType<HeadNurseOfficeUI>(FindObjectsInactive.Include); }
        if (nightShift == null) { nightShift = FindAnyObjectByType<NightShiftFlow>(FindObjectsInactive.Include); }
        if (handover == null) { handover = FindAnyObjectByType<HandoverFlow>(FindObjectsInactive.Include); }
        if (picker == null) { picker = FindAnyObjectByType<HospitalRoomPicker>(FindObjectsInactive.Include); }

        // The patients she may be asked about: the ones in the rooms and the ones who call during the night
        foreach (PatientRoom room in FindObjectsByType<PatientRoom>(FindObjectsInactive.Include))
        {
            Remember(room.AssignedPatient);
        }

        if (nightShift != null)
        {
            foreach (SO_Patient patient in nightShift.CallPatients)
            {
                Remember(patient);
            }
        }
    }

    void OnEnable()
    {
        if (office != null)
        {
            office.OnLineFinished += HandleLineFinished;
            office.OnChoiceClicked += HandleChoice;
        }

        if (handover != null) { handover.OnHandedOver += HandleHandedOver; }
    }

    void OnDisable()
    {
        if (office != null)
        {
            office.OnLineFinished -= HandleLineFinished;
            office.OnChoiceClicked -= HandleChoice;
        }

        if (handover != null) { handover.OnHandedOver -= HandleHandedOver; }
    }

    void Remember(SO_Patient patient)
    {
        if (patient != null && !known.Contains(patient))
        {
            known.Add(patient);
        }
    }

    /// <summary>A patient who has been handed over needs no more advice.</summary>
    void HandleHandedOver(SO_Patient profile, ScoreBreakdown score)
    {
        if (profile != null)
        {
            PatientProgressStore.Get(profile).handedOver = true;
            PatientProgressStore.Save();
        }
    }

    /// <summary>
    /// The patients the player can still ask about: those who are calling now, and those the player has started
    /// with and not handed over.
    /// </summary>
    public List<SO_Patient> ActivePatients()
    {
        List<SO_Patient> active = new List<SO_Patient>();
        if (nightShift != null)
        {
            nightShift.GetWaitingPatients(active);
        }

        foreach (SO_Patient patient in known)
        {
            PatientProgress state = PatientProgressStore.Get(patient);
            if (!active.Contains(patient) && state.HasProgress && !state.handedOver)
            {
                active.Add(patient);
            }
        }

        return active;
    }

    /// <summary>
    /// Gives the hint and, when it counts as one, takes its points off this patient's score and makes the next
    /// hint about the same mistake clearer. The clearer the hint, the more it costs.
    /// </summary>
    public HeadNurseHint AskHint(SO_Patient patient, HintTopic topic)
    {
        PatientProgress state = PatientProgressStore.Get(patient);
        HeadNurseHint hint = HintGenerator.Make(patient, state, topic);
        if (hint.Charged)
        {
            state.AddHint(hint.MistakeKey, hint.Cost);
            PatientProgressStore.Save();
        }

        return hint;
    }

    /// <summary>Opens the office and greets the player.</summary>
    public void EnterOffice()
    {
        if (IsInOffice || office == null)
        {
            return;
        }

        if (picker != null) { picker.Blocked = true; }
        step = Step.Greeting;
        office.Open(portrait, SpeakerName);
        office.SetNote(null);
        Say(greeting, ShowPatientChoices);
    }

    /// <summary>
    /// Closes the office. <paramref name="unblockMap"/> is false when another screen takes over the map, such as
    /// the end-of-shift summary.
    /// </summary>
    public void LeaveOffice(bool unblockMap = true)
    {
        if (!IsInOffice)
        {
            return;
        }

        step = Step.Closed;
        afterLine = null;
        asking = null;
        office.Close();
        if (unblockMap && picker != null) { picker.Blocked = false; }
    }

    void Say(string text, Action then)
    {
        afterLine = then;
        office.SetChoices(null);
        office.ShowLine(speaker, text);
    }

    void HandleLineFinished()
    {
        Action next = afterLine;
        afterLine = null;
        next?.Invoke();
    }

    void ShowPatientChoices()
    {
        step = Step.ChoosingPatient;
        asking = null;
        offered.Clear();
        offered.AddRange(ActivePatients());
        if (offered.Count == 0)
        {
            Say("Nobody needs you at the moment, so there is nothing I can help with.",
                () => office.SetChoices(new List<string> { "Back to the ward" }));
            return;
        }

        List<string> labels = new List<string>();
        foreach (SO_Patient patient in offered)
        {
            labels.Add($"Ask about {patient.patientDisplayName}");
        }

        labels.Add("Nothing, thanks");
        office.SetChoices(labels);
    }

    void ShowTopicChoices()
    {
        step = Step.ChoosingTopic;
        List<string> labels = new List<string>();
        PatientProgress state = asking != null ? PatientProgressStore.Get(asking) : null;
        for (int i = 0; i < TopicLabels.Length; i++)
        {
            labels.Add(showPrices && state != null ? $"{TopicLabels[i]} {PriceTag(asking, state, (HintTopic)i)}" : TopicLabels[i]);
        }

        labels.Add("Back");
        office.SetChoices(labels);
    }

    // What the next hint on this topic would cost, so the player can decide before asking
    static string PriceTag(SO_Patient patient, PatientProgress state, HintTopic topic)
    {
        HeadNurseHint next = HintGenerator.Make(patient, state, topic);
        return next.Charged ? $"(-{next.Cost} points)" : "(free)";
    }

    void HandleChoice(int index)
    {
        switch (step)
        {
            case Step.ChoosingPatient:
                if (index >= 0 && index < offered.Count)
                {
                    asking = offered[index];
                    Say($"What do you want to know about {asking.patientDisplayName}?", ShowTopicChoices);
                }
                else
                {
                    LeaveOffice();
                }

                break;
            case Step.ChoosingTopic:
                if (index >= 0 && index < TopicLabels.Length && asking != null)
                {
                    HeadNurseHint hint = AskHint(asking, (HintTopic)index);
                    Say(hint.Text, ShowTopicChoices);
                }
                else
                {
                    Say("Anything else?", ShowPatientChoices);
                }

                break;
        }
    }
}
