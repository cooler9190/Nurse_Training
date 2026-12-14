using System;
using System.Collections.Generic;
using FMODUnity;
using UnityEngine;

/// <summary>
/// One night shift: the clock time it starts and the bell calls that come in, in the order they ring. Each call
/// sends the player to one patient. Create one via <c>Assets &gt; Create &gt; Scriptable Objects &gt; Night Shift</c>.
/// <para>
/// Kept separate from <see cref="SO_Patient"/> so the same patient can be used in other levels and the patient
/// data stays untouched. <see cref="NightShiftFlow"/> plays the shift.
/// </para>
/// </summary>
[CreateAssetMenu(fileName = "SO_NightShift", menuName = "Scriptable Objects/Night Shift")]
public class SO_NightShift : ScriptableObject
{
    public string shiftName = "Night shift";
    [Tooltip("Clock time when the shift starts, e.g. 23:00.")]
    public string startTime = "23:00";
    [Tooltip("Clock time when the shift ends, e.g. 06:00. It is the next day when it is not later than the start.")]
    public string endTime = "06:00";
    [Tooltip("How many real minutes the whole shift lasts. The clock runs from the start to the end time over this long.")]
    public float lengthMinutes = 20f;
    [Tooltip("How many times faster the clock runs while the player is on the ward map with nobody waiting, so there is no dead time before the next call. 1 turns it off. The clock runs normally during an interview.")]
    [Min(1f)]
    public float idleSpeedUp = 1f;
    [Tooltip("Real seconds on a quiet map before the clock starts running faster, so the player can look around first.")]
    [Min(0f)]
    public float idleDelay = 3f;
    [Tooltip("Played once when a call starts ringing. Leave empty until a nurse call sound is made.")]
    public EventReference callSound;
    [Tooltip("The bell calls in the order they ring.")]
    public List<NightCall> calls = new List<NightCall>();

#if UNITY_EDITOR
    void OnValidate()
    {
        HashSet<SO_Patient> seen = new HashSet<SO_Patient>();
        for (int i = 0; calls != null && i < calls.Count; i++)
        {
            if (calls[i] == null || calls[i].patient == null)
            {
                Debug.LogWarning($"{name}: call {i + 1} has no patient.", this);
            }
            else if (!seen.Add(calls[i].patient))
            {
                Debug.LogWarning($"{name}: {calls[i].patient.name} is called more than once, so only the first call can be completed.", this);
            }
        }
    }
#endif
}

/// <summary>One bell call: when it rings, which bed, what the nurse is told, and who is waiting.</summary>
[Serializable]
public class NightCall
{
    /// <summary>Used when <see cref="responseMinutes"/> is not set.</summary>
    public const int DefaultResponseMinutes = 120;

    [Tooltip("Clock time the call starts ringing, e.g. 02:10. The player can attend it from then on.")]
    public string time;
    [Tooltip("How long the patient waits, in ward clock minutes, before the call is missed and scores 0%. The ring around their portrait runs down over this time. 0 uses the default of 120.")]
    [Min(0)]
    public int responseMinutes = DefaultResponseMinutes;
    public string bed;
    [Tooltip("The room on the map that blinks while this call rings, for example \"Room 2\". It matches part of the room's name. Leave empty to use the room that holds this patient. The room shows this call's patient while it rings.")]
    public string room;
    [TextArea(1, 3)]
    [Tooltip("What the nurse hears when the bell rings, shown in the notice and the end-of-shift summary. Keep it to what a person on the ward could notice, not the diagnosis.")]
    public string hint;
    public SO_Patient patient;
}
