using System;
using System.Collections;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Plays visual novel style cutscenes (<see cref="SO_Cutscene"/>) on a full-screen overlay, such as the intro
/// and the tutorial at the start of the game.
/// <para>
/// How it works: each line shows its speaker's name and portrait (a speaker without one keeps the last
/// portrait up, a narrator line hides it), is typed out letter by letter and voiced
/// with the speaker's FMOD event, the same way the patient interview does it. Clicking the dialogue box while
/// a line is typing shows it in full; clicking again moves on. Skip ends every remaining cutscene at once.
/// The overlay sits above the other screens and takes all clicks, so nothing underneath can be used until it
/// closes. The cutscenes in <c>playOnStart</c> play one after another when the scene starts.
/// </para>
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class CutscenePlayer : MonoBehaviour
{
    public event Action OnCutsceneStarted;
    /// <summary>Raised when the overlay closes, after the last line or when the player skips.</summary>
    public event Action OnCutsceneEnded;

    [Tooltip("Played in order when the scene starts, e.g. the intro and then the tutorial.")]
    [SerializeField] List<SO_Cutscene> playOnStart = new List<SO_Cutscene>();
    [Tooltip("Scales every speaker's text speed. 1 uses the speaker's own speed, 2 types twice as slowly, 0.5 twice as fast.")]
    [SerializeField, Range(0.25f, 4f)] float textSpeedMultiplier = 1f;
    [Tooltip("Seconds between each typed character of narrator lines. Lower is faster.")]
    [SerializeField, Range(0.005f, 0.1f)] float narratorTextSpeed = 0.02f;

    UIDocument document;
    VisualElement root;
    VisualElement background;
    VisualElement portrait;
    VisualElement dialogue;
    VisualElement nameplate;
    Label speakerName;
    Label dialogueText;
    Label continueHint;
    Button skipButton;

    bool isPlaying;
    bool advanceRequested;
    bool warnedInvalidVoice;
    Coroutine routine;
    Action onComplete;

    public bool IsPlaying => isPlaying;

    void OnEnable()
    {
        EnsureBound();
    }

    // The UIDocument may build its visual tree after this OnEnable, so try again here.
    void Start()
    {
        EnsureBound();
        if (playOnStart.Count > 0)
        {
            Play(playOnStart);
        }
    }

    void OnDisable()
    {
        StopAllCoroutines();
        routine = null;
        isPlaying = false;
        onComplete = null;
        Unbind();
    }

    /// <summary>Plays one cutscene, then calls <paramref name="onComplete"/>.</summary>
    public void Play(SO_Cutscene cutscene, Action onComplete = null)
    {
        Play(new List<SO_Cutscene> { cutscene }, onComplete);
    }

    /// <summary>
    /// Plays <paramref name="cutscenes"/> one after another, then calls <paramref name="onComplete"/>.
    /// A cutscene that is already playing is ended first, as if it had been skipped.
    /// </summary>
    public void Play(IReadOnlyList<SO_Cutscene> cutscenes, Action onComplete = null)
    {
        EnsureBound();
        if (document == null)
        {
            Debug.LogError("CutscenePlayer: the cutscene UI is not ready.", this);
            onComplete?.Invoke();
            return;
        }

        if (isPlaying)
        {
            Skip();
        }

        this.onComplete = onComplete;
        isPlaying = true;
        advanceRequested = false;
        warnedInvalidVoice = false;
        SetSpeakerName(null);
        dialogueText.text = string.Empty;
        SetContinueHintVisible(false);
        SetPortrait(null);
        SetBackground(null);
        root.style.display = DisplayStyle.Flex;
        OnCutsceneStarted?.Invoke();
        routine = StartCoroutine(PlayRoutine(cutscenes));
    }

    /// <summary>Ends every remaining line and closes the overlay.</summary>
    public void Skip()
    {
        if (!isPlaying)
        {
            return;
        }

        if (routine != null)
        {
            StopCoroutine(routine);
        }

        Finish();
    }

    /// <summary>
    /// Types each line with its speaker's name, portrait and voice. Every line waits for a click before the
    /// next one, the last one too, so the player can read it before the overlay closes.
    /// </summary>
    IEnumerator PlayRoutine(IReadOnlyList<SO_Cutscene> cutscenes)
    {
        bool waitBeforeNext = false;
        for (int c = 0; cutscenes != null && c < cutscenes.Count; c++)
        {
            SO_Cutscene cutscene = cutscenes[c];
            if (cutscene == null || cutscene.lines == null)
            {
                continue;
            }

            bool backgroundShown = false;
            for (int i = 0; i < cutscene.lines.Count; i++)
            {
                CutsceneLine line = cutscene.lines[i];
                if (line == null || !line.HasText)
                {
                    continue;
                }

                if (waitBeforeNext)
                {
                    yield return WaitForClick();
                }

                // Changed only once the previous cutscene's last line has been read
                if (!backgroundShown)
                {
                    SetBackground(cutscene.background);
                    SetPortrait(null);
                    backgroundShown = true;
                }

                SetSpeakerName(line.speaker != null ? line.speaker.displayName : null);
                // A speaker without a portrait, such as the player, keeps the last portrait on screen
                if (line.Portrait != null || line.speaker == null)
                {
                    SetPortrait(line.Portrait);
                }
                yield return TypeLine(line);
                waitBeforeNext = true;
            }
        }

        if (waitBeforeNext)
        {
            yield return WaitForClick();
        }

        Finish();
    }

    IEnumerator WaitForClick()
    {
        advanceRequested = false;
        SetContinueHintVisible(true);
        while (!advanceRequested)
        {
            yield return null;
        }

        advanceRequested = false;
        SetContinueHintVisible(false);
    }

    /// <summary>
    /// Typewriter effect using realtime timing, so it still works when the game is paused. A click shows the
    /// full line immediately. A voiced line plays a blip every <see cref="SO_Speaker.charactersPerVoiceBlip"/>
    /// characters, so the sound follows the text speed.
    /// </summary>
    IEnumerator TypeLine(CutsceneLine line)
    {
        string text = line.text.Trim();
        SO_Speaker speaker = line.speaker;
        float characterDelay = (speaker != null ? speaker.textSpeed : narratorTextSpeed) * textSpeedMultiplier;
        int blipInterval = speaker != null ? Mathf.Max(1, speaker.charactersPerVoiceBlip) : 1;
        advanceRequested = false;
        dialogueText.text = string.Empty;

        for (int i = 0; i < text.Length; i++)
        {
            if (advanceRequested)
            {
                break;
            }

            dialogueText.text = text.Substring(0, i + 1);
            yield return new WaitForSecondsRealtime(characterDelay);

            if (speaker != null && i % blipInterval == 0)
            {
                PlayVoiceBlip(speaker);
            }
        }

        dialogueText.text = text;
        advanceRequested = false;
    }

    /// <summary>
    /// Plays one short, fire-and-forget instance of the speaker's dialogue event. A speaker without an event
    /// stays silent. An invalid event is reported only once per cutscene so the console isn't flooded.
    /// </summary>
    void PlayVoiceBlip(SO_Speaker speaker)
    {
        if (speaker.dialogueEvent.IsNull)
        {
            return;
        }

        EventInstance blip = RuntimeManager.CreateInstance(speaker.dialogueEvent);
        if (!blip.isValid())
        {
            if (!warnedInvalidVoice)
            {
                warnedInvalidVoice = true;
                Debug.LogError($"CutscenePlayer: FMOD dialogue event on '{speaker.name}' is invalid. Check the assigned event.", this);
            }

            return;
        }

        blip.setPitch(speaker.dialoguePitch);
        blip.start();
        blip.release();
    }

    void Finish()
    {
        routine = null;
        isPlaying = false;
        SetContinueHintVisible(false);
        if (root != null)
        {
            root.style.display = DisplayStyle.None;
        }

        Action complete = onComplete;
        onComplete = null;
        OnCutsceneEnded?.Invoke();
        complete?.Invoke();
    }

    /// <summary>Shows the name plate with <paramref name="name"/>, or hides it for a narrator line.</summary>
    void SetSpeakerName(string name)
    {
        bool hasName = !string.IsNullOrWhiteSpace(name);
        speakerName.text = hasName ? name : string.Empty;
        if (nameplate != null)
        {
            nameplate.style.display = hasName ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    void SetPortrait(Sprite sprite)
    {
        if (portrait == null)
        {
            return;
        }

        portrait.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
        portrait.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void SetBackground(Sprite sprite)
    {
        if (background != null)
        {
            background.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
        }
    }

    void SetContinueHintVisible(bool visible)
    {
        if (continueHint != null)
        {
            continueHint.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    void HandleDialoguePointerDown(PointerDownEvent evt)
    {
        if (isPlaying && evt.button == (int)MouseButton.LeftMouse)
        {
            advanceRequested = true;
        }
    }

    void EnsureBound()
    {
        if (document != null)
        {
            return;
        }

        UIDocument candidate = GetComponent<UIDocument>();
        VisualElement documentRoot = candidate != null ? candidate.rootVisualElement : null;
        if (documentRoot == null)
        {
            return;
        }

        root = documentRoot.Q<VisualElement>("cutscene-root");
        background = documentRoot.Q<VisualElement>("cutscene-background");
        portrait = documentRoot.Q<VisualElement>("cutscene-portrait");
        dialogue = documentRoot.Q<VisualElement>("cutscene-dialogue");
        nameplate = documentRoot.Q<VisualElement>("cutscene-nameplate");
        speakerName = documentRoot.Q<Label>("cutscene-name");
        dialogueText = documentRoot.Q<Label>("cutscene-text");
        continueHint = documentRoot.Q<Label>("cutscene-continue");
        skipButton = documentRoot.Q<Button>("cutscene-skip");
        if (root == null || dialogue == null || speakerName == null || dialogueText == null)
        {
            Debug.LogError("CutscenePlayer: the UXML is missing elements.", this);
            return;
        }

        document = candidate;
        dialogue.RegisterCallback<PointerDownEvent>(HandleDialoguePointerDown);
        if (skipButton != null) { skipButton.clicked += Skip; }
        GameAudio.RegisterButtonClicks(documentRoot);
        root.style.display = isPlaying ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void Unbind()
    {
        if (document == null)
        {
            return;
        }

        dialogue?.UnregisterCallback<PointerDownEvent>(HandleDialoguePointerDown);
        if (skipButton != null) { skipButton.clicked -= Skip; }
        GameAudio.UnregisterButtonClicks(document.rootVisualElement);
        document = null;
    }
}
