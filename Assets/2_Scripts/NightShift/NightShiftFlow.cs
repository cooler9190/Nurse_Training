using System;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

/// <summary>
/// Plays a night shift without changing the interview. A start card holds the clock until the player is ready.
/// The shift clock then runs in real time from the start time to the end time of <see cref="SO_NightShift"/>
/// (see <see cref="NightShiftProgress"/>). When the clock reaches a call's time its room starts blinking, a
/// notice says who is ringing, also during an examination, and the player attends the call by clicking the room
/// (see <see cref="HospitalRoomPicker"/>). Calls are not announced beforehand.
/// While a call rings, the ring around the caller's portrait runs down over the call's waiting time
/// (<see cref="NightCall.responseMinutes"/>). If the player has not gone in when it runs out, the call is missed:
/// it scores 0% and the room stops ringing.
/// A call is done when the player hands the patient over (<see cref="HandoverFlow.OnHandedOver"/>), which records
/// the score. The summary shows when every call is done or missed, which stops the clock, or when the clock
/// reaches the end of the shift: an interview still running is ended and calls that were not done count as 0%.
/// Missing references are looked up in the scene.
/// </summary>
public class NightShiftFlow : MonoBehaviour
{
    // The longest step the clock takes in one frame, so a stutter or switching windows does not jump the night ahead
    const float MaxStepSeconds = 0.25f;
    // How many clock minutes before the end the player is warned
    const int WarningMinutes = 30;

    [SerializeField] SO_NightShift shift;
    [SerializeField] Patient patient;
    [SerializeField] PatientInterviewController controller;
    [SerializeField] HandoverFlow handover;
    [SerializeField] NightShiftScreenUI screen;
    [SerializeField] HospitalRoomPicker picker;
    [SerializeField] HeadNurse headNurse;
    [Tooltip("Played before the shift. The start card waits until it has finished.")]
    [SerializeField] TutorialFlow tutorial;
    [Tooltip("The hospital map, brought back when an interview ends.")]
    [SerializeField] GameObject hospitalRoot;

    NightShiftProgress progress;
    PatientRoom[] rooms = new PatientRoom[0];
    PatientRoom[] callRooms = new PatientRoom[0];
    // Whether the call's room has been told to blink
    bool[] announced = new bool[0];
    // Whether the notice and sound for the call have played, which happens once a night
    bool[] heard = new bool[0];
    bool started;
    bool onMap;
    bool summaryPending;
    bool summarySeen;
    bool timeUpHandled;
    bool endWarned;
    float quietSeconds;
    // The call the notice on screen is about, or -1
    int noticeCall = -1;

    void Awake()
    {
        if (patient == null) { patient = FindAnyObjectByType<Patient>(FindObjectsInactive.Include); }
        if (controller == null) { controller = FindAnyObjectByType<PatientInterviewController>(FindObjectsInactive.Include); }
        if (handover == null) { handover = FindAnyObjectByType<HandoverFlow>(FindObjectsInactive.Include); }
        if (screen == null) { screen = FindAnyObjectByType<NightShiftScreenUI>(FindObjectsInactive.Include); }
        if (picker == null) { picker = FindAnyObjectByType<HospitalRoomPicker>(FindObjectsInactive.Include); }
        if (headNurse == null) { headNurse = FindAnyObjectByType<HeadNurse>(FindObjectsInactive.Include); }
        if (tutorial == null) { tutorial = FindAnyObjectByType<TutorialFlow>(FindObjectsInactive.Include); }
        rooms = FindObjectsByType<PatientRoom>(FindObjectsInactive.Include);
        BuildProgress();
    }

    void OnEnable()
    {
        if (controller != null)
        {
            controller.OnInterviewStarted += HandleInterviewStarted;
            controller.OnInterviewEnded += HandleInterviewEnded;
        }

        if (handover != null) { handover.OnHandedOver += HandleHandedOver; }
        if (screen != null)
        {
            screen.OnStartClicked += BeginShift;
            screen.OnRestartClicked += Restart;
            screen.OnSummaryClosed += ShowMap;
            screen.OnSummaryRequested += ShowSummary;
        }
    }

    void OnDisable()
    {
        if (controller != null)
        {
            controller.OnInterviewStarted -= HandleInterviewStarted;
            controller.OnInterviewEnded -= HandleInterviewEnded;
        }

        if (handover != null) { handover.OnHandedOver -= HandleHandedOver; }
        if (screen != null)
        {
            screen.OnStartClicked -= BeginShift;
            screen.OnRestartClicked -= Restart;
            screen.OnSummaryClosed -= ShowMap;
            screen.OnSummaryRequested -= ShowSummary;
        }
    }

