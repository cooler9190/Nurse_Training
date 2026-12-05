using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Connects the interview to the hand over without changing it. The Hand over button is shown while an
/// interview is running (not while the hypothesis screen or the hand over itself covers it). Pressing it reads
/// the player's current cue ranking from <see cref="HypothesisScreenUI"/>, builds the comparison with
/// <see cref="PriorityEvaluator"/> against the correct order authored on the patient's <see cref="SO_Patient"/>
/// and shows it. Finish case ends the interview, which sends the player back to the map. Patients without
/// authored priorities (<see cref="SO_Patient.HasPriorities"/>) get no button.
/// Missing references are looked up in the scene.
/// </summary>
public class HandoverFlow : MonoBehaviour
{
    /// <summary>Raised when the player hands a patient over, with the score of that hand over.</summary>
    public event Action<SO_Patient, ScoreBreakdown> OnHandedOver;

    [SerializeField] Patient patient;
    [SerializeField] PatientInterviewController controller;
    [SerializeField] PatientInterviewUI interviewUI;
    [SerializeField] HypothesisScreenUI hypothesisScreen;
    [SerializeField] HandoverScreenUI handoverScreen;

    bool interviewActive;
    bool hypothesisOpen;
    bool handoverOpen;
    bool examinationFailed;

    void Awake()
    {
        if (patient == null) { patient = FindAnyObjectByType<Patient>(FindObjectsInactive.Include); }
        if (controller == null) { controller = FindAnyObjectByType<PatientInterviewController>(FindObjectsInactive.Include); }
        if (interviewUI == null) { interviewUI = FindAnyObjectByType<PatientInterviewUI>(FindObjectsInactive.Include); }
        if (hypothesisScreen == null) { hypothesisScreen = FindAnyObjectByType<HypothesisScreenUI>(FindObjectsInactive.Include); }
        if (handoverScreen == null) { handoverScreen = FindAnyObjectByType<HandoverScreenUI>(FindObjectsInactive.Include); }
    }

    void OnEnable()
    {
        if (controller != null)
        {
            controller.OnInterviewStarted += HandleInterviewStarted;
            controller.OnInterviewEnded += HandleInterviewEnded;
        }

        if (interviewUI != null) { interviewUI.OnCuesClicked += HandleHypothesisOpened; }
        if (patient != null) { patient.OnExaminationFailed += HandleExaminationFailed; }
        if (hypothesisScreen != null)
        {
            hypothesisScreen.OnClosed += HandleHypothesisClosed;
        }
        if (handoverScreen != null)
        {
            handoverScreen.OnHandoverClicked += HandleHandover;
            handoverScreen.OnClosed += HandleHandoverClosed;
            handoverScreen.OnFinishClicked += HandleFinish;
        }
    }

    void OnDisable()
    {
        if (controller != null)
        {
            controller.OnInterviewStarted -= HandleInterviewStarted;
            controller.OnInterviewEnded -= HandleInterviewEnded;
        }

        if (interviewUI != null) { interviewUI.OnCuesClicked -= HandleHypothesisOpened; }
        if (patient != null) { patient.OnExaminationFailed -= HandleExaminationFailed; }
        if (hypothesisScreen != null)
        {
            hypothesisScreen.OnClosed -= HandleHypothesisClosed;
        }
        if (handoverScreen != null)
        {
            handoverScreen.OnHandoverClicked -= HandleHandover;
            handoverScreen.OnClosed -= HandleHandoverClosed;
            handoverScreen.OnFinishClicked -= HandleFinish;
        }
    }

    void HandleInterviewStarted()
    {
        interviewActive = true;
        hypothesisOpen = false;
        handoverOpen = false;
        examinationFailed = false;
        UpdateButton();
    }

    void HandleInterviewEnded()
    {
        interviewActive = false;
        handoverOpen = false;
        examinationFailed = false;
        handoverScreen.Hide();
        // The shift clock can end the interview while the cue ranking is open
        if (hypothesisOpen && hypothesisScreen != null)
        {
            hypothesisScreen.Close();
        }

        UpdateButton();
    }

    void HandleHypothesisOpened()
    {
        hypothesisOpen = true;
        UpdateButton();
    }

    void HandleHypothesisClosed()
    {
        hypothesisOpen = false;
        UpdateButton();
    }

    void HandleHandover()
    {
        if (!HasPriorities())
        {
            return;
        }

        ShowHandover();
    }

    void HandleExaminationFailed()
    {
        examinationFailed = true;
        ShowHandover();
    }

    void ShowHandover()
    {
        if (patient == null || patient.Profile == null || hypothesisScreen == null || handoverScreen == null)
        {
            return;
        }

        HandoverReport report = PriorityEvaluator.Evaluate(patient.Profile, patient.RecognizedCues, hypothesisScreen.RankedCueIds);
        SortDecisions(report, out List<string> unshared, out List<string> poorDecisions);
        PatientProgress progress = PatientProgressStore.Get(patient.Profile);
        ScoreBreakdown score = ScoreCalculator.Calculate(report, unshared, poorDecisions, examinationFailed, progress.hintsUsed, progress.hintPoints);
        handoverOpen = true;
        handoverScreen.Show(report, score);
        OnHandedOver?.Invoke(patient.Profile, score);
    }

    void HandleHandoverClosed()
    {
        handoverOpen = false;
        UpdateButton();
    }

    // HandleInterviewEnded closes the screen and refreshes the button
    void HandleFinish()
    {
        controller.EndInterview();
    }

    void UpdateButton()
    {
        handoverScreen.SetButtonVisible(interviewActive && !hypothesisOpen && !handoverOpen && HasPriorities());
    }

    bool HasPriorities()
    {
        return patient != null && patient.Profile != null && patient.Profile.HasPriorities;
    }

    /// <summary>
    /// Titles of diagnoses on the player's list that have a talk, split into those never decided with the
    /// patient and those decided without the patient agreeing to the recommended treatment.
    /// </summary>
    void SortDecisions(HandoverReport report, out List<string> unshared, out List<string> poorDecisions)
    {
        unshared = new List<string>();
        poorDecisions = new List<string>();
        if (hypothesisScreen == null || report.PlayerDiagnoses == null)
        {
            return;
        }

        foreach (RankedDiagnosis ranked in report.PlayerDiagnoses)
        {
            Diagnosis diagnosis = ranked.Diagnosis;
            if (diagnosis == null || diagnosis.sharedDecision == null || !diagnosis.sharedDecision.HasScript)
            {
                continue;
            }

            if (patient.IsDiagnosisShared(diagnosis.id))
            {
                continue;
            }

            string title = string.IsNullOrEmpty(diagnosis.title) ? diagnosis.id : diagnosis.title;
            if (patient.IsDiagnosisDecided(diagnosis.id))
            {
                poorDecisions.Add(title);
            }
            else
            {
                unshared.Add(title);
            }
        }
    }
}
