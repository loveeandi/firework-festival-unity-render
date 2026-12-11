using UnityEngine;

public class LanternSway : MonoBehaviour
{
    [Tooltip("Biggest swing angle in degrees.")]
    public float angle = 4f;

    [Tooltip("How fast it swings. Higher = faster.")]
    public float speed = 1.2f;

    [Tooltip("How different each lantern's speed is, so they don't all move together.")]
    [Range(0f, 1f)] public float randomness = 0.3f;

    Quaternion restRotation;
    float phase;
    float speedMultiplier;

    void Awake()
    {
        restRotation = transform.localRotation;
        phase = Random.Range(0f, 100f);
        speedMultiplier = 1f + Random.Range(-randomness, randomness);
    }

    void Update()
    {
        float t = (Time.time + phase) * speed * speedMultiplier;

        // Two sine waves at different speeds
        float swingForwardBack = Mathf.Sin(t) * angle;
        float swingSideToSide = Mathf.Sin(t * 0.73f + 1.7f) * angle * 0.5f;

        transform.localRotation = restRotation * Quaternion.Euler(swingForwardBack, 0f, swingSideToSide);
    }
}
