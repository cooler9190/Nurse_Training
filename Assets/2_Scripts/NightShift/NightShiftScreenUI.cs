using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>One bell call as the end-of-shift summary shows it.</summary>
public class NightCallCard
{
    public string Time;
    public string Bed;
    public string Hint;
    public string PatientName;
    /// <summary>When the player went to the call, in words.</summary>
    public string Response;
    public bool Done;
    /// <summary>The patient waited too long, so the call was missed.</summary>
    public bool Missed;
    public int Percent;
    public ScoreLevel Level;
}

/// <summary>
/// The night shift screens: the start card, the ward clock with a status line under it, a short notice when
/// something happens, and an end-of-shift summary. Calls that are still to come are never listed, so each one is
/// a surprise. It holds no game logic: <see cref="NightShiftFlow"/> decides what to show and reacts to the clicks.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class NightShiftScreenUI : MonoBehaviour
{
    /// <summary>Start shift was clicked on the start card.</summary>
    public event Action OnStartClicked;
    /// <summary>Start again was clicked on the summary.</summary>
    public event Action OnRestartClicked;
    /// <summary>Back to the ward was clicked on the summary.</summary>
    public event Action OnSummaryClosed;
    /// <summary>The summary button under the clock was clicked.</summary>
    public event Action OnSummaryRequested;

    [Tooltip("Seconds a notice stays on screen.")]
    [SerializeField] float noticeSeconds = 8f;

    UIDocument document;
    VisualElement briefing;
    Label briefingTitle;
    Label briefingText;
    VisualElement summary;
    Label summaryTitle;
    Label summaryScore;
    Label summaryCount;
    VisualElement summaryList;
    VisualElement clockBar;
    Label clockBarTime;
    VisualElement clockBarFill;
    Label clockBarStatus;
    VisualElement notice;
    Label noticeTitle;
    Label noticeDetail;
    Label noticeText;
    string lastClock = string.Empty;
    float lastElapsed;
    string lastStatus = string.Empty;
    bool lastStatusUrgent;
    float noticeUntil;
    Button startButton;
    Button restartButton;
    Button closeButton;
    Button summaryButton;
    // What to show, kept so a request made before the UIDocument is ready is not lost
    Action pendingView;

    void OnEnable()
    {
        EnsureBound();
    }

    // The UIDocument may build its visual tree after this OnEnable, so try again here.
    void Start()
    {
        EnsureBound();
    }

    void Update()
    {
        if (noticeUntil > 0f && Time.unscaledTime >= noticeUntil)
        {
            HideNotice();
        }
    }

    void OnDisable()
    {
        if (startButton != null) { startButton.clicked -= HandleStart; }
        if (restartButton != null) { restartButton.clicked -= HandleRestart; }
        if (closeButton != null) { closeButton.clicked -= HandleClose; }
        if (summaryButton != null) { summaryButton.clicked -= HandleSummaryRequest; }
        if (document != null) { GameAudio.UnregisterButtonClicks(document.rootVisualElement); }
        document = null;
    }

    /// <summary>Shows the start card, with nothing else around it.</summary>
    public void ShowBriefing(string title, string text)
    {
        pendingView = () => ApplyBriefing(title, text);
        Apply();
    }

    /// <summary>Shows only the clock, in the corner beside the ward map.</summary>
    /// <param name="offerSummary">True once the shift is finished, to add a button that reopens the summary.</param>
    public void ShowMapClock(bool offerSummary = false)
    {
        pendingView = () => ApplyClockOnly(true, offerSummary);
        Apply();
    }

    /// <summary>Shows only the clock, in its place on the examination screens.</summary>
    public void ShowInterviewClock()
    {
        pendingView = () => ApplyClockOnly(false, false);
        Apply();
    }

    /// <summary>Shows the end-of-shift summary. <paramref name="timeUp"/> is true when the clock ran out.</summary>
    public void ShowSummary(string shiftName, int percent, ScoreLevel level, IReadOnlyList<NightCallCard> cards, bool timeUp = false)
    {
        pendingView = () => ApplySummary(shiftName, percent, level, cards, timeUp);
        Apply();
    }

    /// <summary>Shows a notice for a few seconds without blocking any clicks. A new notice replaces the old one.</summary>
    /// <param name="urgent">True for a nurse call.</param>
    public void ShowNotice(string title, string detail, string text, bool urgent)
    {
        EnsureBound();
        if (notice == null)
        {
            return;
        }

        noticeTitle.text = title;
        noticeDetail.text = detail;
        noticeText.text = text;
        notice.EnableInClassList("nightshift-notice--urgent", urgent);
        notice.AddToClassList("nightshift-notice--shown");
        noticeUntil = Time.unscaledTime + noticeSeconds;
    }

    public void HideNotice()
    {
        noticeUntil = 0f;
        notice?.RemoveFromClassList("nightshift-notice--shown");
    }

    /// <summary>Updates the ward clock.</summary>
    /// <param name="elapsed01">How much of the shift has passed, from 0 to 1.</param>
    public void SetClock(string time, float elapsed01)
    {
        lastClock = time;
        lastElapsed = elapsed01;
        ApplyClock();
    }

    /// <summary>Sets the line under the clock. Empty hides it.</summary>
    public void SetStatus(string text, bool urgent)
    {
        lastStatus = text ?? string.Empty;
        lastStatusUrgent = urgent;
        ApplyStatus();
    }

    void ApplyClock()
    {
        if (document == null)
        {
            return;
        }

        if (clockBarTime != null) { clockBarTime.text = lastClock; }
        if (clockBarFill != null)
        {
            clockBarFill.style.width = Length.Percent(Mathf.Clamp01(lastElapsed) * 100f);
            clockBarFill.EnableInClassList("nightshift-clockbar-fill--late", lastElapsed > 0.9f);
        }
    }

    void ApplyStatus()
    {
        if (document == null || clockBarStatus == null)
        {
            return;
        }

        clockBarStatus.text = lastStatus;
        clockBarStatus.style.display = lastStatus.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        clockBarStatus.EnableInClassList("nightshift-clockbar-status--urgent", lastStatusUrgent);
    }

    void Apply()
    {
        EnsureBound();
        if (document == null)
        {
            return;
        }

        pendingView?.Invoke();
    }

    void ApplyBriefing(string title, string text)
    {
        HideNotice();
        if (briefingTitle != null) { briefingTitle.text = title; }
        if (briefingText != null) { briefingText.text = text; }
        summary.style.display = DisplayStyle.None;
        if (clockBar != null) { clockBar.style.display = DisplayStyle.None; }
        SetBriefingVisible(true);
    }

    void ApplyClockOnly(bool onMap, bool offerSummary)
    {
        SetBriefingVisible(false);
        summary.style.display = DisplayStyle.None;
        // The notice sits under the clock, wherever that is
        notice?.EnableInClassList("nightshift-notice--map", onMap);
        if (summaryButton != null) { summaryButton.style.display = offerSummary ? DisplayStyle.Flex : DisplayStyle.None; }
        if (clockBar != null)
        {
            clockBar.EnableInClassList("nightshift-clockbar--map", onMap);
            clockBar.style.display = DisplayStyle.Flex;
        }
    }

    void ApplySummary(string shiftName, int percent, ScoreLevel level, IReadOnlyList<NightCallCard> cards, bool timeUp)
    {
        if (summaryTitle != null) { summaryTitle.text = timeUp ? "Shift over - 06:00" : "Shift complete"; }
        summaryScore.text = $"{shiftName}: {percent}% - {level}";
        summaryList.Clear();
        int handedOver = 0;
        foreach (NightCallCard card in cards)
        {
            if (card.Done) { handedOver++; }
            VisualElement row = BuildCard(card);
            string outcome = card.Done ? $"{card.PatientName}: {card.Percent}% - {card.Level}" : card.Missed ? "Missed call - 0%" : "Not handed over - 0%";
            Label result = new Label(outcome);
            result.AddToClassList("nightshift-call-result");
            if (!card.Done) { result.AddToClassList("nightshift-call-result--missed"); }
            row.Add(result);
            summaryList.Add(row);
        }

        if (summaryCount != null) { summaryCount.text = $"{handedOver} of {cards.Count} calls handed over"; }
        SetBriefingVisible(false);
        if (clockBar != null) { clockBar.style.display = DisplayStyle.None; }
        summary.style.display = DisplayStyle.Flex;
    }

    void SetBriefingVisible(bool visible)
    {
        if (briefing != null) { briefing.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None; }
    }

    static VisualElement BuildCard(NightCallCard card)
    {
        VisualElement element = new VisualElement();
        element.AddToClassList("nightshift-call");
        if (card.Done) { element.AddToClassList("nightshift-call--done"); }

        VisualElement top = new VisualElement();
        top.AddToClassList("nightshift-call-top");
        Label time = new Label(card.Time);
        time.AddToClassList("nightshift-call-time");
        top.Add(time);
        Label bed = new Label(card.Bed);
        bed.AddToClassList("nightshift-call-bed");
        top.Add(bed);
        element.Add(top);

        Label hint = new Label(card.Hint);
        hint.AddToClassList("nightshift-call-hint");
        element.Add(hint);

        Label response = new Label(card.Response);
        response.AddToClassList("nightshift-call-response");
        element.Add(response);
        return element;
    }

    void HandleStart()
    {
        OnStartClicked?.Invoke();
    }

    void HandleRestart()
    {
        OnRestartClicked?.Invoke();
    }

    void HandleClose()
    {
        OnSummaryClosed?.Invoke();
    }

    void HandleSummaryRequest()
    {
        OnSummaryRequested?.Invoke();
    }

    void EnsureBound()
    {
        if (document != null)
        {
            return;
        }

        UIDocument candidate = GetComponent<UIDocument>();
        VisualElement root = candidate != null ? candidate.rootVisualElement : null;
        if (root == null)
        {
            return;
        }

        briefing = root.Q<VisualElement>("nightshift-briefing");
        briefingTitle = root.Q<Label>("nightshift-briefing-title");
        briefingText = root.Q<Label>("nightshift-briefing-text");
        summary = root.Q<VisualElement>("nightshift-summary");
        summaryTitle = root.Q<Label>("nightshift-summary-title");
        summaryScore = root.Q<Label>("nightshift-summary-score");
        summaryCount = root.Q<Label>("nightshift-summary-count");
        clockBar = root.Q<VisualElement>("nightshift-clockbar");
        clockBarTime = root.Q<Label>("nightshift-clockbar-time");
        clockBarFill = root.Q<VisualElement>("nightshift-clockbar-fill");
        clockBarStatus = root.Q<Label>("nightshift-clockbar-status");
        notice = root.Q<VisualElement>("nightshift-notice");
        noticeTitle = root.Q<Label>("nightshift-notice-title");
        noticeDetail = root.Q<Label>("nightshift-notice-detail");
        noticeText = root.Q<Label>("nightshift-notice-text");
        summaryList = root.Q<ScrollView>("nightshift-summary-list")?.contentContainer;
        startButton = root.Q<Button>("nightshift-start");
        restartButton = root.Q<Button>("nightshift-restart");
        closeButton = root.Q<Button>("nightshift-close");
        summaryButton = root.Q<Button>("nightshift-clockbar-summary");
        if (briefing == null || startButton == null || summary == null || summaryList == null || notice == null)
        {
            Debug.LogError("NightShiftScreenUI: the UXML is missing elements.", this);
            return;
        }

        document = candidate;
        startButton.clicked += HandleStart;
        if (restartButton != null) { restartButton.clicked += HandleRestart; }
        if (closeButton != null) { closeButton.clicked += HandleClose; }
        if (summaryButton != null) { summaryButton.clicked += HandleSummaryRequest; }
        GameAudio.RegisterButtonClicks(root);

        briefing.style.display = DisplayStyle.None;
        summary.style.display = DisplayStyle.None;
        if (clockBar != null) { clockBar.style.display = DisplayStyle.None; }
        ApplyClock();
        ApplyStatus();
        pendingView?.Invoke();
    }
}
