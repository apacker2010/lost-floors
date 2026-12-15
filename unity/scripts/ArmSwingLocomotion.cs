// Lost Floors: arm-swing movement, ported from the web version (updateArmMovement in index.html).
// Put this on your XR Origin. Assign the two hand (controller) transforms and the head camera.
// Push your paws against the floor or walls to move; let go to fly and land. Same numbers as the web game.
using UnityEngine;

public class ArmSwingLocomotion : MonoBehaviour
{
    public Transform head;           // Main Camera inside the XR Origin
    public Transform leftHand;       // left controller
    public Transform rightHand;      // right controller
    public LayerMask surfaces = ~0;  // what your paws can push on

    [Header("Feel (from the web version)")]
    public float handRadius = 0.06f;
    public float maxSpeed = 6.5f;
    public float launch = 1.15f;         // speed boost when you let go
    public float groundFriction = 6f;
    public float gravity = 17f;
    public float airDrag = 0.7f;
    public float maxJumpUp = 6f;         // about a 1 m jump
    public float releaseDistance = 0.35f;

    class Hand { public Transform t; public bool touch; public Vector3 anchor, normal; }
    Hand L, R;
    Vector3 vel;
    readonly Vector3[] hist = new Vector3[3]; int histCount;
    bool grounded;

    void Start() { L = new Hand { t = leftHand }; R = new Hand { t = rightHand }; }

    void Update()
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-3f);
        Vector3 push = Vector3.zero; int touching = 0;
        foreach (var h in new[] { L, R })
        {
            if (h.t == null) continue;
            Vector3 raw = h.t.position;
            if (h.touch)
            {   // stuck to the surface until you pull away from it
                Vector3 d = raw - h.anchor;
                if (Vector3.Dot(d, h.normal) > 0.02f || d.magnitude > releaseDistance) h.touch = false;
                else { push += h.anchor - raw; touching++; }
            }
            if (!h.touch)
            {
                var hits = Physics.OverlapSphere(raw, handRadius, surfaces, QueryTriggerInteraction.Ignore);
                foreach (var c in hits)
                {
                    if (c.transform.IsChildOf(transform)) continue;
                    Vector3 cp = c.ClosestPoint(raw);
                    Vector3 n = raw - cp; if (n.sqrMagnitude < 1e-8f) n = Vector3.up; n.Normalize();
                    Vector3 s = cp + n * handRadius;
                    h.anchor = s; h.normal = n; h.touch = true;
                    push += s - raw; touching++;
                    break;
                }
            }
        }
        if (touching > 0)
        {
            push /= touching;
            transform.position += push;
            hist[histCount % 3] = push / dt; histCount++;
            int n = Mathf.Min(histCount, 3); vel = Vector3.zero;
            for (int i = 0; i < n; i++) vel += hist[i];
            vel = vel / n * launch;
        }
        else
        {
            histCount = 0;
            vel.y -= gravity * dt;
            float drag = Mathf.Max(0, 1 - airDrag * dt); vel.x *= drag; vel.z *= drag;
            transform.position += vel * dt;
        }
        if (vel.magnitude > maxSpeed) vel = vel.normalized * maxSpeed;
        if (vel.y > maxJumpUp) vel.y = maxJumpUp;

        // feet on the ground: cast down from the head
        if (Physics.Raycast(head.position, Vector3.down, out var hit, 3f, surfaces, QueryTriggerInteraction.Ignore) && transform.position.y <= hit.point.y)
        {
            transform.position = new Vector3(transform.position.x, hit.point.y, transform.position.z);
            if (vel.y < 0) vel.y = 0;
            if (touching == 0) { float k = Mathf.Max(0, 1 - groundFriction * dt); vel.x *= k; vel.z *= k; }
            grounded = true;
        }
        else grounded = false;
    }
}