    void Start()
    {
        // The tutorial shows the start card itself once it is over
        if (tutorial != null && tutorial.WillPlay)
        {
            return;
        }

        if (controller == null || !controller.IsPlaying)
        {
            ShowBriefing();
        }
        else if (screen != null && progress != null)
        {
            started = true;
            screen.ShowInterviewClock();
        }
    }

    void Update()
    {
        if (!started || progress == null || screen == null)
        {
            return;
        }

        bool fast = false;
        // With every call done there is nothing left to wait for, so the clock stops
        if (!progress.IsComplete)
        {
            float delta = Mathf.Min(Time.unscaledDeltaTime, MaxStepSeconds);

            // With nobody waiting the clock runs faster, so the player never sits through dead time before the next call
            if (shift.idleSpeedUp > 1f && IsIdle())
            {
                quietSeconds += delta;
                fast = quietSeconds >= shift.idleDelay;
            }
            else
            {
                quietSeconds = 0f;
            }

            progress.Tick(fast ? delta * shift.idleSpeedUp : delta);
        }

        screen.SetClock(progress.Clock, progress.Elapsed01);
        AnnounceCalls();
        UpdateTimers();
        WarnBeforeEnd();
        UpdateStatus(fast);

        if (progress.IsOver && !timeUpHandled)
        {
            HandleTimeUp();
        }
    }

    void BuildProgress()
    {
        if (shift == null)
        {
            return;
        }

        List<string> times = new List<string>();
        List<int> waits = new List<int>();
        foreach (NightCall call in shift.calls)
        {
            times.Add(call != null ? call.time : string.Empty);
            waits.Add(call != null ? call.responseMinutes : 0);
        }

        progress = new NightShiftProgress(shift.startTime, shift.endTime, shift.lengthMinutes, times, waits);

        announced = new bool[shift.calls.Count];
        heard = new bool[shift.calls.Count];
        callRooms = new PatientRoom[shift.calls.Count];
        for (int i = 0; i < shift.calls.Count; i++)
        {
            callRooms[i] = FindRoom(shift.calls[i]);
        }
    }

