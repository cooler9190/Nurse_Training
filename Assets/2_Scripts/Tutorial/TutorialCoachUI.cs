using System;
using System.Collections;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The head nurse's tutorial box: a small box with her portrait, name and typed line that sits over the game
/// without blocking it, plus pulsing frames around whatever she is talking about. It holds no game logic:
/// <see cref="TutorialFlow"/> decides what she says and what is highlighted.
/// <para>
/// A highlight target is the name of a UI element in any screen of the scene (for example <c>abcde-bar</c>), or
/// the name of a scene object with a <see cref="Collider2D"/> (for example a room on the ward map). Targets that
/// are hidden get no frame, so a step can name elements of screens that are not open yet. Every screen shares
/// one panel, so the frames line up with the elements they surround.
/// </para>
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class TutorialCoachUI : MonoBehaviour
{
    /// <summary>The box was clicked after the line was fully shown.</summary>
    public event Action OnAdvanceClicked;
    public event Action OnSkipClicked;

    // How often the targets are looked up again, for screens that are rebuilt or objects that are switched on
    const float ResolveSeconds = 0.5f;
    const float HighlightPadding = 6f;
    const float PulsesPerSecond = 1.2f;
    // Targets with one of these classes get their frame inside themselves instead of in the tutorial's layer
    // above every screen, so cards that are drawn later on their screen (a hovered, enlarged card) cover it.
    // "Under" puts the frame below the target's own children, for card hands. "Inside" puts it above them.
    const string FrameUnderClass = "tutorial-highlight-under";
    const string FrameInsideClass = "tutorial-highlight-inside";
    static readonly Color FrameColor = new Color(1f, 214f / 255f, 92f / 255f, 1f);

    [Tooltip("Seconds between each typed character when the speaker has no speed of its own. Lower is faster.")]
    [SerializeField, Range(0.005f, 0.1f)] float defaultTextSpeed = 0.02f;

    UIDocument document;
    VisualElement coach;
    VisualElement portrait;
    VisualElement highlightLayer;
    Label speakerName;
    Label text;
    Label footer;
    Button skipButton;
    SO_Speaker speaker;
    Coroutine typing;
    bool skipRequested;
    bool warnedInvalidVoice;

    readonly List<string> targetNames = new List<string>();
    readonly List<VisualElement> targetElements = new List<VisualElement>();
    readonly List<Collider2D> targetColliders = new List<Collider2D>();
    readonly List<VisualElement> frames = new List<VisualElement>();
    readonly Dictionary<VisualElement, VisualElement> hostedFrames = new Dictionary<VisualElement, VisualElement>();
    readonly List<VisualElement> staleHosts = new List<VisualElement>();
    float nextResolve;

    /// <summary>True while a line is still being typed.</summary>
    public bool IsTyping => typing != null;

    void OnEnable()
    {
        EnsureBound();
    }

    // The UIDocument may build its visual tree after this OnEnable, so try again here.
    void Start()
    {
        EnsureBound();
    }

    void OnDisable()
    {
        StopAllCoroutines();
        typing = null;
        ClearHostedFrames();
        if (coach != null) { coach.UnregisterCallback<PointerDownEvent>(HandlePointerDown); }
        if (skipButton != null) { skipButton.clicked -= HandleSkip; }
        if (document != null) { GameAudio.UnregisterButtonClicks(document.rootVisualElement); }
        document = null;
    }

    void Update()
    {
        if (document == null || targetNames.Count == 0)
        {
            return;
        }

        if (Time.unscaledTime >= nextResolve)
        {
            ResolveTargets();
        }

        UpdateFrames();
    }

    /// <summary>Shows the box for <paramref name="who"/>, with no line yet.</summary>
    public void Show(SO_Speaker who)
    {
        EnsureBound();
        if (coach == null)
        {
            return;
        }

        speaker = who;
        speakerName.text = speaker != null ? speaker.displayName : "Head nurse";
        Sprite sprite = speaker != null ? speaker.portrait : null;
        portrait.style.backgroundImage = sprite != null ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
        portrait.style.display = sprite != null ? DisplayStyle.Flex : DisplayStyle.None;
        text.text = string.Empty;
        SetFooter(null, false);
        coach.style.display = DisplayStyle.Flex;
    }

    /// <summary>Hides the box and every highlight.</summary>
    public void Hide()
    {
        StopTyping();
        SetHighlights(null);
        if (coach != null)
        {
            coach.style.display = DisplayStyle.None;
        }
    }

    /// <summary>
    /// The box in screen pixels, measured from the top-left like IMGUI, so on-screen GUI drawn above every
    /// UI Toolkit screen can keep clear of it. False while the box is hidden.
    /// </summary>
    public bool TryGetScreenRect(out Rect rect)
    {
        rect = default;
        if (coach == null || coach.panel == null || coach.resolvedStyle.display == DisplayStyle.None)
        {
            return false;
        }

        Rect bound = coach.worldBound;
        float panelWidth = coach.panel.visualTree.layout.width;
        if (float.IsNaN(bound.width) || float.IsNaN(panelWidth) || panelWidth < 1f || bound.width < 1f)
        {
            return false;
        }

        float scale = Screen.width / panelWidth;
        rect = new Rect(bound.x * scale, bound.y * scale, bound.width * scale, bound.height * scale);
        return true;
    }

    public void SetPlacement(TutorialCoachPlacement placement)
    {
        coach?.EnableInClassList("tutorial-coach--left", placement == TutorialCoachPlacement.Left);
    }

    /// <summary>Types out a line in the speaker's voice. Clicking the box shows the rest at once.</summary>
    public void ShowLine(string line)
    {
        EnsureBound();
        if (text == null)
        {
            return;
        }

        StopTyping();
        SetFooter(null, false);
        typing = StartCoroutine(TypeLine(line ?? string.Empty));
    }

    /// <summary>The line under the text. <paramref name="isTask"/> marks it as something the player has to do.</summary>
    public void SetFooter(string line, bool isTask)
    {
        if (footer == null)
        {
            return;
        }

        footer.text = line ?? string.Empty;
        footer.EnableInClassList("tutorial-footer-text--task", isTask);
    }

    /// <summary>Replaces the highlighted targets. Null or empty removes every highlight.</summary>
    public void SetHighlights(IReadOnlyList<string> names)
    {
        targetNames.Clear();
        for (int i = 0; names != null && i < names.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                targetNames.Add(names[i].Trim());
            }
        }

        targetElements.Clear();
        targetColliders.Clear();
        ClearHostedFrames();
        nextResolve = 0f;
        for (int i = 0; i < frames.Count; i++)
        {
            frames[i].style.display = DisplayStyle.None;
        }
    }

    // Finds every UI element and scene object that goes by one of the target names
    void ResolveTargets()
    {
        nextResolve = Time.unscaledTime + ResolveSeconds;
        targetElements.Clear();
        targetColliders.Clear();
        UIDocument[] documents = FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude);
        foreach (string targetName in targetNames)
        {
            bool found = false;
            foreach (UIDocument other in documents)
            {
                if (other == document || other.rootVisualElement == null)
                {
                    continue;
                }

                foreach (VisualElement element in other.rootVisualElement.Query<VisualElement>(targetName).ToList())
                {
                    targetElements.Add(element);
                    found = true;
                }
            }

            if (found)
            {
                continue;
            }

            GameObject sceneObject = GameObject.Find(targetName);
            Collider2D collider = sceneObject != null ? sceneObject.GetComponentInChildren<Collider2D>() : null;
            if (collider != null)
            {
                targetColliders.Add(collider);
            }
        }

        // Targets that were rebuilt or are no longer named take their frame with them
        staleHosts.Clear();
        foreach (VisualElement host in hostedFrames.Keys)
        {
            if (!targetElements.Contains(host))
            {
                staleHosts.Add(host);
            }
        }

        foreach (VisualElement host in staleHosts)
        {
            hostedFrames[host].RemoveFromHierarchy();
            hostedFrames.Remove(host);
        }
    }

    void UpdateFrames()
    {
        int used = 0;
        foreach (VisualElement element in targetElements)
        {
            bool under = element.ClassListContains(FrameUnderClass);
            if (under || element.ClassListContains(FrameInsideClass))
            {
                PlaceHostedFrame(element, under);
            }
            else if (IsShown(element))
            {
                PlaceFrame(used++, element.worldBound);
            }
        }

        Camera camera = Camera.main;
        foreach (Collider2D collider in targetColliders)
        {
            if (collider != null && collider.isActiveAndEnabled && camera != null && TryGetPanelRect(collider.bounds, camera, out Rect rect))
            {
                PlaceFrame(used++, rect);
            }
        }

        for (int i = used; i < frames.Count; i++)
        {
            frames[i].style.display = DisplayStyle.None;
        }

        float pulse = 0.5f + (0.5f * Mathf.Sin(Time.unscaledTime * PulsesPerSecond * Mathf.PI * 2f));
        float opacity = 0.45f + (0.55f * pulse);
        highlightLayer.style.opacity = opacity;
        foreach (VisualElement frame in hostedFrames.Values)
        {
            frame.style.opacity = opacity;
        }
    }

    // The frame lies just inside the host's edges, since a scroll view would clip anything outside them.
    // It is styled here because the host's screen does not load the tutorial's style sheet.
    void PlaceHostedFrame(VisualElement host, bool under)
    {
        if (!hostedFrames.TryGetValue(host, out VisualElement frame))
        {
            frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.position = Position.Absolute;
            frame.style.left = 0f;
            frame.style.top = 0f;
            frame.style.right = 0f;
            frame.style.bottom = 0f;
            frame.style.borderTopWidth = 4f;
            frame.style.borderRightWidth = 4f;
            frame.style.borderBottomWidth = 4f;
            frame.style.borderLeftWidth = 4f;
            frame.style.borderTopColor = FrameColor;
            frame.style.borderRightColor = FrameColor;
            frame.style.borderBottomColor = FrameColor;
            frame.style.borderLeftColor = FrameColor;
            frame.style.borderTopLeftRadius = 10f;
            frame.style.borderTopRightRadius = 10f;
            frame.style.borderBottomLeftRadius = 10f;
            frame.style.borderBottomRightRadius = 10f;
            hostedFrames.Add(host, frame);
        }

        // Clearing the host's children removes the frame too, and new children are added after it
        bool attached = frame.hierarchy.parent == host;
        if (under)
        {
            if (!attached)
            {
                host.hierarchy.Insert(0, frame);
            }
            else if (host.hierarchy.IndexOf(frame) != 0)
            {
                frame.SendToBack();
            }
        }
        else if (!attached)
        {
            host.hierarchy.Add(frame);
        }
        else if (host.hierarchy.IndexOf(frame) != host.hierarchy.childCount - 1)
        {
            frame.BringToFront();
        }
    }

    void ClearHostedFrames()
    {
        foreach (VisualElement frame in hostedFrames.Values)
        {
            frame.RemoveFromHierarchy();
        }

        hostedFrames.Clear();
    }

    void PlaceFrame(int index, Rect world)
    {
        while (frames.Count <= index)
        {
            VisualElement frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.AddToClassList("tutorial-highlight");
            highlightLayer.Add(frame);
            frames.Add(frame);
        }

        Vector2 position = highlightLayer.WorldToLocal(world.position);
        VisualElement placed = frames[index];
        placed.style.left = position.x - HighlightPadding;
        placed.style.top = position.y - HighlightPadding;
        placed.style.width = world.width + (HighlightPadding * 2f);
        placed.style.height = world.height + (HighlightPadding * 2f);
        placed.style.display = DisplayStyle.Flex;
    }

    // Hidden, faded out, or inside a parent that has been closed to nothing (like the patient file)
    static bool IsShown(VisualElement element)
    {
        if (element == null || element.panel == null)
        {
            return false;
        }

        for (VisualElement current = element; current != null; current = current.parent)
        {
            IResolvedStyle resolved = current.resolvedStyle;
            Rect bound = current.worldBound;
            if (resolved.display == DisplayStyle.None || resolved.visibility == Visibility.Hidden || resolved.opacity < 0.05f
                || float.IsNaN(bound.width) || float.IsNaN(bound.height) || bound.width < 1f || bound.height < 1f)
            {
                return false;
            }
        }

        return true;
    }

    bool TryGetPanelRect(Bounds bounds, Camera camera, out Rect rect)
    {
        rect = default;
        IPanel panel = highlightLayer.panel;
        if (panel == null)
        {
            return false;
        }

        Vector2 a = RuntimePanelUtils.CameraTransformWorldToPanel(panel, bounds.min, camera);
        Vector2 b = RuntimePanelUtils.CameraTransformWorldToPanel(panel, bounds.max, camera);
        rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        return rect.width >= 1f && rect.height >= 1f;
    }

    IEnumerator TypeLine(string line)
    {
        string full = line.Trim();
        float delay = speaker != null ? speaker.textSpeed : defaultTextSpeed;
        int blipInterval = speaker != null ? Mathf.Max(1, speaker.charactersPerVoiceBlip) : 1;
        skipRequested = false;
        text.text = string.Empty;
        for (int i = 0; i < full.Length; i++)
        {
            if (skipRequested)
            {
                break;
            }

            text.text = full.Substring(0, i + 1);
            yield return new WaitForSecondsRealtime(delay);
            if (speaker != null && i % blipInterval == 0)
            {
                PlayVoiceBlip();
            }
        }

        text.text = full;
        skipRequested = false;
        typing = null;
    }

    void StopTyping()
    {
        if (typing != null)
        {
            StopCoroutine(typing);
            typing = null;
        }
    }

    // A speaker without a voice event stays silent
    void PlayVoiceBlip()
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
                Debug.LogError($"TutorialCoachUI: FMOD dialogue event on '{speaker.name}' is invalid. Check the assigned event.", this);
            }

            return;
        }

        blip.setPitch(speaker.dialoguePitch);
        blip.start();
        blip.release();
    }

    void HandlePointerDown(PointerDownEvent evt)
    {
        if (evt.button != (int)MouseButton.LeftMouse || evt.target == skipButton)
        {
            return;
        }

        if (typing != null)
        {
            skipRequested = true;
        }
        else
        {
            OnAdvanceClicked?.Invoke();
        }
    }

    void HandleSkip()
    {
        OnSkipClicked?.Invoke();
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

        coach = root.Q<VisualElement>("tutorial-coach");
        portrait = root.Q<VisualElement>("tutorial-portrait");
        highlightLayer = root.Q<VisualElement>("tutorial-highlights");
        speakerName = root.Q<Label>("tutorial-name");
        text = root.Q<Label>("tutorial-text");
        footer = root.Q<Label>("tutorial-footer-text");
        skipButton = root.Q<Button>("tutorial-skip");
        if (coach == null || portrait == null || highlightLayer == null || speakerName == null || text == null || footer == null)
        {
            Debug.LogError("TutorialCoachUI: the UXML is missing elements.", this);
            coach = null;
            return;
        }

        document = candidate;
        coach.RegisterCallback<PointerDownEvent>(HandlePointerDown);
        if (skipButton != null) { skipButton.clicked += HandleSkip; }
        GameAudio.RegisterButtonClicks(root);
        coach.style.display = DisplayStyle.None;
    }
}
