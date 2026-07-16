using UnityEngine;


public class VirtualSensors : MonoBehaviour
{
    [Header("Sensor Points")]
    public Transform centerPoint;
    public Transform leftIRPoint;
    public Transform rightIRPoint;
    public Transform gripperIRPoint;

    [Header("Ultrasonic")]
    public float ultrasonicRange = 2f;
    public int ultrasonicRays = 7;
    public float ultrasonicAngle = 30f;

    [Header("IR")]
    public float irRange = 0.15f;
    public float gripperRange = 0.08f;
    public LayerMask ballLayer = ~0;
    public string ballTag = "TargetBall";

    [Header("Debug")]
    public bool drawDebug = true;

    public float ultrasonic;
    public float ultrasonicDist => ultrasonic;
    public float leftIR;
    public float rightIR;
    public float gripperIR;

    public float UltrasonicNormalized => ultrasonic;
    public float LeftIR => leftIR;
    public float RightIR => rightIR;
    public float GripperIR => gripperIR;

    private void Update()
    {
        ultrasonic = ReadUltrasonic();
        leftIR = ReadIR(leftIRPoint);
        rightIR = ReadIR(rightIRPoint);
        gripperIR = ReadGripperIR();
    }

    private float ReadUltrasonic()
    {
        if (centerPoint == null) return 1f;

        float minDistance = ultrasonicRange;
        for (int i = 0; i < ultrasonicRays; i++)
        {
            float t = ultrasonicRays <= 1 ? 0.5f : i / (float)(ultrasonicRays - 1);
            float angle = Mathf.Lerp(-ultrasonicAngle * 0.5f, ultrasonicAngle * 0.5f, t);
            Vector3 direction = Quaternion.AngleAxis(angle, centerPoint.up) * centerPoint.forward;

            if (Physics.Raycast(centerPoint.position, direction, out RaycastHit hit, ultrasonicRange))
            {
                if (!hit.collider.CompareTag(ballTag))
                    minDistance = Mathf.Min(minDistance, hit.distance);
            }

            if (drawDebug)
                Debug.DrawRay(centerPoint.position, direction * ultrasonicRange, Color.blue);
        }

        return Mathf.Clamp01(minDistance / ultrasonicRange);
    }

    private float ReadIR(Transform point)
    {
        if (point == null) return 0f;
        bool hit = Physics.Raycast(point.position, point.forward, irRange);
        if (drawDebug)
            Debug.DrawRay(point.position, point.forward * irRange, hit ? Color.red : Color.green);
        return hit ? 1f : 0f;
    }

    private float ReadGripperIR()
    {
        if (gripperIRPoint == null) return 0f;

        var hits = Physics.OverlapSphere(gripperIRPoint.position, gripperRange, ballLayer);
        foreach (var col in hits)
        {
            if (col.CompareTag(ballTag)) return 1f;
        }

        return 0f;
    }

    private void OnDrawGizmos()
    {
        if (gripperIRPoint != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(gripperIRPoint.position, gripperRange);
        }
    }
}
