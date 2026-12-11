using UnityEngine;

[RequireComponent(typeof(Light))]
public class LightFlicker : MonoBehaviour
{
    [Tooltip("How much the brightness changes. 0 = no flicker, 1 = very strong.")]
    [Range(0f, 1f)] public float amount = 0.35f;

    [Tooltip("How fast it flickers.")]
    public float speed = 12f;

    Light targetLight;
    float baseIntensity;
    float seed;

    void Awake()
    {
        targetLight = GetComponent<Light>();
        baseIntensity = targetLight.intensity;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float noise = Mathf.PerlinNoise(seed, Time.time * speed);
        targetLight.intensity = baseIntensity * (1f - amount + amount * 2f * noise);
    }
}
