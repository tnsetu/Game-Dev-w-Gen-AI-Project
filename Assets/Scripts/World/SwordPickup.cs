using UnityEngine;

public class SwordPickup : MonoBehaviour
{
    public string swordName = "Excalibur";

    void OnTriggerEnter2D(Collider2D other)
    {
        var player = other.GetComponent<PlayerController>();
        if (player == null) return;

        player.PickUpSword(swordName);
        Destroy(gameObject);
    }
}
