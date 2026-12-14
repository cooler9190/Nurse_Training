using System;
using UnityEngine;

/// <summary>
/// A patient room on the ward map. It is shown by the card named <see cref="CardName"/> on
/// <see cref="HospitalScreenUI"/>. Leave the patient empty for a room that is not in use yet.
/// <para>
/// Every room can call the nurse: <see cref="StartCall"/> makes the room's card pulse and show the caller's
/// portrait until <see cref="StopCall"/>, so any part of the game can ring a room whenever it wants (the night
/// shift does it at a clock time). A call can bring its own patient, which replaces the room's patient until the
/// call stops. <see cref="SetCallTimer"/> sets how much of the ring around the portrait is left. With
/// <see cref="RequiresCall"/> on, the room can only be entered while it is calling.
/// </para>
/// </summary>
public class PatientRoom : MonoBehaviour
{
    [Tooltip("Shown in notices, and matched by the night shift calls and the tutorial, e.g. Room 1.")]
    [SerializeField] string roomName = "Room 1";
    [Tooltip("Name of the room's card in HospitalScreen.uxml, e.g. Room1.")]
    [SerializeField] string cardName = "Room1";
    [SerializeField] SO_Patient patient;
    [Tooltip("On: the room can only be entered while it is calling the nurse.")]
    [SerializeField] bool requiresCall;

    SO_Patient callPatient;
    bool calling;
    float callTimer = 1f;

    /// <summary>Raised when the room starts or stops calling.</summary>
    public event Action<PatientRoom> OnCallChanged;

    /// <summary>Who is in the room now: the patient of the current call, otherwise the room's own patient.</summary>
    public SO_Patient Patient => callPatient != null ? callPatient : patient;
    /// <summary>The patient set on the room itself, whatever call is going on.</summary>
    public SO_Patient AssignedPatient => patient;
    public bool HasPatient => Patient != null;
    public bool IsCalling => calling;
    public bool RequiresCall => requiresCall;
    public string RoomName => string.IsNullOrWhiteSpace(roomName) ? name : roomName;
    public string CardName => cardName;
    /// <summary>How much of the call's waiting time is left, from 1 down to 0. 1 when nothing counts it down.</summary>
    public float CallTimer01 => callTimer;

    /// <summary>Makes the room call. <paramref name="callingPatient"/> is who is waiting; leave it empty to use the room's own patient.</summary>
    public void StartCall(SO_Patient callingPatient = null)
    {
        callPatient = callingPatient;
        if (calling)
        {
            return;
        }

        calling = true;
        callTimer = 1f;
        OnCallChanged?.Invoke(this);
    }

    /// <summary>Stops the call and goes back to the room's own patient.</summary>
    public void StopCall()
    {
        callPatient = null;
        callTimer = 1f;
        if (!calling)
        {
            return;
        }

        calling = false;
        OnCallChanged?.Invoke(this);
    }

    /// <summary>Sets how much of the ring around the caller's portrait is left, from 1 down to 0.</summary>
    public void SetCallTimer(float remaining01)
    {
        callTimer = Mathf.Clamp01(remaining01);
    }
}
