using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Collider))]
public class FireworkShow : MonoBehaviour
{
    [Header("Fireworks")]
    [Tooltip("Disabled firework templates (rocket Particle Systems with sub emitters).")]
    public GameObject[] fireworkTemplates;

    [Header("Launch Area")]
    [Tooltip("World position at the center of the launch area.")]
    public Vector3 launchAreaCenter = new Vector3(0f, 0f, 95f);

    [Tooltip("Width (X) and depth (Z) of the launch area. Y is ignored.")]
    public Vector3 launchAreaSize = new Vector3(60f, 0f, 16f);

    [Header("Timing")]
    [Tooltip("Random wait between normal launches.")]
    public Vector2 delayRange = new Vector2(0.7f, 1.8f);

    [Tooltip("After this many launches, fire a quick volley. 0 = no volleys.")]
    public int volleyEvery = 12;

    [Tooltip("How many fireworks are in one volley.")]
    public int volleyCount = 6;

    [Tooltip("Seconds before a launched copy is deleted. Must be longer than the smoke lifetime.")]
    public float cleanupAfter = 16f;

    [Header("Testing")]
    [Tooltip("Start the show as soon as Play is pressed.")]
    public bool startOnPlay = false;

    bool started;

    void Start()
    {
        GetComponent<Collider>().isTrigger = true;

        foreach (var template in fireworkTemplates)
        {
            if (template != null) template.SetActive(false);
        }

        if (startOnPlay) BeginShow();
    }

    void OnTriggerEnter(Collider other)
    {
        if (!started && other.CompareTag("Player")) BeginShow();
    }

    public void BeginShow()
    {
        if (started || fireworkTemplates == null || fireworkTemplates.Length == 0) return;
        started = true;
        StartCoroutine(ShowLoop());
    }

    IEnumerator ShowLoop()
    {
        int launched = 0;
        yield return new WaitForSeconds(0.8f);

        while (true)
        {
            Launch();
            launched++;

            if (volleyEvery > 0 && launched % volleyEvery == 0)
            {
                for (int i = 0; i < volleyCount; i++)
                {
                    Launch();
                    yield return new WaitForSeconds(0.18f);
                }
                yield return new WaitForSeconds(3.5f);
            }
            else
            {
                yield return new WaitForSeconds(Random.Range(delayRange.x, delayRange.y));
            }
        }
    }

    void Launch()
    {
        GameObject template = fireworkTemplates[Random.Range(0, fireworkTemplates.Length)];
        if (template == null) return;

        Vector3 offset = new Vector3(
            Random.Range(-0.5f, 0.5f) * launchAreaSize.x,
            0f,
            Random.Range(-0.5f, 0.5f) * launchAreaSize.z);

        GameObject firework = Instantiate(template, launchAreaCenter + offset, template.transform.rotation);
        firework.SetActive(true);

        // Play only the rocket
        var rocket = firework.GetComponent<ParticleSystem>();
        if (rocket != null) rocket.Play(false);

        Destroy(firework, cleanupAfter);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.5f);
        Gizmos.DrawWireCube(launchAreaCenter, new Vector3(launchAreaSize.x, 1f, launchAreaSize.z));
    }
}
