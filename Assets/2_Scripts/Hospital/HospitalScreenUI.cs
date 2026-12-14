using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The ward map: one card per room, a hint bar along the bottom and a short notice at the top. A card can show a
/// portrait with a timer ring around it, and pulses while its room is calling. It holds no game logic:
/// <see cref="HospitalRoomPicker"/> decides what each card shows and reacts to the clicks.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class HospitalScreenUI : MonoBehaviour
{
    const string OfficeButtonName = "office-button";
    static readonly string[] ButtonNames = { "room-1-button", "room-2-button", OfficeButtonName };

    /// <summary>A patient room's card was clicked, by the name of the card (e.g. Room1).</summary>
    public event Action<string> OnRoomClicked;
    /// <summary>The head nurse's office card was clicked.</summary>
    public event Action OnOfficeClicked;

    [Tooltip("How many times a calling room pulses each second.")]
    [SerializeField] float pulsesPerSecond = 1.5f;

    class CardState
    {
        public Sprite Portrait;
        public bool Calling;
        public float Timer = -1f;
    }

    class CardView
    {
        public string Name;
        public Button Button;
        public Action Clicked;
        public VisualElement Profile;
        public VisualElement Portrait;
        public VisualElement Glow;
        public VisualElement Select;
        public RadialTimer Timer;
        public Sprite ShownPortrait;
        public bool PortraitApplied;
        public bool Hovered;
    }

    readonly Dictionary<string, CardState> states = new Dictionary<string, CardState>();
    readonly List<CardView> views = new List<CardView>();
    UIDocument document;
    Label notice;
    Label hint;
    string hintText = string.Empty;
    float noticeUntil;
    bool blocked;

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
        // The map is switched off during an examination, and the UIDocument rebuilds its tree when it comes back
        EnsureBound();
        if (document == null)
        {
            return;
        }

        if (noticeUntil > 0f && Time.unscaledTime >= noticeUntil)
        {
            HideNotice();
        }

        float pulse = 0.5f + (0.5f * Mathf.Sin(Time.unscaledTime * pulsesPerSecond * Mathf.PI * 2f));
        foreach (CardView view in views)
        {
            ApplyCard(view, pulse);
        }
    }

    void OnDisable()
    {
        Unbind();
    }

    /// <summary>
    /// Sets what a card shows. <paramref name="portrait"/> empty hides the portrait and its ring;
    /// <paramref name="timer01"/> below 0 shows the portrait without a ring.
    /// </summary>
    public void SetCard(string cardName, Sprite portrait, bool calling, float timer01)
    {
        if (string.IsNullOrEmpty(cardName))
        {
            return;
        }

        if (!states.TryGetValue(cardName, out CardState state))
        {
            state = new CardState();
            states.Add(cardName, state);
        }

        state.Portrait = portrait;
        state.Calling = calling;
        state.Timer = timer01;
    }

    /// <summary>Sets the line along the bottom. Empty hides it.</summary>
    public void SetHint(string text)
    {
        hintText = text ?? string.Empty;
        ApplyHint();
    }

    /// <summary>Shows a message at the top for a few seconds. A new message replaces the old one.</summary>
    public void ShowNotice(string message, float seconds)
    {
        EnsureBound();
        if (notice == null)
        {
            return;
        }

        notice.text = message;
        notice.AddToClassList("hospital-notice--shown");
        noticeUntil = Time.unscaledTime + seconds;
    }

    public void HideNotice()
    {
        noticeUntil = 0f;
        notice?.RemoveFromClassList("hospital-notice--shown");
    }

    /// <summary>True while another screen covers the map: the cards cannot be hovered or clicked.</summary>
    public void SetBlocked(bool value)
    {
        if (blocked == value)
        {
            return;
        }

        blocked = value;
        ApplyBlocked();
        ApplyHint();
    }

    void ApplyCard(CardView view, float pulse)
    {
        states.TryGetValue(view.Name, out CardState state);
        Sprite portrait = state != null ? state.Portrait : null;
        bool calling = state != null && state.Calling;
        float timer = state != null ? state.Timer : -1f;

        view.Profile?.EnableInClassList("timer-profile--shown", portrait != null);
        if (view.Portrait != null && (!view.PortraitApplied || view.ShownPortrait != portrait))
        {
            view.Portrait.style.backgroundImage = portrait != null ? new StyleBackground(portrait) : new StyleBackground(StyleKeyword.None);
            view.ShownPortrait = portrait;
            view.PortraitApplied = true;
        }

        if (view.Timer != null)
        {
            view.Timer.style.display = timer >= 0f ? DisplayStyle.Flex : DisplayStyle.None;
            view.Timer.Value = timer;
            view.Timer.Pulse = pulse;
        }

        if (view.Glow != null)
        {
            view.Glow.style.opacity = calling ? 0.2f + (0.6f * pulse) : 0f;
        }

        if (view.Select != null)
        {
            view.Select.style.opacity = view.Hovered && !blocked ? 1f : calling ? pulse : 0f;
        }
    }

    void ApplyHint()
    {
        if (hint == null)
        {
            return;
        }

        hint.text = hintText;
        hint.style.display = hintText.Length > 0 && !blocked ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void ApplyBlocked()
    {
        foreach (CardView view in views)
        {
            if (view.Button != null)
            {
                view.Button.pickingMode = blocked ? PickingMode.Ignore : PickingMode.Position;
            }

            if (blocked)
            {
                view.Hovered = false;
            }
        }
    }

    void HandleClick(string cardName, bool office)
    {
        if (blocked)
        {
            return;
        }

        if (office)
        {
            OnOfficeClicked?.Invoke();
        }
        else
        {
            OnRoomClicked?.Invoke(cardName);
        }
    }

    static void HandlePointerEnter(PointerEnterEvent evt, CardView view)
    {
        view.Hovered = true;
    }

    static void HandlePointerLeave(PointerLeaveEvent evt, CardView view)
    {
        view.Hovered = false;
    }

    void EnsureBound()
    {
        if (document != null)
        {
            // Elements that left the panel belong to a tree the UIDocument has since replaced
            if (views.Count == 0 || views[0].Button.panel != null)
            {
                return;
            }

            Unbind();
        }

        UIDocument candidate = GetComponent<UIDocument>();
        VisualElement root = candidate != null ? candidate.rootVisualElement : null;
        if (root == null || root.childCount == 0)
        {
            return;
        }

        views.Clear();
        foreach (string buttonName in ButtonNames)
        {
            Button button = root.Q<Button>(buttonName);
            VisualElement card = button != null ? button.parent : null;
            if (card == null)
            {
                Debug.LogError($"HospitalScreenUI: the UXML has no button named {buttonName}.", this);
                continue;
            }

            CardView view = new CardView
            {
                Name = card.name,
                Button = button,
                Profile = card.Q<VisualElement>("TimerProfile"),
                Portrait = card.Q<VisualElement>("portrait"),
                Glow = card.Q<VisualElement>("call-glow"),
                Select = card.Q<VisualElement>("select-ring"),
                Timer = new RadialTimer()
            };

            VisualElement slot = card.Q<VisualElement>("timer-ring-slot");
            if (slot != null)
            {
                view.Timer.style.flexGrow = 1f;
                slot.Add(view.Timer);
            }

            bool office = buttonName == OfficeButtonName;
            string cardName = view.Name;
            view.Clicked = () => HandleClick(cardName, office);
            button.clicked += view.Clicked;
            button.RegisterCallback<PointerEnterEvent, CardView>(HandlePointerEnter, view);
            button.RegisterCallback<PointerLeaveEvent, CardView>(HandlePointerLeave, view);
            views.Add(view);
        }

        notice = root.Q<Label>("hospital-notice");
        hint = root.Q<Label>("hospital-hint");
        document = candidate;
        GameAudio.RegisterButtonClicks(root);
        HideNotice();
        ApplyBlocked();
        ApplyHint();
    }

    void Unbind()
    {
        foreach (CardView view in views)
        {
            if (view.Button == null)
            {
                continue;
            }

            view.Button.clicked -= view.Clicked;
            view.Button.UnregisterCallback<PointerEnterEvent, CardView>(HandlePointerEnter);
            view.Button.UnregisterCallback<PointerLeaveEvent, CardView>(HandlePointerLeave);
            view.Timer?.RemoveFromHierarchy();
        }

        views.Clear();
        if (document != null) { GameAudio.UnregisterButtonClicks(document.rootVisualElement); }
        document = null;
        notice = null;
        hint = null;
    }
}
