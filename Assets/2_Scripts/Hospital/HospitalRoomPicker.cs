using UnityEngine;

// Hospital map controller: hover/click a patient room to open its examination, return to the map when it ends
public class HospitalRoomPicker : MonoBehaviour
{
    const string CallBadgeText = "NURSE CALL";

    [SerializeField] Camera viewCamera;
    [SerializeField] GameObject hospitalRoot;
    [SerializeField] Patient patient;
    [SerializeField] PatientInterviewController interviewController;
    [SerializeField] CutscenePlayer cutscene;
    [SerializeField] Vector2 worldCenter;
    [SerializeField] Vector2 worldSize = new Vector2(36f, 28f);
    [SerializeField] float noticeSeconds = 2.5f;

    HospitalLabel[] labels = new HospitalLabel[0];
    PatientRoom[] rooms = new PatientRoom[0];
    PatientRoom hovered;
    HeadNurseOffice hoveredOffice;
    HeadNurse headNurse;
    TutorialCoachUI tutorialCoach;
    string notice;
    float noticeUntil;
    int lastScreenWidth;
    int lastScreenHeight;
    GUIStyle labelStyle;
    GUIStyle hintStyle;

    /// <summary>True while a full-screen card covers the map: rooms cannot be hovered or clicked and their names are hidden.</summary>
    public bool Blocked { get; set; }

    // IMGUI draws above every UI Toolkit screen, so the labels must hide themselves under a cutscene
    bool CutscenePlaying => cutscene != null && cutscene.IsPlaying;

    void Awake()
    {
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }

        if (cutscene == null)
        {
            cutscene = FindAnyObjectByType<CutscenePlayer>(FindObjectsInactive.Include);
        }

        if (hospitalRoot != null)
        {
            labels = hospitalRoot.GetComponentsInChildren<HospitalLabel>(true);
            rooms = hospitalRoot.GetComponentsInChildren<PatientRoom>(true);
        }

