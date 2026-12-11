using UnityEngine;

public class FestivalWalker : MonoBehaviour
{
    [Tooltip("First end of the walk (world position).")]
    public Vector3 pointA;

    [Tooltip("Second end of the walk (world position).")]
    public Vector3 pointB;

    [Tooltip("Walking speed in meters per second.")]
    public float speed = 0.8f;

    [Tooltip("Seconds to stand still at each end.")]
    public float pauseTime = 2.5f;

    [Tooltip("How high the body bobs while walking.")]
    public float bobHeight = 0.03f;

    [Tooltip("Child that bobs up and down (the body).")]
    public Transform body;

    Vector3 target;
    float waitTimer;
    float bobPhase;
    Vector3 bodyRest;

    void Start()
    {
        target = pointB;
        if (body != null) bodyRest = body.localPosition;
        bobPhase = Random.value * 10f;
    }

    void Update()
    {
        if (waitTimer > 0f)
        {
            waitTimer -= Time.deltaTime;
            if (body != null) body.localPosition = Vector3.Lerp(body.localPosition, bodyRest, Time.deltaTime * 5f);
            return;
        }

        Vector3 toTarget = target - transform.position;
        toTarget.y = 0f;
        float distance = toTarget.magnitude;

        if (distance < 0.05f)
        {
            waitTimer = pauseTime;
            target = target == pointB ? pointA : pointB;
            return;
        }

        Vector3 direction = toTarget / distance;
        transform.position += direction * Mathf.Min(speed * Time.deltaTime, distance);

        // Turn smoothly toward the walking direction
        Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * 4f);

        if (body != null)
        {
            bobPhase += Time.deltaTime * speed * 6f;
            body.localPosition = bodyRest + Vector3.up * Mathf.Abs(Mathf.Sin(bobPhase)) * bobHeight;
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(pointA, pointB);
    }
}
