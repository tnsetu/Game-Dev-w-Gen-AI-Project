using UnityEngine;

public class RandomVariant : MonoBehaviour
{
    [Tooltip("Spin the chosen model by a random angle around the camera's view axis.")]
    public bool randomSpin = true;
    [Tooltip("Spin in steps of this many degrees (90 keeps square rocks aligned; 0 = any angle).")]
    public float spinStep = 90f;

    [Tooltip("Random size multiplier range. 1-1 = no change.")]
    public Vector2 scaleRange = new Vector2(0.9f, 1.1f);

    [Tooltip("Pick from the position (same map = same look). Untick for a fresh pick every time.")]
    public bool stableByPosition = true;

    void Start()
    {
        int count = transform.childCount;
        if (count == 0) return;

        var rng = stableByPosition
            ? new System.Random(Mathf.RoundToInt(transform.position.x) * 73856093 ^
                                Mathf.RoundToInt(transform.position.y) * 19349663)
            : new System.Random();

        int chosen = rng.Next(count);
        for (int i = 0; i < count; i++)
            transform.GetChild(i).gameObject.SetActive(i == chosen);

        var model = transform.GetChild(chosen);

        if (randomSpin)
        {
            float angle = spinStep > 0f
                ? spinStep * rng.Next(Mathf.Max(1, Mathf.RoundToInt(360f / spinStep)))
                : (float)rng.NextDouble() * 360f;
            model.rotation = Quaternion.Euler(0f, 0f, angle) * model.rotation;
        }

        float s = Mathf.Lerp(scaleRange.x, scaleRange.y, (float)rng.NextDouble());
        model.localScale *= s;
    }
}