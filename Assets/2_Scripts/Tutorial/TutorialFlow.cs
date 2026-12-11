using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays the head nurse's tutorial (<see cref="SO_Tutorial"/>) once the intro cutscene has ended, then hands over
/// to the night shift start card. Each step: what happens first (show the clock, ring the practice call), her
/// lines, then a wait until the player has done the step's task, with the targets highlighted only then.
/// <para>
/// It only listens to what the game already does, so the examination plays exactly as in the night shift. Tasks
/// are read from the patient's saved progress where possible, so a task done early, or before a Pause, counts.
/// The practice room keeps ringing until the patient is handed over, so the player can always go back in.
/// While she talks the map is blocked; while she waits for a task the player is free.
/// </para>
/// Switch the object off to start the night shift straight away. Missing references are looked up in the scene.
/// </summary>
[RequireComponent(typeof(TutorialCoachUI))]
public class TutorialFlow : MonoBehaviour
{
    const int AbcdeCount = 5;

    [SerializeField] SO_Tutorial tutorial;
    [SerializeField] TutorialCoachUI coach;
    [SerializeField] CutscenePlayer cutscene;
    [SerializeField] NightShiftFlow nightShift;
    [SerializeField] NightShiftScreenUI screen;
    [SerializeField] Patient patient;
    [SerializeField] PatientInterviewController controller;
    [SerializeField] PatientInterviewUI interviewUI;
    [SerializeField] HypothesisScreenUI hypothesisScreen;
    [SerializeField] HandoverFlow handover;
    [SerializeField] HospitalRoomPicker picker;
    [SerializeField] HeadNurse headNurse;

    PatientRoom callRoom;
    bool running;
    bool talking;
    bool advanceRequested;
    // Tasks that only show up as an event
    bool answered;
    bool openedHypotheses;
    bool diagnosed;
    bool sharedStarted;
    bool handedOver;

    /// <summary>True when the tutorial will play at the start of the scene, so the night shift waits for it.</summary>
    public bool WillPlay => isActiveAndEnabled && tutorial != null;
    public bool IsRunning => running;

    SO_Patient Practice => tutorial != null ? tutorial.patient : null;
    bool WithPractice => patient != null && Practice != null && patient.Profile == Practice;
    bool InterviewBusy => controller != null && controller.IsBusy;

    void Awake()
    {
        if (coach == null) { coach = GetComponent<TutorialCoachUI>(); }
        if (cutscene == null) { cutscene = FindAnyObjectByType<CutscenePlayer>(FindObjectsInactive.Include); }
        if (nightShift == null) { nightShift = FindAnyObjectByType<NightShiftFlow>(FindObjectsInactive.Include); }
        if (screen == null) { screen = FindAnyObjectByType<NightShiftScreenUI>(FindObjectsInactive.Include); }
        if (patient == null) { patient = FindAnyObjectByType<Patient>(FindObjectsInactive.Include); }
        if (controller == null) { controller = FindAnyObjectByType<PatientInterviewController>(FindObjectsInactive.Include); }
        if (interviewUI == null) { interviewUI = FindAnyObjectByType<PatientInterviewUI>(FindObjectsInactive.Include); }
        if (hypothesisScreen == null) { hypothesisScreen = FindAnyObjectByType<HypothesisScreenUI>(FindObjectsInactive.Include); }
        if (handover == null) { handover = FindAnyObjectByType<HandoverFlow>(FindObjectsInactive.Include); }
        if (picker == null) { picker = FindAnyObjectByType<HospitalRoomPicker>(FindObjectsInactive.Include); }
        if (headNurse == null) { headNurse = FindAnyObjectByType<HeadNurse>(FindObjectsInactive.Include); }
    }

    void OnEnable()
    {
        if (coach != null)
        {
            coach.OnAdvanceClicked += HandleAdvance;
            coach.OnSkipClicked += Finish;
        }

        if (controller != null) { controller.OnInterviewStarted += HandleInterviewStarted; }
        if (interviewUI != null)
        {
            interviewUI.OnCuesClicked += HandleCuesClicked;
            interviewUI.OnSharedDecisionClicked += HandleSharedDecisionClicked;
        }

        if (hypothesisScreen != null) { hypothesisScreen.OnDiagnosed += HandleDiagnosed; }
        if (handover != null) { handover.OnHandedOver += HandleHandedOver; }
    }

