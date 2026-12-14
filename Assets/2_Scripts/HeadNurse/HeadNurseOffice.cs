using UnityEngine;

/// <summary>
/// The head nurse's office on the ward map, shown by the card named <see cref="CardName"/> on
/// <see cref="HospitalScreenUI"/>. When the card is clicked, <see cref="HospitalRoomPicker"/> sends the player to
/// <see cref="HeadNurse.EnterOffice"/>.
/// </summary>
public class HeadNurseOffice : MonoBehaviour
{
    [Tooltip("Name of the office's card in HospitalScreen.uxml.")]
    [SerializeField] string cardName = "Room3";

    public string CardName => cardName;
}
