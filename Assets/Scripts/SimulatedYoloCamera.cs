using UnityEngine;

[RequireComponent(typeof(Camera))]
public class SimulatedYoloCamera : MonoBehaviour
{
    public Transform targetBall;
    public string ballTag = "TargetBall";
    public float maxViewDistance = 2f;
    public float horizontalFovDeg = 40f;
    public LayerMask occlusionMask = ~0;

    [Header("Servo")]
    public Transform servoYaw;
    public float maxYawDeg = 60f;
    public float turnSpeedDeg = 120f;

    private Camera cam;
    private float servoYawDeg;
    private float cameraCmd;
    private Collider[] robotColliders;

    public bool seesBall { get; private set; }
    public bool BallVisible => seesBall;
    public float normalizedAngle { get; private set; }
    public float BallAngleNorm => normalizedAngle;
    public float normalizedDistance { get; private set; } = 1f;
    public float BallDistanceNorm => normalizedDistance;
    public float lastKnownBallDirection { get; private set; }
    public float LastKnownAngleNorm => lastKnownBallDirection;
    public float cameraYaw => maxYawDeg > 1e-4f ? Mathf.Clamp(servoYawDeg / maxYawDeg, -1f, 1f) : 0f;
    public float NormalizedAngleServo => cameraYaw;
    public float TimeSinceLastDetection { get; private set; } = 999f;

    public void RotateCamera(float yawCommand)
    {
        cameraCmd = Mathf.Clamp(yawCommand, -1f, 1f);
    }

    public void ResetServo()
    {
        cameraCmd = 0f;
        servoYawDeg = 0f;
        if (servoYaw != null) servoYaw.localRotation = Quaternion.identity;
    }

    private void Awake()
    {
        cam = GetComponent<Camera>();
        robotColliders = GetComponentsInChildren<Collider>(true);
        if (servoYaw == null) servoYaw = transform;
        cam.fieldOfView = HorizontalToVerticalFov(horizontalFovDeg, cam.aspect);
    }

    private void LateUpdate()
    {
        if (targetBall == null)
        {
            var go = GameObject.FindGameObjectWithTag(ballTag);
            if (go != null) targetBall = go.transform;
        }

        float targetYaw = cameraCmd * maxYawDeg;
        servoYawDeg = Mathf.MoveTowards(servoYawDeg, targetYaw, turnSpeedDeg * Time.deltaTime);
        if (servoYaw != null)
            servoYaw.localRotation = Quaternion.Euler(0f, servoYawDeg, 0f);

        TimeSinceLastDetection += Time.deltaTime;

        if (targetBall == null || !TryProject(out float ang, out float dist))
        {
            seesBall = false;
            normalizedAngle = 0f;
            normalizedDistance = 1f;
            return;
        }

        seesBall = true;
        normalizedAngle = ang;
        normalizedDistance = dist;
        lastKnownBallDirection = ang;
        TimeSinceLastDetection = 0f;
    }

    private bool IsOwnCollider(Collider col)
    {
        foreach (Collider own in robotColliders)
        {
            if (col == own)
                return true;
        }
        return false;
    }

    private bool TryProject(out float angleNorm, out float distNorm)
    {
        angleNorm = 0f;
        distNorm = 1f;

        Vector3 toBall = targetBall.position - transform.position;
        float dist = toBall.magnitude;
        if (dist > maxViewDistance || dist < 1e-4f) return false;

        Vector3 vp = cam.WorldToViewportPoint(targetBall.position);
        if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) return false;

        float half = horizontalFovDeg * 0.5f;
        Vector3 flatF = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 flatB = Vector3.ProjectOnPlane(toBall, Vector3.up).normalized;
        float bearing = Vector3.SignedAngle(flatF, flatB, Vector3.up);
        if (Mathf.Abs(bearing) > half) return false;

        if (Physics.Raycast(transform.position, toBall.normalized, out RaycastHit hit, dist, occlusionMask))
        {
            bool isOwn = IsOwnCollider(hit.collider);
            if (!isOwn && !hit.collider.CompareTag(ballTag) && hit.transform != targetBall)
                return false;
        }

        angleNorm = Mathf.Clamp(bearing / half, -1f, 1f);
        distNorm = Mathf.Clamp01(dist / maxViewDistance);
        return true;
    }

    private static float HorizontalToVerticalFov(float hFovDeg, float aspect)
    {
        float hRad = hFovDeg * Mathf.Deg2Rad;
        float vRad = 2f * Mathf.Atan(Mathf.Tan(hRad * 0.5f) / Mathf.Max(aspect, 1e-4f));
        return vRad * Mathf.Rad2Deg;
    }
}