    void OnDisable()
    {
        if (coach != null)
        {
            coach.OnAdvanceClicked -= HandleAdvance;
            coach.OnSkipClicked -= Finish;
        }

        if (controller != null) { controller.OnInterviewStarted -= HandleInterviewStarted; }
        if (interviewUI != null)
        {
            interviewUI.OnCuesClicked -= HandleCuesClicked;
            interviewUI.OnSharedDecisionClicked -= HandleSharedDecisionClicked;
        }

        if (hypothesisScreen != null) { hypothesisScreen.OnDiagnosed -= HandleDiagnosed; }
        if (handover != null) { handover.OnHandedOver -= HandleHandedOver; }
    }

    IEnumerator Start()
    {
        if (!WillPlay || coach == null)
        {
            yield break;
        }

        // The intro cutscene starts in its own Start, so give it a frame, then let it finish
        yield return null;
        while (cutscene != null && cutscene.IsPlaying)
        {
            yield return null;
        }

        yield return Run();
    }

    // The tutorial owns the map while it runs, except when the head nurse's office covers it
    void Update()
    {
        if (running && picker != null)
        {
            picker.Blocked = talking || (headNurse != null && headNurse.IsInOffice);
        }
    }

    IEnumerator Run()
    {
        running = true;
        PatientProgressStore.Reset(Practice);
        callRoom = FindRoom(tutorial.room);
        coach.Show(tutorial.speaker);

        foreach (TutorialStep step in tutorial.steps)
        {
            if (step != null)
            {
                yield return PlayStep(step);
            }
        }

        Finish();
    }

