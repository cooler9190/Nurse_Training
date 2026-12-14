using UnityEngine;

// Name of a room on the legacy sprite ward map (Hospital_Legacy scene). Kept so that scene loads; nothing draws it any more.
public class HospitalLabel : MonoBehaviour
{
    [SerializeField] string text = "Room";
    [SerializeField] Vector2 offset;

    public string Text => text;
    public Vector3 WorldPosition => transform.TransformPoint(offset);
}