        headNurse = FindAnyObjectByType<HeadNurse>(FindObjectsInactive.Include);
        tutorialCoach = FindAnyObjectByType<TutorialCoachUI>(FindObjectsInactive.Include);
    }

    bool AnyRoomCalling()
    {
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i] != null && rooms[i].IsCalling)
            {
                return true;
            }
        }

        return false;
    }

    void OnEnable()
    {
        if (interviewController != null)
        {
            interviewController.OnInterviewEnded += HandleInterviewEnded;
        }
    }

    void OnDisable()
    {
        if (interviewController != null)
        {
            interviewController.OnInterviewEnded -= HandleInterviewEnded;
        }
    }

    void Update()
    {
        if (viewCamera == null)
        {
            return;
        }

        if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
        {
            FitCamera();
        }

        if (Blocked || CutscenePlaying || (interviewController != null && interviewController.IsPlaying))
        {
            SetHovered(null);
            SetHoveredOffice(null);
            return;
        }

        if (!TryReadPointer(out Vector2 screenPosition, out bool pressed))
        {
            return;
        }

        Vector3 world = viewCamera.ScreenToWorldPoint(screenPosition);
        Collider2D hit = Physics2D.OverlapPoint(world);
        PatientRoom room = hit != null ? hit.GetComponentInParent<PatientRoom>() : null;
        HeadNurseOffice office = hit != null ? hit.GetComponentInParent<HeadNurseOffice>() : null;
        SetHovered(room);
        SetHoveredOffice(office);

        if (pressed && room != null)
        {
            Select(room);
        }
        else if (pressed && office != null)
        {
            GameAudio.PlayClick();
            SetHoveredOffice(null);
            if (headNurse != null)
            {
                headNurse.EnterOffice();
            }
        }
    }

    void SetHoveredOffice(HeadNurseOffice office)
    {
        if (hoveredOffice == office)
        {
            return;
        }

        if (hoveredOffice != null)
        {
            hoveredOffice.SetHovered(false);
        }

        hoveredOffice = office;
        if (hoveredOffice != null)
        {
            hoveredOffice.SetHovered(true);
        }
    }

    void Select(PatientRoom room)
    {
        GameAudio.PlayClick();
        if (room.RequiresCall && !room.IsCalling)
        {
            ShowNotice($"{room.RoomName}: nobody is calling from here right now.");
            return;
        }

        if (!room.HasPatient)
        {
            ShowNotice($"{room.RoomName}: no patient assigned yet.");
            return;
        }

        if (patient == null)
        {
            Debug.LogError("HospitalRoomPicker: Patient is not assigned.", this);
            return;
        }

        SetHovered(null);
        hospitalRoot.SetActive(false);
        patient.Begin(room.Patient);

        // Begin can fail (missing asset/UI), so don't leave the player on an empty screen
        if (interviewController != null && !interviewController.IsPlaying)
        {
            hospitalRoot.SetActive(true);
        }
    }

    void HandleInterviewEnded()
    {
        if (hospitalRoot != null)
        {
            hospitalRoot.SetActive(true);
        }
    }

    void SetHovered(PatientRoom room)
    {
        if (hovered == room)
        {
            return;
        }

        if (hovered != null)
        {
            hovered.SetHovered(false);
        }

        hovered = room;
        if (hovered != null)
        {
            hovered.SetHovered(true);
        }
    }

    void ShowNotice(string message)
    {
        notice = message;
        noticeUntil = Time.unscaledTime + noticeSeconds;
    }

    // Fit the whole hospital in view whatever the window shape
    void FitCamera()
    {
        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        viewCamera.orthographic = true;
        viewCamera.orthographicSize = Mathf.Max(worldSize.y * 0.5f, worldSize.x * 0.5f / aspect);
        viewCamera.transform.position = new Vector3(worldCenter.x, worldCenter.y, -10f);
    }

    static bool TryReadPointer(out Vector2 screenPosition, out bool pressedThisFrame)
    {
#if ENABLE_INPUT_SYSTEM
        UnityEngine.InputSystem.Pointer pointer = UnityEngine.InputSystem.Pointer.current;
        if (pointer == null)
        {
            screenPosition = default;
            pressedThisFrame = false;
            return false;
        }

        screenPosition = pointer.position.ReadValue();
        pressedThisFrame = pointer.press.wasPressedThisFrame;
        return true;
#else
        screenPosition = Input.mousePosition;
        pressedThisFrame = Input.GetMouseButtonDown(0);
        return true;
#endif
    }

    void OnGUI()
    {
        if (Blocked || CutscenePlaying || viewCamera == null || hospitalRoot == null || !hospitalRoot.activeInHierarchy)
        {
            return;
        }

        EnsureStyles();
        // Spacing follows the font, which follows the screen height, so the labels keep their proportions at any size
        float padX = labelStyle.fontSize * 0.3f;
        float padY = labelStyle.fontSize * 0.15f;
        // IMGUI would draw over the head nurse's box, so anything under it is left out
        Rect coachRect = default;
        bool hasCoach = tutorialCoach != null && tutorialCoach.isActiveAndEnabled && tutorialCoach.TryGetScreenRect(out coachRect);
        for (int i = 0; i < labels.Length; i++)
        {
            HospitalLabel label = labels[i];
            if (label == null)
            {
                continue;
            }

            Vector3 screen = viewCamera.WorldToScreenPoint(label.WorldPosition);
            Vector2 size = labelStyle.CalcSize(new GUIContent(label.Text));
            Rect rect = new Rect(screen.x - (size.x * 0.5f) - padX, Screen.height - screen.y - (size.y * 0.5f) - padY, size.x + (padX * 2f), size.y + (padY * 2f));
            PatientRoom calling = label.GetComponent<PatientRoom>();
            bool isCalling = calling != null && calling.IsCalling;
            if (hasCoach && (rect.Overlaps(coachRect) || (isCalling && CallBadgeRect(rect).Overlaps(coachRect))))
            {
                continue;
            }

            bool isHovered = hovered != null && label.gameObject == hovered.gameObject;
            GUI.color = isHovered ? new Color(1f, 0.9f, 0.45f, 1f) : Color.white;
            GUI.Box(rect, GUIContent.none);
            GUI.color = Color.white;
            GUI.Label(rect, label.Text, labelStyle);

            // A room that is calling the nurse gets a blinking badge above its name
            if (isCalling)
            {
                DrawCallBadge(rect, calling);
            }
        }

        float barHeight = hintStyle.fontSize * 2.2f;
        GUI.Box(new Rect(0f, Screen.height - barHeight, Screen.width, barHeight), GUIContent.none);
        string hint = AnyRoomCalling() ? "A room is calling the nurse. Click the blinking room" : "Click a patient room to begin the examination, or the head nurse's office for a hint";
        GUI.Label(new Rect(0f, Screen.height - barHeight, Screen.width, barHeight), hint, hintStyle);

        if (!string.IsNullOrEmpty(notice) && Time.unscaledTime < noticeUntil)
        {
            Rect noticeRect = new Rect(0f, hintStyle.fontSize * 0.5f, Screen.width, barHeight);
            Rect noticeBox = new Rect(Screen.width * 0.25f, noticeRect.y, Screen.width * 0.5f, barHeight);
            if (!hasCoach || !noticeBox.Overlaps(coachRect))
            {
                GUI.Box(noticeBox, GUIContent.none);
                GUI.Label(noticeRect, notice, hintStyle);
            }
        }
    }

    Rect CallBadgeRect(Rect labelRect)
    {
        Vector2 size = labelStyle.CalcSize(new GUIContent(CallBadgeText));
        float width = Mathf.Max(labelRect.width, size.x + (labelStyle.fontSize * 0.75f));
        float gap = labelStyle.fontSize * 0.22f;
        return new Rect(labelRect.center.x - (width * 0.5f), labelRect.y - labelRect.height - gap, width, labelRect.height);
    }

    void DrawCallBadge(Rect labelRect, PatientRoom room)
    {
        Rect badge = CallBadgeRect(labelRect);
        GUI.color = Color.Lerp(new Color(0.45f, 0.08f, 0.08f, 1f), room.CallColor, room.CallPulse);
        GUI.DrawTexture(badge, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(badge, CallBadgeText, labelStyle);
    }

    void EnsureStyles()
    {
        int fontSize = Mathf.Max(12, Screen.height / 40);
        if (labelStyle != null && labelStyle.fontSize == fontSize)
        {
            return;
        }

        labelStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = fontSize,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false
        };
        labelStyle.normal.textColor = Color.white;

        hintStyle = new GUIStyle(labelStyle) { fontSize = Mathf.RoundToInt(fontSize * 0.9f) };
    }
}
