using UnityEngine;

/// <summary>
/// Ward map controller: shows each room's state on <see cref="HospitalScreenUI"/> and, when a card is clicked,
/// opens that room's examination or the head nurse's office. Returns to the map when the examination ends.
/// <para>
/// A calling room shows the caller's portrait with the ring of <see cref="PatientRoom.CallTimer01"/> around it.
/// The office always shows the head nurse's portrait. Missing references are looked up in the scene.
/// </para>
/// </summary>
public class HospitalRoomPicker : MonoBehaviour
{
    [Tooltip("The ward map, hidden while an examination is open. Holds the HospitalScreenUI.")]
    [SerializeField] GameObject hospitalRoot;
    [SerializeField] HospitalScreenUI screen;
    [SerializeField] Patient patient;
    [SerializeField] PatientInterviewController interviewController;
    [SerializeField] CutscenePlayer cutscene;
    [SerializeField] float noticeSeconds = 2.5f;

    PatientRoom[] rooms = new PatientRoom[0];
    HeadNurseOffice office;
    HeadNurse headNurse;

    /// <summary>True while a full-screen card covers the map: rooms cannot be hovered or clicked.</summary>
    public bool Blocked { get; set; }

    bool CutscenePlaying => cutscene != null && cutscene.IsPlaying;

    void Awake()
    {
        if (screen == null && hospitalRoot != null) { screen = hospitalRoot.GetComponentInChildren<HospitalScreenUI>(true); }
        if (screen == null) { screen = FindAnyObjectByType<HospitalScreenUI>(FindObjectsInactive.Include); }
        if (cutscene == null) { cutscene = FindAnyObjectByType<CutscenePlayer>(FindObjectsInactive.Include); }

        rooms = FindObjectsByType<PatientRoom>(FindObjectsInactive.Include);
        office = FindAnyObjectByType<HeadNurseOffice>(FindObjectsInactive.Include);
        headNurse = FindAnyObjectByType<HeadNurse>(FindObjectsInactive.Include);
    }

    void OnEnable()
    {
        if (interviewController != null)
        {
            interviewController.OnInterviewEnded += HandleInterviewEnded;
        }

        if (screen != null)
        {
            screen.OnRoomClicked += HandleRoomClicked;
            screen.OnOfficeClicked += HandleOfficeClicked;
        }
    }

    void OnDisable()
    {
        if (interviewController != null)
        {
            interviewController.OnInterviewEnded -= HandleInterviewEnded;
        }

        if (screen != null)
        {
            screen.OnRoomClicked -= HandleRoomClicked;
            screen.OnOfficeClicked -= HandleOfficeClicked;
        }
    }

    void Update()
    {
        if (screen == null)
        {
            return;
        }

        screen.SetBlocked(Blocked || CutscenePlaying || (interviewController != null && interviewController.IsPlaying));

        bool anyCalling = false;
        for (int i = 0; i < rooms.Length; i++)
        {
            PatientRoom room = rooms[i];
            if (room == null)
            {
                continue;
            }

            bool calling = room.IsCalling;
            anyCalling |= calling;
            Sprite portrait = calling && room.Patient != null ? room.Patient.patientPortrait : null;
            screen.SetCard(room.CardName, portrait, calling, calling ? room.CallTimer01 : -1f);
        }

        if (office != null)
        {
            screen.SetCard(office.CardName, headNurse != null ? headNurse.Portrait : null, false, -1f);
        }

        screen.SetHint(anyCalling
            ? "A room is calling the nurse. Click the room with the portrait before its ring runs out"
            : "Click a patient room to begin the examination, or the head nurse's office for a hint");
    }

    void HandleRoomClicked(string cardName)
    {
        if (Blocked || CutscenePlaying)
        {
            return;
        }

        PatientRoom room = FindRoom(cardName);
        if (room == null)
        {
            ShowNotice("Nobody is in this room yet.");
            return;
        }

        Select(room);
    }

    void HandleOfficeClicked()
    {
        if (Blocked || CutscenePlaying || headNurse == null)
        {
            return;
        }

        headNurse.EnterOffice();
    }

    PatientRoom FindRoom(string cardName)
    {
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i] != null && rooms[i].CardName == cardName)
            {
                return rooms[i];
            }
        }

        return null;
    }

    void Select(PatientRoom room)
    {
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

        screen.HideNotice();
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

    void ShowNotice(string message)
    {
        if (screen != null)
        {
            screen.ShowNotice(message, noticeSeconds);
        }
    }
}
