using UnityEngine;

public class GripperController : MonoBehaviour
{
    [Header("Points")]
    public Transform holdPoint;
    public Transform sensorPoint;

    [Header("Detection")]
    public string ballTag = "TargetBall";
    public float grabRadius = 0.08f;
    public LayerMask ballLayer;

    [Header("External sensor")]
    public VirtualSensors sensors;


    public bool hasBall { get; private set; }
    public bool HasBall => hasBall;


    private Transform heldBall;
    private Rigidbody heldRb;
    private Collider heldCol;

    private Vector3 originalScale;

    private int command = 0;


    // ==========================
    // ML-Agent API
    // ==========================

    public void SetCommand(int discreteCommand)
    {
        command = discreteCommand;
    }


    public void CloseGripper()
    {
        command = 1;
    }


    public void OpenGripper()
    {
        command = 2;
    }


    public void ResetGripper()
    {
        Release();
        command = 0;
    }



    // ==========================
    // Physics loop
    // ==========================

    private void FixedUpdate()
    {
        if (command == 1)
        {
            TryGrab();
        }
        else if (command == 2)
        {
            Release();
        }
    }



    private bool DetectBall()
    {
        Transform point = sensorPoint != null
            ? sensorPoint
            : holdPoint;


        if (point == null)
            return false;


        Collider[] hits = Physics.OverlapSphere(
            point.position,
            grabRadius,
            ballLayer
        );


        foreach (Collider c in hits)
        {
            if (c.CompareTag(ballTag))
                return true;
        }


        return false;
    }



    private void TryGrab()
    {
        if (hasBall)
            return;


        if (!DetectBall())
            return;



        Collider[] hits = Physics.OverlapSphere(
            sensorPoint.position,
            grabRadius,
            ballLayer
        );


        foreach (Collider c in hits)
        {

            if (!c.CompareTag(ballTag))
                continue;


            heldBall = c.transform;


            heldRb = heldBall.GetComponent<Rigidbody>();
            heldCol = heldBall.GetComponent<Collider>();


            originalScale = heldBall.localScale;



            // отключаем физику

            if (heldRb != null)
            {
                heldRb.linearVelocity = Vector3.zero;
                heldRb.angularVelocity = Vector3.zero;

                heldRb.isKinematic = true;
                heldRb.useGravity = false;
            }


            if (heldCol != null)
                heldCol.enabled = false;



            Transform parent =
                holdPoint != null
                ? holdPoint
                : sensorPoint;



            // ВАЖНО
            // false сохраняет локальные координаты

            heldBall.SetParent(
                parent,
                false
            );


            heldBall.localPosition = Vector3.zero;
            heldBall.localRotation = Quaternion.identity;


            // возвращаем размер

            heldBall.localScale = originalScale;



            hasBall = true;


            Debug.Log("BALL GRABBED");


            return;
        }
    }



    public void Release()
    {

        if (!hasBall || heldBall == null)
        {
            hasBall = false;
            return;
        }



        heldBall.SetParent(null);


        heldBall.localScale = originalScale;



        if (heldCol != null)
            heldCol.enabled = true;



        if (heldRb != null)
        {
            heldRb.isKinematic = false;
            heldRb.useGravity = true;

            heldRb.linearVelocity = Vector3.zero;
            heldRb.angularVelocity = Vector3.zero;
        }



        heldBall = null;
        heldRb = null;
        heldCol = null;


        hasBall = false;


        Debug.Log("BALL RELEASED");
    }



    private void OnDrawGizmos()
    {

        if (sensorPoint)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(
                sensorPoint.position,
                grabRadius
            );
        }


        if (holdPoint)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(
                holdPoint.position,
                0.03f
            );
        }

    }

}