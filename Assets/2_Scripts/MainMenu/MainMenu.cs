using System;
using System.Collections;
using FMODUnity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

/// <summary>
/// The main menu: Play, Options, Credits and Quit over the key art. It holds no game logic: Play loads the
/// game scene, Options sets the master volume and full screen, Credits shows a text, Quit closes the game.
/// <para>
/// It is the first scene of the game. <see cref="GameAudio"/> in this scene starts the music, survives the
/// scene change, and the copy in the hospital scene removes itself, so the music carries on without a restart.
/// </para>
/// Escape closes Options or Credits. The Play button is focused first, so the arrow keys and Enter work.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class MainMenu : MonoBehaviour
{
    const string VolumeKey = "NurseTraining.MasterVolume";

    [Tooltip("The scene Play loads. It must be in the build settings.")]
    [SerializeField] string gameScene = "Hospital";
    [Tooltip("Seconds the screen fades to black before the game loads.")]
    [SerializeField] float fadeSeconds = 0.45f;
    [Tooltip("One entry per line of the credits. An empty entry leaves a gap.")]
    [SerializeField] string[] creditLines =
    {
        "Nurse Training",
        "A clinical reasoning game for nursing students.",
        "",
        "Made by the Nurse Training team."
    };

    UIDocument document;
    VisualElement root;
    VisualElement buttons;
    VisualElement dim;
    VisualElement lockup;
    VisualElement optionsPanel;
    VisualElement creditsPanel;
    VisualElement fade;
    Button playButton;
    Button optionsButton;
    Button creditsButton;
    Button quitButton;
    Button optionsBack;
    Button creditsBack;
    Slider volumeSlider;
    Toggle fullscreenToggle;
    Label volumeValue;
    bool starting;
    bool warnedBus;

    void OnEnable()
    {
        EnsureBound();
    }

    // The UIDocument may build its visual tree after this OnEnable, so try again here.
    void Start()
    {
        EnsureBound();
        ApplyVolume(PlayerPrefs.GetFloat(VolumeKey, 100f));
        // One frame later, so the fade-in transitions have a starting state to move from
        StartCoroutine(ShowAfterFrame());
    }

    void OnDisable()
    {
        Unbind();
    }

    IEnumerator ShowAfterFrame()
    {
        yield return null;
        yield return null;
        root?.AddToClassList("menu--ready");
        playButton?.Focus();
        // Once the title has mostly faded in
        yield return new WaitForSecondsRealtime(0.5f);
        lockup?.Q<HeartbeatLine>()?.Begin();
    }

    /// <summary>Fades out and loads the game scene.</summary>
    public void Play()
    {
        if (starting)
        {
            return;
        }

        starting = true;
        StartCoroutine(PlayRoutine());
    }

    IEnumerator PlayRoutine()
    {
        fade?.AddToClassList("menu-fade--on");
        yield return new WaitForSecondsRealtime(fadeSeconds);
        SceneManager.LoadScene(gameScene);
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void ShowPanel(VisualElement panel)
    {
        buttons.style.display = DisplayStyle.None;
        dim.style.display = DisplayStyle.Flex;
        // The panel sits over the title, so fade the title out instead of letting it show half hidden
        if (lockup != null) { lockup.style.opacity = 0.12f; }
        optionsPanel.style.display = panel == optionsPanel ? DisplayStyle.Flex : DisplayStyle.None;
        creditsPanel.style.display = panel == creditsPanel ? DisplayStyle.Flex : DisplayStyle.None;
    }

    void ShowButtons()
    {
        buttons.style.display = DisplayStyle.Flex;
        dim.style.display = DisplayStyle.None;
        if (lockup != null) { lockup.style.opacity = StyleKeyword.Null; }
        optionsPanel.style.display = DisplayStyle.None;
        creditsPanel.style.display = DisplayStyle.None;
        playButton?.Focus();
    }

    void HandleOptions()
    {
        float volume = PlayerPrefs.GetFloat(VolumeKey, 100f);
        volumeSlider.SetValueWithoutNotify(volume);
        volumeValue.text = $"{Mathf.RoundToInt(volume)}%";
        fullscreenToggle.SetValueWithoutNotify(Screen.fullScreen);
        ShowPanel(optionsPanel);
    }

    void HandleVolumeChanged(ChangeEvent<float> evt)
    {
        volumeValue.text = $"{Mathf.RoundToInt(evt.newValue)}%";
        PlayerPrefs.SetFloat(VolumeKey, evt.newValue);
        ApplyVolume(evt.newValue);
    }

    void HandleFullscreenChanged(ChangeEvent<bool> evt)
    {
        Screen.fullScreen = evt.newValue;
    }

    // The master bus scales every sound, music included. A missing bus is reported once and the menu carries on.
    void ApplyVolume(float percent)
    {
        try
        {
            RuntimeManager.GetBus("bus:/").setVolume(Mathf.Clamp01(percent / 100f));
        }
        catch (Exception e)
        {
            if (!warnedBus)
            {
                warnedBus = true;
                Debug.LogWarning($"MainMenu: could not set the master volume: {e.Message}", this);
            }
        }
    }

    void HandleKeyDown(KeyDownEvent evt)
    {
        if (evt.keyCode == KeyCode.Escape && buttons.resolvedStyle.display == DisplayStyle.None)
        {
            ShowButtons();
            evt.StopPropagation();
        }
    }

    void HandleNavigationMove(NavigationMoveEvent evt)
    {
        root.AddToClassList("menu--keyboard");
    }

    void HandlePointerMove(PointerMoveEvent evt)
    {
        root.RemoveFromClassList("menu--keyboard");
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

        root = documentRoot.Q<VisualElement>("menu-root");
        buttons = documentRoot.Q<VisualElement>("menu-buttons");
        dim = documentRoot.Q<VisualElement>("menu-dim");
        lockup = documentRoot.Q<VisualElement>("menu-lockup");
        optionsPanel = documentRoot.Q<VisualElement>("menu-options-panel");
        creditsPanel = documentRoot.Q<VisualElement>("menu-credits-panel");
        fade = documentRoot.Q<VisualElement>("menu-fade");
        playButton = documentRoot.Q<Button>("menu-play");
        optionsButton = documentRoot.Q<Button>("menu-options");
        creditsButton = documentRoot.Q<Button>("menu-credits");
        quitButton = documentRoot.Q<Button>("menu-quit");
        optionsBack = documentRoot.Q<Button>("menu-options-back");
        creditsBack = documentRoot.Q<Button>("menu-credits-back");
        volumeSlider = documentRoot.Q<Slider>("menu-volume");
        volumeValue = documentRoot.Q<Label>("menu-volume-value");
        fullscreenToggle = documentRoot.Q<Toggle>("menu-fullscreen");
        VisualElement credits = documentRoot.Q<VisualElement>("menu-credits-text");
        if (root == null || buttons == null || dim == null || optionsPanel == null || creditsPanel == null || fade == null
            || playButton == null || optionsButton == null || creditsButton == null || quitButton == null
            || optionsBack == null || creditsBack == null || volumeSlider == null || volumeValue == null
            || fullscreenToggle == null || credits == null)
        {
            Debug.LogError("MainMenu: the UXML is missing elements.", this);
            return;
        }

        document = candidate;
        // The lifeline is drawn live over the title picture so it can move
        if (lockup != null && lockup.Q<HeartbeatLine>() == null)
        {
            lockup.Add(new HeartbeatLine());
        }

        // One label per line: a label would run the lines together
        credits.Clear();
        foreach (string line in creditLines)
        {
            bool gap = string.IsNullOrWhiteSpace(line);
            Label label = new Label(gap ? string.Empty : line);
            label.AddToClassList(gap ? "menu-credits-gap" : "menu-credits-line");
            credits.Add(label);
        }

        playButton.clicked += Play;
        optionsButton.clicked += HandleOptions;
        creditsButton.clicked += HandleCredits;
        quitButton.clicked += Quit;
        optionsBack.clicked += ShowButtons;
        creditsBack.clicked += ShowButtons;
        volumeSlider.RegisterValueChangedCallback(HandleVolumeChanged);
        fullscreenToggle.RegisterValueChangedCallback(HandleFullscreenChanged);
        root.focusable = true;
        root.RegisterCallback<KeyDownEvent>(HandleKeyDown);
        root.RegisterCallback<NavigationMoveEvent>(HandleNavigationMove, TrickleDown.TrickleDown);
        root.RegisterCallback<PointerMoveEvent>(HandlePointerMove, TrickleDown.TrickleDown);
        GameAudio.RegisterButtonClicks(documentRoot);
        ShowButtons();
    }

    void HandleCredits()
    {
        ShowPanel(creditsPanel);
    }

    void Unbind()
    {
        if (document == null)
        {
            return;
        }

        playButton.clicked -= Play;
        optionsButton.clicked -= HandleOptions;
        creditsButton.clicked -= HandleCredits;
        quitButton.clicked -= Quit;
        optionsBack.clicked -= ShowButtons;
        creditsBack.clicked -= ShowButtons;
        volumeSlider.UnregisterValueChangedCallback(HandleVolumeChanged);
        fullscreenToggle.UnregisterValueChangedCallback(HandleFullscreenChanged);
        root.UnregisterCallback<KeyDownEvent>(HandleKeyDown);
        root.UnregisterCallback<NavigationMoveEvent>(HandleNavigationMove, TrickleDown.TrickleDown);
        root.UnregisterCallback<PointerMoveEvent>(HandlePointerMove, TrickleDown.TrickleDown);
        GameAudio.UnregisterButtonClicks(document.rootVisualElement);
        document = null;
    }
}
