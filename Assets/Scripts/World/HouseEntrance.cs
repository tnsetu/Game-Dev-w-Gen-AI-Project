using UnityEngine;

public class HouseEntrance : MonoBehaviour
{
    public LevelManager levelManager;

    void OnTriggerEnter2D(Collider2D other)
    {
        if (levelManager == null) return;
        if (other.GetComponentInParent<PlayerController>() == null) return;
        levelManager.EnterHouse();
    }
}