    // The call's own room if it names one, otherwise the room that holds the patient
    PatientRoom FindRoom(NightCall call)
    {
        if (call == null)
        {
            return null;
        }

        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i] == null)
            {
                continue;
            }

            bool named = !string.IsNullOrWhiteSpace(call.room) && rooms[i].RoomName.IndexOf(call.room.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
            bool holdsPatient = string.IsNullOrWhiteSpace(call.room) && call.patient != null && rooms[i].AssignedPatient == call.patient;
            if (named || holdsPatient)
            {
                return rooms[i];
            }
        }

        if (!string.IsNullOrWhiteSpace(call.room))
        {
            Debug.LogWarning($"NightShiftFlow: no room matches \"{call.room}\" for the call at {call.time}.", this);
        }

        return null;
    }

    /// <summary>Every patient who calls during the shift, whether the call has rung or not.</summary>
    public IEnumerable<SO_Patient> CallPatients
    {
        get
        {
            if (shift != null)
            {
                foreach (NightCall call in shift.calls)
                {
                    if (call != null && call.patient != null)
                    {
                        yield return call.patient;
                    }
                }
            }
        }
    }

    /// <summary>Adds the patients whose call is ringing and not handed over yet.</summary>
    public void GetWaitingPatients(List<SO_Patient> into)
    {
        for (int i = 0; progress != null && shift != null && i < shift.calls.Count; i++)
        {
            NightCall call = shift.calls[i];
            if (call != null && call.patient != null && progress.IsRinging(i) && !progress.IsResolved(i) && !into.Contains(call.patient))
            {
                into.Add(call.patient);
            }
        }
    }

    // True when the player is on the map, no call is waiting for them and there is still a call to come
    bool IsIdle()
    {
        // Talking to the head nurse takes the time it takes
        if (!onMap || progress.IsOver || (headNurse != null && headNurse.IsInOffice))
        {
            return false;
        }

        bool upcoming = false;
        for (int i = 0; i < progress.CallCount; i++)
        {
            if (progress.IsResolved(i))
            {
                continue;
            }

            if (progress.IsRinging(i))
            {
                return false;
            }

            upcoming = true;
        }

        return upcoming;
    }

    // Starts the room blinking for every call that has just begun to ring
    void AnnounceCalls()
    {
        for (int i = 0; i < announced.Length; i++)
        {
            if (announced[i] || !progress.IsRinging(i) || progress.IsResolved(i))
            {
                continue;
            }

            announced[i] = true;
            if (callRooms[i] != null)
            {
                callRooms[i].StartCall(shift.calls[i].patient);
            }

            if (!heard[i])
            {
                heard[i] = true;
                Notify(i);
            }
        }
    }

    // Runs each ringing room's ring down, and settles every call whose patient waited too long
    void UpdateTimers()
    {
        if (progress.IsOver)
        {
            return;
        }

        for (int i = 0; i < callRooms.Length; i++)
        {
            if (progress.HasTimedOut(i))
            {
                MissCall(i);
            }
            else if (announced[i] && callRooms[i] != null && progress.IsRinging(i) && !progress.IsResolved(i))
            {
                callRooms[i].SetCallTimer(progress.TimeLeft01(i));
            }
        }
    }

    void MissCall(int index)
    {
        progress.Miss(index);
        StopRoomCall(index);

        NightCall call = shift.calls[index];
        string who = call != null && call.patient != null ? call.patient.patientDisplayName : "The patient";
        noticeCall = -1;
        screen.ShowNotice($"Missed call - {WhereFor(index)}", $"{who} waited too long.", "This call counts as 0%.", true);

        if (!progress.IsComplete)
        {
            return;
        }

        // Nothing is left to do, so the night ends: straight away on the map, after the examination otherwise
        if (onMap)
        {
            StopAllRoomCalls();
            ShowSummary();
        }
        else
        {
            summaryPending = true;
        }
    }

    // The room the notice names: the call's own room, otherwise the room that holds the patient, otherwise the bed
    string WhereFor(int index)
    {
        NightCall call = shift.calls[index];
        if (call == null)
        {
            return string.Empty;
        }

        return !string.IsNullOrWhiteSpace(call.room) ? call.room.Trim() : callRooms[index] != null ? callRooms[index].RoomName : call.bed;
    }

    // The bell: a notice on whatever screen the player is on, and a sound once one is assigned on the shift
    void Notify(int index)
    {
        NightCall call = shift.calls[index];
        if (call == null)
        {
            return;
        }

        noticeCall = index;
        screen.ShowNotice($"Nurse call - {WhereFor(index)}", $"{call.bed}  |  {progress.CallTime(index)}", HintFor(call), true);
        if (!shift.callSound.IsNull)
        {
            RuntimeManager.PlayOneShot(shift.callSound);
        }
    }

    void WarnBeforeEnd()
    {
        if (endWarned || progress.IsComplete || progress.IsOver || progress.MinutesLeft > WarningMinutes)
        {
            return;
        }

        endWarned = true;
        noticeCall = -1;
        screen.ShowNotice($"{progress.MinutesLeft} minutes left", $"The shift ends at {shift.endTime}.",
            "A patient who is not handed over by then counts as 0%.", false);
    }

    // The line under the clock: calls the player has not gone to yet, or why the clock is behaving differently
    void UpdateStatus(bool fast)
    {
        SO_Patient attending = controller != null && controller.IsPlaying && patient != null ? patient.Profile : null;
        int waiting = 0;
        for (int i = 0; i < progress.CallCount; i++)
        {
            bool withThem = attending != null && shift.calls[i] != null && shift.calls[i].patient == attending;
            if (progress.IsRinging(i) && !progress.IsResolved(i) && !withThem)
            {
                waiting++;
            }
        }

        if (progress.IsComplete)
        {
            screen.SetStatus(progress.TimedOutCount > 0 ? "No calls left" : "All calls done", false);
        }
        else if (progress.IsOver)
        {
            screen.SetStatus("Shift over", false);
        }
        else if (waiting > 0)
        {
            screen.SetStatus(waiting == 1 ? "1 call waiting" : $"{waiting} calls waiting", true);
        }
        else
        {
            screen.SetStatus(fast ? "Quiet ward >>" : string.Empty, false);
        }
    }

    void StopRoomCall(int index)
    {
        if (index >= 0 && index < callRooms.Length && callRooms[index] != null)
        {
            callRooms[index].StopCall();
        }
    }

    void StopAllRoomCalls()
    {
        for (int i = 0; i < callRooms.Length; i++)
        {
            StopRoomCall(i);
        }
    }

    void HandleHandedOver(SO_Patient profile, ScoreBreakdown score)
    {
        int index = IndexOf(profile);
        if (progress == null || index < 0)
        {
            return;
        }

        bool first = !progress.IsDone(index);
        progress.Complete(index, score.Percent, score.Level);
        StopRoomCall(index);
        summaryPending |= first && progress.IsComplete;
    }

    void HandleInterviewStarted()
    {
        onMap = false;
        int index = IndexOf(patient != null ? patient.Profile : null);
        if (progress != null && progress.IsRinging(index))
        {
            progress.Answer(index);
        }

        // The nurse is in the room now, so it stops blinking
        StopRoomCall(index);
        if (screen != null)
        {
            if (index >= 0 && index == noticeCall)
            {
                screen.HideNotice();
            }

            screen.ShowInterviewClock();
        }
    }

    void HandleInterviewEnded()
    {
        if (hospitalRoot != null) { hospitalRoot.SetActive(true); }
        if (summaryPending || (progress != null && progress.IsOver && !summarySeen))
        {
            summaryPending = false;
            StopAllRoomCalls();
            ShowSummary();
        }
        else
        {
            // A call the player left without handing over is still waiting, so its room blinks again
            for (int i = 0; progress != null && i < announced.Length; i++)
            {
                if (announced[i] && progress.IsRinging(i) && !progress.IsResolved(i))
                {
                    announced[i] = false;
                }
            }

            ShowMap();
        }
    }

    // The shift is over: leave the patient the player is with, then show how the night went
    void HandleTimeUp()
    {
        timeUpHandled = true;
        StopAllRoomCalls();
        if (controller != null && controller.IsPlaying)
        {
            controller.EndInterview();
        }
        else
        {
            ShowSummary();
        }
    }

    /// <summary>Shows the start card, which holds the clock until the player starts the shift.</summary>
    public void ShowBriefing()
    {
        if (progress == null || screen == null)
        {
            return;
        }

        started = false;
        onMap = false;
        BlockMap(true);
        screen.ShowBriefing(shift.shiftName,
            $"You are on the ward from {shift.startTime} to {shift.endTime}.\n\n"
            + "When a patient rings, their room lights up with their portrait. Click the room, examine the patient and hand them over.\n\n"
            + "The ring around the portrait shows how long they will wait. If it runs out before you go in, the call is missed and counts as 0%.\n\n"
            + "A patient who is not handed over by the end of the shift counts as 0%.");
    }

    void BeginShift()
    {
        if (progress == null || started)
        {
            return;
        }

        // A new night starts every case from nothing, so cues found on an earlier night do not carry over
        foreach (NightCall call in shift.calls)
        {
            if (call != null)
            {
                PatientProgressStore.Reset(call.patient);
            }
        }

        started = true;
        quietSeconds = 0f;
        ShowMap();
    }

    void Restart()
    {
        if (progress == null)
        {
            return;
        }

        progress.Reset();
        StopAllRoomCalls();
        announced = new bool[announced.Length];
        heard = new bool[heard.Length];
        summaryPending = false;
        summarySeen = false;
        timeUpHandled = false;
        endWarned = false;
        ShowBriefing();
    }

    void ShowMap()
    {
        if (progress == null || screen == null)
        {
            return;
        }

        onMap = true;
        quietSeconds = 0f;
        BlockMap(false);
        screen.SetClock(progress.Clock, progress.Elapsed01);
        screen.ShowMapClock(progress.IsOver || progress.IsComplete);
    }

    void ShowSummary()
    {
        if (progress == null || screen == null)
        {
            return;
        }

        onMap = false;
        summarySeen = true;
        // The summary covers the map, so the head nurse's office closes without freeing it
        if (headNurse != null) { headNurse.LeaveOffice(false); }
        BlockMap(true);
        screen.HideNotice();
        screen.ShowSummary(shift.shiftName, progress.AveragePercent, progress.AverageLevel, BuildCards(), progress.IsOver);
    }

    // The map does not react while a start card or summary covers it
    void BlockMap(bool blocked)
    {
        if (picker != null)
        {
            picker.Blocked = blocked;
        }
    }

    List<NightCallCard> BuildCards()
    {
        List<NightCallCard> cards = new List<NightCallCard>();
        for (int i = 0; i < shift.calls.Count; i++)
        {
            NightCall call = shift.calls[i];
            cards.Add(new NightCallCard
            {
                Time = progress.CallTime(i),
                Bed = call != null ? call.bed : string.Empty,
                Hint = HintFor(call),
                PatientName = call != null && call.patient != null ? call.patient.patientDisplayName : string.Empty,
                Response = ResponseFor(i),
                Done = progress.IsDone(i),
                Missed = progress.IsTimedOut(i),
                Percent = progress.Percent(i),
                Level = progress.Level(i)
            });
        }

        return cards;
    }

    static string HintFor(NightCall call)
    {
        return call != null && !string.IsNullOrWhiteSpace(call.hint) ? call.hint : "The call bell is ringing.";
    }

    // How quickly the player got to the call, in ward clock time
    string ResponseFor(int index)
    {
        if (progress.IsAnswered(index))
        {
            int waited = progress.MinutesToAnswer(index);
            string delay = waited <= 0 ? "straight away" : waited == 1 ? "after 1 minute" : $"after {waited} minutes";
            return $"You went in at {progress.AnswerTime(index)}, {delay}.";
        }

        if (progress.IsTimedOut(index))
        {
            return "You did not get there in time.";
        }

        return progress.IsRinging(index) ? "You did not go to this call." : "This call had not rung yet.";
    }

    int IndexOf(SO_Patient profile)
    {
        if (shift == null || profile == null)
        {
            return -1;
        }

        for (int i = 0; i < shift.calls.Count; i++)
        {
            if (shift.calls[i] != null && shift.calls[i].patient == profile)
            {
                return i;
            }
        }

        return -1;
    }
}
