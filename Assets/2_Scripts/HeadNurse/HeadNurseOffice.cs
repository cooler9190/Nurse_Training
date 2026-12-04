using UnityEngine;

/// <summary>
/// The head nurse's office on the hospital map. Put it on the room's object next to its
/// <see cref="HospitalLabel"/>, with a hover highlight like the patient rooms have.
/// <see cref="HospitalRoomPicker"/> highlights it under the pointer and, when it is clicked, sends the player to
/// <see cref="HeadNurse.EnterOffice"/>.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
[RequireComponent(typeof(HospitalLabel))]
public class HeadNurseOffice : MonoBehaviour
{
    [SerializeField] SpriteRenderer hoverHighlight;

    public void SetHovered(bool hovered)
    {
        if (hoverHighlight != null)
        {
            hoverHighlight.enabled = hovered;
        }
    }
}