    IEnumerator PlayStep(TutorialStep step)
    {
        coach.SetPlacement(step.placement);
        coach.SetHighlights(null);
        Begin(step.onStart);

        List<string> lines = new List<string>();
        foreach (string line in step.lines)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line);
            }
        }

        talking = lines.Count > 0;
        for (int i = 0; i < lines.Count; i++)
        {
            coach.ShowLine(lines[i]);
            while (coach.IsTyping)
            {
                yield return null;
            }

            // A task that is already done still waits for a click, so her last line can be read
            bool last = i == lines.Count - 1;
            if (!last || step.waitFor == TutorialTask.None || IsDone(step.waitFor))
            {
                coach.SetFooter("Click to continue", false);
                advanceRequested = false;
                while (!advanceRequested)
                {
                    yield return null;
                }
            }
        }

        talking = false;
        if (step.waitFor == TutorialTask.None)
        {
            yield break;
        }

        // Highlights only show what to do, so they wait until she has finished explaining
        coach.SetFooter(step.taskText, true);
        coach.SetHighlights(step.highlights);
        while (!IsDone(step.waitFor))
        {
            yield return null;
        }

        coach.SetHighlights(null);
    }

    void Begin(TutorialStart start)
    {
        switch (start)
        {
            case TutorialStart.ShowClock:
                if (screen != null)
                {
                    screen.SetClock(tutorial.clockTime, 0f);
                    screen.ShowMapClock();
                }

                break;
            case TutorialStart.RingCall:
                if (callRoom != null)
                {
                    callRoom.StartCall(Practice);
                }

                if (screen != null)
                {
                    string where = callRoom != null ? callRoom.RoomName : tutorial.room;
                    screen.ShowNotice($"Nurse call - {where}", $"{tutorial.bed}  |  {tutorial.clockTime}", tutorial.hint, true);
                }

                break;
        }
    }

    bool IsDone(TutorialTask task)
    {
        PatientProgress progress = Practice != null ? PatientProgressStore.Get(Practice) : null;
        switch (task)
        {
            case TutorialTask.AnswerCall:
                return answered;
            case TutorialTask.AskQuestion:
                return progress != null && progress.askedQuestionIds.Count > 0;
            case TutorialTask.FindVisualCue:
                return progress != null && progress.foundHotspotIds.Count > 0;
            case TutorialTask.ExamineAbcde:
                return progress != null && progress.examinedLetters.Count >= AbcdeCount;
            case TutorialTask.OpenHypotheses:
                return openedHypotheses;
            case TutorialTask.Diagnose:
                return diagnosed;
            case TutorialTask.StartSharedDecision:
                return sharedStarted;
            // The shared decision steps wait for the lines of the last choice to finish playing
            case TutorialTask.FinishTeamTalk:
                return handedOver || (WithPractice && patient.TeamTalkDone && !InterviewBusy);
            case TutorialTask.StartOptionsTalk:
                return handedOver || (WithPractice && (patient.IsInOptionsTalk || patient.IsInDecisionTalk || DecidedCount() > 0) && !InterviewBusy);
            case TutorialTask.StartDecisionTalk:
                return handedOver || (WithPractice && (patient.IsInDecisionTalk || DecidedCount() > 0) && !InterviewBusy);
            case TutorialTask.DecideOne:
                return handedOver || DecidedCount() > 0;
            case TutorialTask.DecideAll:
                return handedOver || (WithPractice && patient.AllTalksDecided());
            case TutorialTask.HandOver:
                return handedOver;
            case TutorialTask.FinishCase:
                return handedOver && (controller == null || !controller.IsPlaying);
            case TutorialTask.EnterOffice:
                return headNurse != null && headNurse.IsInOffice;
            default:
                return true;
        }
    }

    int DecidedCount()
    {
        if (!WithPractice || Practice.diagnoses == null)
        {
            return 0;
        }

        int count = 0;
        foreach (Diagnosis diagnosis in Practice.diagnoses)
        {
            if (diagnosis != null && patient.IsDiagnosisDecided(diagnosis.id))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Ends the tutorial, finished or skipped, and shows the night shift start card.</summary>
    public void Finish()
    {
        if (!running)
        {
            return;
        }

        StopAllCoroutines();
        running = false;
        talking = false;
        coach.Hide();
        if (callRoom != null)
        {
            callRoom.StopCall();
        }

        if (controller != null && controller.IsPlaying && WithPractice)
        {
            controller.EndInterview();
        }

        if (headNurse != null && headNurse.IsInOffice)
        {
            headNurse.LeaveOffice(false);
        }

        // The practice patient is no one the head nurse should offer hints about during the shift
        PatientProgressStore.Reset(Practice);
        if (screen != null)
        {
            screen.HideNotice();
        }

        if (nightShift != null)
        {
            nightShift.ShowBriefing();
        }
        else if (picker != null)
        {
            picker.Blocked = false;
        }
    }

    PatientRoom FindRoom(string roomName)
    {
        if (string.IsNullOrWhiteSpace(roomName))
        {
            return null;
        }

        foreach (PatientRoom room in FindObjectsByType<PatientRoom>(FindObjectsInactive.Include))
        {
            if (room.RoomName.IndexOf(roomName.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return room;
            }
        }

        Debug.LogWarning($"TutorialFlow: no room matches \"{roomName}\".", this);
        return null;
    }

    void HandleAdvance()
    {
        advanceRequested = true;
    }

    void HandleInterviewStarted()
    {
        if (running && WithPractice)
        {
            answered = true;
            if (screen != null) { screen.HideNotice(); }
        }
    }

    void HandleCuesClicked()
    {
        openedHypotheses |= running && WithPractice;
    }

    void HandleDiagnosed(IReadOnlyList<RankedDiagnosis> results)
    {
        diagnosed |= running && WithPractice;
    }

    // Only counts once there are diagnosis cards to talk about, otherwise the button does nothing
    void HandleSharedDecisionClicked()
    {
        sharedStarted |= running && WithPractice && diagnosed;
    }

    void HandleHandedOver(SO_Patient profile, ScoreBreakdown score)
    {
        if (!running || profile != Practice)
        {
            return;
        }

        handedOver = true;
        if (callRoom != null)
        {
            callRoom.StopCall();
        }
    }
}
