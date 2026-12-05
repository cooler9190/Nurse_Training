using System;
using System.Collections;
using System.Collections.Generic;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// The head nurse's office screen: her portrait, a dialogue box where her lines are typed out, and a list of
/// choices for the player. It holds no game logic: <see cref="HeadNurse"/> decides what she says and offers,
/// and reacts to <see cref="OnChoiceClicked"/> and <see cref="OnLineFinished"/>.
/// <para>
/// It looks like the patient interview and uses the same stylesheet for the dialogue box and the choice buttons.
/// A line is typed out letter by letter with the speaker's voice; clicking the dialogue box shows the rest at once.
/// </para>
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class HeadNurseOfficeUI : MonoBehaviour
{
    /// <summary>A choice was clicked. Passes its place in the list.</summary>
    public event Action<int> OnChoiceClicked;
    /// <summary>The last letter of the current line has been typed, or the player showed it in full.</summary>
    public event Action OnLineFinished;

    UIDocument document;
    VisualElement root;
    VisualElement portrait;
    Label portraitLabel;
    Label speakerName;
    Label dialogueText;
    Label note;
    VisualElement choiceList;
    VisualElement dialogue;
    Coroutine typing;
    bool skipRequested;
    bool warnedInvalidVoice;

    public bool IsOpen { get; private set; }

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
        if (dialogue != null) { dialogue.UnregisterCallback<PointerDownEvent>(HandleDialoguePointerDown); }
        if (document != null) { GameAudio.UnregisterButtonClicks(document.rootVisualElement); }
        document = null;
        IsOpen = false;
    }

    /// <summary>Shows the office. <paramref name="portraitSprite"/> can be empty for a plain placeholder.</summary>
    public void Open(Sprite portraitSprite, string nurseName)
    {
        EnsureBound();
        if (root == null)
        {
            return;
        }

        portrait.style.backgroundImage = portraitSprite != null ? new StyleBackground(portraitSprite) : new StyleBackground(StyleKeyword.None);
        portraitLabel.text = nurseName;
        portraitLabel.style.display = portraitSprite != null ? DisplayStyle.None : DisplayStyle.Flex;
        speakerName.text = string.Empty;
        dialogueText.text = string.Empty;
        SetChoices(null);
        root.style.display = DisplayStyle.Flex;
        IsOpen = true;
    }

    public void Close()
    {
        StopTyping();
        if (root != null)
        {
            root.style.display = DisplayStyle.None;
        }

        IsOpen = false;
    }

    /// <summary>Types out a line. <paramref name="speaker"/> sets the name, the typing speed and the voice.</summary>
    public void ShowLine(SO_Speaker speaker, string text)
    {
        EnsureBound();
        if (root == null)
        {
            return;
        }

        StopTyping();
        speakerName.text = speaker != null ? speaker.displayName : string.Empty;
        typing = StartCoroutine(TypeLine(speaker, text ?? string.Empty));
    }

    /// <summary>Replaces the choices. Null or empty removes them.</summary>
    public void SetChoices(IReadOnlyList<string> labels)
    {
        if (choiceList == null)
        {
            return;
        }

        choiceList.Clear();
        for (int i = 0; labels != null && i < labels.Count; i++)
        {
            int index = i;
            Button button = new Button(() => OnChoiceClicked?.Invoke(index)) { text = labels[i] };
            button.AddToClassList("question-button");
            button.style.whiteSpace = WhiteSpace.Normal;
            button.style.height = StyleKeyword.Auto;
            button.style.minHeight = 70;
            choiceList.Add(button);
        }
    }

    /// <summary>The small line under the choices.</summary>
    public void SetNote(string text)
    {
        EnsureBound();
        if (note != null)
        {
            note.text = text ?? string.Empty;
            note.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }

    void StopTyping()
    {
        if (typing != null)
        {
            StopCoroutine(typing);
            typing = null;
        }
    }

    IEnumerator TypeLine(SO_Speaker speaker, string line)
    {
        string text = line.Trim();
        float delay = speaker != null ? speaker.textSpeed : 0.02f;
        int blipInterval = speaker != null ? Mathf.Max(1, speaker.charactersPerVoiceBlip) : 1;
        skipRequested = false;
        dialogueText.text = string.Empty;
        for (int i = 0; i < text.Length; i++)
        {
            if (skipRequested)
            {
                break;
            }

            dialogueText.text = text.Substring(0, i + 1);
            yield return new WaitForSecondsRealtime(delay);
            if (speaker != null && i % blipInterval == 0)
            {
                PlayVoiceBlip(speaker);
            }
        }

        dialogueText.text = text;
        skipRequested = false;
        typing = null;
        OnLineFinished?.Invoke();
    }

    // A speaker without a voice event stays silent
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
                Debug.LogError($"HeadNurseOfficeUI: FMOD dialogue event on '{speaker.name}' is invalid. Check the assigned event.", this);
            }

            return;
        }

        blip.setPitch(speaker.dialoguePitch);
        blip.start();
        blip.release();
    }

    void HandleDialoguePointerDown(PointerDownEvent evt)
    {
        if (typing != null)
        {
            skipRequested = true;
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

        root = documentRoot.Q<VisualElement>("office-root");
        portrait = documentRoot.Q<VisualElement>("office-portrait");
        portraitLabel = documentRoot.Q<Label>("office-portrait-label");
        speakerName = documentRoot.Q<Label>("speaker-name");
        dialogueText = documentRoot.Q<Label>("dialogue-text");
        note = documentRoot.Q<Label>("office-note");
        dialogue = documentRoot.Q<VisualElement>("office-dialogue");
        ScrollView choices = documentRoot.Q<ScrollView>("office-choices");
        choiceList = choices != null ? choices.contentContainer : null;
        if (root == null || portrait == null || portraitLabel == null || speakerName == null || dialogueText == null || choiceList == null || dialogue == null)
        {
            Debug.LogError("HeadNurseOfficeUI: the UXML is missing elements.", this);
            root = null;
            return;
        }

        document = candidate;
        dialogue.RegisterCallback<PointerDownEvent>(HandleDialoguePointerDown);
        GameAudio.RegisterButtonClicks(documentRoot);
        root.style.display = IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
    }
}
